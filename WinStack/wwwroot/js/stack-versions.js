import "https://cdn.jsdelivr.net/npm/bootstrap@6.0.0-alpha.2/dist/js/bootstrap.bundle.min.js";

import { animateStackReveal } from "./stack-browser.js";

export function connectPreview(preview) {
    const stack = preview.querySelector(".win-stack");
    const body = stack.querySelector(".stack-body");
    const older = stack.querySelector(".older-row");
    const fit = () => {
        const controlsHeight = older?.isConnected
            ? older.offsetHeight + parseFloat(getComputedStyle(older).marginBottom)
            : 0;
        const available = Math.max(0, stack.clientHeight - controlsHeight);
        stack.style.setProperty("--version-stack-scale", Math.min(1, available / Math.max(1, body.offsetHeight)));
    };

    const observer = new ResizeObserver(fit);
    observer.observe(stack);
    observer.observe(body);
    if (older) observer.observe(older);
    fit();
    return { dispose: () => observer.disconnect() };
}

export function revealSelected(chips, preview) {
    animateStackReveal(preview);
    const selected = chips.querySelector('[aria-current="page"]');
    if (!selected) return;

    const strip = chips.getBoundingClientRect();
    const chip = selected.getBoundingClientRect();
    if (chip.left < strip.left || chip.right > strip.right) {
        chips.scrollLeft += chip.left - strip.left - (strip.width - chip.width) / 2;
    }
}
