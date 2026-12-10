import { Dialog, Menu } from "https://cdn.jsdelivr.net/npm/bootstrap@6.0.0-alpha.2/dist/js/bootstrap.bundle.min.js";

const reducedMotion = matchMedia("(prefers-reduced-motion: reduce)");
const impactDuration = 520;
const phases = [
    [0, 1, 1], [.20, 1.04, .94], [.45, .99, 1.02],
    [.65, 1.01, .985], [.85, .998, 1.004], [1, 1, 1]
];

function stackScale(progress) {
    const next = phases.findIndex(([offset]) => offset >= progress);
    if (next <= 0) return [1, 1];
    const [start, fromX, fromY] = phases[next - 1];
    const [end, toX, toY] = phases[next];
    const blend = (1 - Math.cos(Math.PI * (progress - start) / (end - start))) / 2;
    return [fromX + (toX - fromX) * blend, fromY + (toY - fromY) * blend];
}

function boundaryMotion(index, progress, bottomIndex) {
    if (index < 0 || index >= Math.min(9, bottomIndex)) return 0;
    const elapsed = progress * impactDuration - 19 * index;
    if (elapsed <= 0 || elapsed >= 270) return 0;
    const cycle = elapsed / 270;
    return 3 * (1 - index / 9) * (1 - cycle) * Math.sin(2 * Math.PI * cycle);
}

export function connect(home, callback) {
    const dialog = home.querySelector(".win-dialog");
    const stackDialog = home.querySelector(".new-stack-dialog");
    const stackOpener = home.querySelector("[data-stack-open]");
    const opener = home.querySelector("[data-win-open]");
    const input = dialog.querySelector("#add-win-description");
    const modal = new Dialog(dialog);
    const listeners = new AbortController();
    const { signal } = listeners;
    let phase = "idle";
    let interrupt;
    let clearDrop;
    let restoreFocus;
    const menuSelector = '[data-bs-toggle="menu"]';
    const menus = new MutationObserver(records => {
        for (const record of records) {
            for (const node of record.removedNodes) {
                if (!(node instanceof Element) || home.contains(node)) continue;
                if (node.matches(menuSelector)) Menu.getInstance(node)?.dispose();
                node.querySelectorAll(menuSelector).forEach(toggle => Menu.getInstance(toggle)?.dispose());
            }
        }
    });
    menus.observe(home, { childList: true, subtree: true });

    stackDialog.addEventListener("cancel", event => {
        if (stackDialog.getAttribute("aria-busy") === "true") event.preventDefault();
    }, { signal });

    stackDialog.addEventListener("close", () => {
        if (!stackOpener.disabled) stackOpener.focus({ preventScroll: true });
    }, { signal });

    dialog.addEventListener("shown.bs.dialog", () => {
        input.focus();
    }, { signal });
    dialog.addEventListener("hide.bs.dialog", event => {
        if (phase === "saving") event.preventDefault();
        else if (phase === "dialogOpen") phase = "dismissed";
    }, { signal });
    dialog.addEventListener("hidden.bs.dialog", () => {
        if (phase === "dismissed") {
            phase = "idle";
            opener.focus();
        }
    }, { signal });

    dialog.addEventListener("keydown", event => {
        if (event.key !== "Tab" || event.defaultPrevented) return;
        const controls = [...dialog.querySelectorAll("button:enabled, input:enabled")]
            .filter(control => control.getClientRects().length > 0);
        const first = controls[0];
        const last = controls.at(-1);
        if (!first || document.activeElement !== (event.shiftKey ? first : last)) return;
        event.preventDefault();
        (event.shiftKey ? last : first).focus();
    }, { signal });

    function focusWhenEnabled() {
        restoreFocus?.disconnect();
        if (!opener.disabled) {
            if (document.activeElement === document.body) opener.focus({ preventScroll: true });
            return;
        }
        restoreFocus = new MutationObserver(() => {
            if (!opener.disabled) focusWhenEnabled();
        });
        restoreFocus.observe(opener, { attributes: true, attributeFilter: ["disabled"] });
    }

    return {
        openStackDialog() {
            if (!stackDialog.open) stackDialog.showModal();
        },
        closeStackDialog() {
            stackDialog.close();
        },
        async fadeStack() {
            const stack = home.querySelector(".win-stack");
            if (!stack || reducedMotion.matches) return;
            await stack.animate([{ opacity: 1 }, { opacity: 0 }], {
                duration: 220,
                easing: "ease-out",
                fill: "forwards"
            }).finished;
        },
        async open() {
            if (phase !== "idle") return;
            phase = "dialogOpen";
            await modal.show(opener);
            if (!dialog.open && phase === "dialogOpen") phase = "idle";
        },
        beginSave() {
            if (phase !== "dialogOpen") return false;
            phase = "saving";
            return true;
        },
        endSave() {
            if (phase === "saving") phase = "dialogOpen";
        },
        async closeAfterSave() {
            if (phase !== "saving") return;
            phase = "dialogClosing";
            await modal.hide();
        },
        finishWithoutDrop() {
            phase = "idle";
            focusWhenEnabled();
        },
        async drop() {
            const source = home.querySelector(".win-drop-source");
            const stack = home.querySelector(".win-stack");
            const effects = new AbortController();
            const animations = [];
            let overlay;
            let ripple;
            let observer;
            const cleanup = () => {
                effects.abort();
                animations.forEach(animation => animation.cancel());
                overlay?.remove();
                ripple?.remove();
                observer?.disconnect();
                clearDrop = undefined;
                interrupt = undefined;
                phase = "idle";
                delete home.dataset.winImpact;
                if (!signal.aborted) focusWhenEnabled();
            };
            clearDrop = cleanup;
            try {
                phase = "preparingTile";
                window.scrollTo({ top: 0, behavior: "instant" });
                const scrollTop = window.scrollY;
                if (!source || !stack || dialog.open || reducedMotion.matches || document.hidden) return;

                const tiles = [...stack.querySelectorAll(".win-tile")];
                const foundation = stack.querySelector(".win-stack-foundation");
                const target = (tiles[0] ?? foundation).getBoundingClientRect();
                const height = source.getBoundingClientRect().height;
                const viewportHeight = window.innerHeight;
                const dropDistance = Math.min(220, Math.max(160, viewportHeight * .27));
                overlay = source.cloneNode(true);
                overlay.classList.replace("win-drop-source", "win-drop-overlay");
                Object.assign(overlay.style, {
                    left: `${target.left}px`, width: `${target.width}px`,
                    top: `${target.top - height}px`
                });
                document.body.append(overlay);
                interrupt = () => animations.forEach(animation => animation.cancel());
                const options = { signal: effects.signal };
                window.addEventListener("resize", interrupt, options);
                window.addEventListener("scroll", () => {
                    if (window.scrollY !== scrollTop) interrupt();
                }, options);
                document.addEventListener("visibilitychange", interrupt, options);
                reducedMotion.addEventListener("change", interrupt, options);

                phase = "falling";
                const fall = overlay.animate([
                    { transform: `translateY(-${dropDistance}px)` },
                    { transform: "translateY(0)" }
                ], { duration: 480, easing: "cubic-bezier(.5,.05,.85,.45)", fill: "both" });
                animations.push(fall);
                await fall.finished;

                phase = "impact";
                home.dataset.winImpact = "";
                // The counter render runs in parallel with the browser's impact frame.
                callback.invokeMethodAsync("ShowImpactAsync").catch(() => {});
                ripple = document.createElement("div");
                ripple.className = "win-impact-wave";
                Object.assign(ripple.style, {
                    left: `${target.left + target.width / 2}px`,
                    top: `${target.top}px`, width: `${target.width}px`
                });
                document.body.append(ripple);
                const wave = ripple.getAnimations()[0];
                if (wave) animations.push(wave);

                // Give neighboring tiles the same displacement at their shared edge.
                const visible = [];
                for (const tile of [...tiles, foundation]) {
                    const rect = tile.getBoundingClientRect();
                    if (rect.top >= viewportHeight + height) break;
                    visible.push([tile, rect]);
                }
                const bottom = visible.at(-1)?.[1].bottom ?? target.top;
                const region = [[overlay, { top: target.top - height, height }], ...visible];
                const hasTiles = tiles.length > 0;
                region.forEach(([element, rect], index) => {
                    const frames = Array.from({ length: 27 }, (_, frame) => {
                        const progress = frame / 26;
                        const [x, y] = hasTiles ? stackScale(progress) : [1, 1];
                        const upper = hasTiles ? boundaryMotion(index - 1, progress, visible.length) : 0;
                        const lower = hasTiles ? boundaryMotion(index, progress, visible.length) : 0;
                        const shift = height * progress + (bottom - rect.top) * (1 - y) + upper;
                        const scaleY = y + (lower - upper) / rect.height;
                        return {
                            transformOrigin: "center top",
                            transform: `translateY(${shift}px) scale(${x}, ${scaleY})`
                        };
                    });
                    animations.push(element.animate(frames, { duration: impactDuration, fill: "forwards" }));
                });
                visible.slice(0, 10).forEach(([tile], index) => {
                    if (tile === foundation) return;
                    animations.push(tile.animate([
                        { boxShadow: `inset 0 2px rgb(190 244 211 / ${.48 * (1 - index / 11)})` },
                        { boxShadow: "inset 0 2px rgb(255 255 255 / .07)" }
                    ], { delay: index * 19, duration: 230, easing: "ease-out" }));
                });

                phase = "settling";
                await Promise.all(animations.map(animation => animation.finished));
                // The final transforms match the next Blazor layout. Remove them and
                // the overlay in the same frame that Blazor replaces the staging tile.
                observer = new MutationObserver(() => {
                    if (!source.isConnected) cleanup();
                });
                observer.observe(home, { childList: true, subtree: true });
            } catch (error) {
                if (error.name !== "AbortError") throw error;
            } finally {
                if (!observer) cleanup();
            }
        },
        dispose() {
            listeners.abort();
            clearDrop?.();
            restoreFocus?.disconnect();
            menus.disconnect();
            home.querySelectorAll(menuSelector).forEach(toggle => Menu.getInstance(toggle)?.dispose());
            modal.dispose();
        }
    };
}
