import { Dialog, Drawer } from "https://cdn.jsdelivr.net/npm/bootstrap@6.0.0-alpha.2/dist/js/bootstrap.bundle.min.js";

const dialogs = new WeakMap();
const find = type => document.querySelector(`dialog[data-dialog="${CSS.escape(type)}"]`);

export async function open(type, opener) {
    const element = find(type);
    if (!element) throw new Error(`Dialog ${type} is not rendered`);
    if (dialogs.has(element)) return;

    const drawer = element.classList.contains("drawer");
    const eventType = drawer ? "drawer" : "dialog";
    const instance = drawer ? new Drawer(element) : new Dialog(element);
    const state = { instance, closing: false };
    const listeners = new AbortController();
    const options = { signal: listeners.signal };
    function dispose() {
        listeners.abort();
        dialogs.delete(element);
        instance.dispose();
    }

    element.addEventListener(`hide.bs.${eventType}`, event => {
        if (!state.closing && element.getAttribute("aria-busy") === "true") event.preventDefault();
    }, options);
    element.addEventListener(`hidden.bs.${eventType}`, () => {
        queueMicrotask(dispose);
        if (!opener?.disabled) opener?.focus({ preventScroll: true });
    }, options);

    dialogs.set(element, state);
    try {
        state.opening = instance.show(opener);
        await state.opening;
        if (!element.open && dialogs.has(element)) dispose();
    } catch (error) {
        dispose();
        throw error;
    }
}

export async function close(type) {
    const state = dialogs.get(find(type));
    if (!state) return;

    await state.opening;
    state.closing = true;
    try {
        await state.instance.hide();
    } finally {
        state.closing = false;
    }
}
