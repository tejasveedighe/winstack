const reducedMotion = matchMedia("(prefers-reduced-motion: reduce)");
const svgNamespace = "http://www.w3.org/2000/svg";
let nextFilterId = 0;

export function animateStackReveal(content) {
    const fade = reducedMotion.matches;
    const frames = fade
        ? [{ opacity: 0 }, { opacity: 1 }]
        : [{ transform: "scale(.8)" }, { transform: "scale(1.035)", offset: .75 }, { transform: "scale(1)" }];
    return content.animate(frames, { duration: fade ? 120 : 200, easing: "ease-out" });
}

export function observePager(pager, callback) {
    let capacity;
    const observer = new ResizeObserver(([entry]) => {
        const slot = parseFloat(getComputedStyle(pager).getPropertyValue("--dot-slot"));
        const next = Math.max(1, Math.floor(entry.contentRect.width / slot));
        if (next === capacity) return;
        capacity = next;
        callback.invokeMethodAsync("ResizeAsync", next).catch(() => {});
    });
    observer.observe(pager);
    return { dispose: () => observer.disconnect() };
}

function horizontalFilter() {
    const svg = document.createElementNS(svgNamespace, "svg");
    svg.setAttribute("width", "0");
    svg.setAttribute("height", "0");
    svg.setAttribute("aria-hidden", "true");
    svg.style.position = "absolute";
    const filter = document.createElementNS(svgNamespace, "filter");
    filter.id = `stack-motion-blur-${++nextFilterId}`;
    filter.setAttribute("x", "-30%");
    filter.setAttribute("width", "160%");
    const blur = document.createElementNS(svgNamespace, "feGaussianBlur");
    blur.setAttribute("stdDeviation", "0 0");
    filter.append(blur);
    svg.append(filter);
    return { svg, filter, blur };
}

export function connect(browser, callback) {
    const listeners = new AbortController();
    const { svg, filter, blur } = horizontalFilter();
    browser.append(svg);
    let active;
    let latestRequest = 0;

    browser.addEventListener("keydown", event => {
        if (event.altKey || event.ctrlKey || event.metaKey || event.shiftKey) return;
        if (!event.target.closest("[data-stack-pager], .stack-neighbor")) return;
        if (!["ArrowLeft", "ArrowRight", "Home", "End"].includes(event.key)) return;
        event.preventDefault();
        callback.invokeMethodAsync("MoveAsync", event.key).catch(() => {});
    }, { signal: listeners.signal });

    function stop({ center, rail, animation, frame }) {
        cancelAnimationFrame(frame);
        animation?.cancel();
        rail?.remove();
        delete center.dataset.moving;
    }

    function frameFor(rail, placeholder = false) {
        const frame = document.createElement("div");
        frame.className = placeholder ? "motion-frame motion-placeholder" : "motion-frame";
        rail.append(frame);
        return frame;
    }

    const directionFactor = () => getComputedStyle(browser).direction === "rtl" ? -1 : 1;

    return {
        focusSelectedDot() {
            browser.querySelector('[data-stack-pager] [aria-current="true"]')?.focus({ preventScroll: true });
        },

        async slide(from, to, request) {
            if (request <= latestRequest) return;
            latestRequest = request;
            const center = browser.querySelector("[data-stack-center]");
            const content = center?.querySelector("[data-stack-content]");
            if (!content) return;

            // A new gesture starts at the live position of the interrupted track.
            let start = from;
            let offset = 0;
            let scale = 1;
            let outgoing = content.firstElementChild?.cloneNode(true);
            if (active) {
                if (active.motion) {
                    const { from, to, steps } = active.motion;
                    const progress = active.animation.effect.getComputedTiming().progress ?? 0;
                    const slot = Math.round(steps * progress);
                    const visible = active.rail.children[slot];
                    if (visible) {
                        offset = visible.getBoundingClientRect().left - center.getBoundingClientRect().left;
                        outgoing = visible.firstElementChild?.cloneNode(true);
                        scale = .8;
                    }
                    start = from + (to - from) * progress;
                } else if (active.rail) {
                    const visible = active.rail.firstElementChild;
                    const card = visible?.firstElementChild;
                    offset = Number.parseFloat(active.rail.dataset.offset) || 0;
                    outgoing = card?.cloneNode(true);
                    if (visible) scale = visible.getBoundingClientRect().width / center.getBoundingClientRect().width;
                } else {
                    scale = content.getBoundingClientRect().width / center.getBoundingClientRect().width;
                }
                stop(active);
            }

            const rail = document.createElement("div");
            rail.className = "stack-motion";
            rail.inert = true;
            rail.setAttribute("aria-hidden", "true");
            const outgoingFrame = frameFor(rail);
            if (outgoing) outgoingFrame.append(outgoing);
            else outgoingFrame.classList.add("motion-placeholder");
            center.append(rail);
            center.dataset.moving = "";
            const state = { center, rail, request };
            active = state;

            try {
                if (reducedMotion.matches) {
                    return;
                }

                state.animation = outgoingFrame.animate([
                    { transform: `scale(${scale})` }, { transform: "scale(.8)" }
                ], { duration: 150, easing: "ease-in-out", fill: "forwards" });
                rail.dataset.offset = offset;
                rail.style.transform = `translateX(${offset}px)`;
                await state.animation.finished;
                if (active !== state) return;

                const distance = Math.max(1, Math.abs(to - start));
                const sign = (to < start ? 1 : -1) * directionFactor();
                // A bounded number of physical frames represents even a jump across thousands of stacks.
                const steps = Math.min(8, Math.ceil(distance));
                const destination = center.querySelector("[data-stack-destination] > *");
                for (let step = 1; step <= steps; step++) {
                    if (step === steps && destination) {
                        const frame = frameFor(rail);
                        frame.style.transform = "scale(.8)";
                        frame.append(destination.cloneNode(true));
                    } else {
                        frameFor(rail, true);
                    }
                }
                rail.style.flexDirection = to < start ? "row-reverse" : "row";

                const width = center.getBoundingClientRect().width;
                const duration = Math.min(1200, 300 + 120 * Math.log2(distance));
                const peakBlur = Math.min(18, distance * width / duration * 7);
                rail.style.filter = `url(#${filter.id})`;
                state.motion = { from: start, to, steps };
                // Slide the final placeholder into the center before Blazor swaps in the destination.
                state.animation = rail.animate([
                    { transform: `translateX(${offset}px)` },
                    { transform: `translateX(${sign * steps * width}px)` }
                ], { duration, easing: "cubic-bezier(.35,0,.65,1)", fill: "forwards" });

                const updateBlur = () => {
                    if (active !== state) return;
                    const progress = state.animation.effect.getComputedTiming().progress ?? 0;
                    blur.setAttribute("stdDeviation", `${Math.max(0, Math.sin(Math.PI * progress) * peakBlur).toFixed(2)} 0`);
                    if (state.animation.playState === "running")
                        state.frame = requestAnimationFrame(updateBlur);
                };
                state.frame = requestAnimationFrame(updateBlur);
                await state.animation.finished;
            } catch (error) {
                if (error.name !== "AbortError") throw error;
            } finally {
                if (active === state) {
                    cancelAnimationFrame(state.frame);
                    blur.setAttribute("stdDeviation", "0 0");
                }
            }
        },

        async reveal(request) {
            if (request !== latestRequest || active?.request !== request) return;
            const previous = active;
            const { center } = previous;
            const fade = reducedMotion.matches;
            if (!fade) stop(previous);
            else delete center.dataset.moving;
            const content = center.querySelector("[data-stack-content]");
            const state = { center, request, rail: fade ? previous.rail : null,
                animation: animateStackReveal(content) };
            if (fade) state.rail.animate([{ opacity: 1 }, { opacity: 0 }], { duration: 120, fill: "forwards" });
            active = state;
            try {
                await state.animation.finished;
            } catch (error) {
                if (error.name !== "AbortError") throw error;
            } finally {
                if (active === state) {
                    stop(state);
                    active = undefined;
                }
            }
        },

        dispose() {
            listeners.abort();
            if (active) stop(active);
            active = undefined;
            svg.remove();
        }
    };
}
