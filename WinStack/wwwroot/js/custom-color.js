customElements.define("win-custom-color", class extends HTMLElement {
    connectedCallback() {
        this.onclick = event => {
            if (event.target === this.firstElementChild) openPicker(this);
        };
    }
});

function openPicker(host) {
    const dialog = host.querySelector("dialog");
    const spectrum = dialog.querySelector(".spectrum");
    const hue = dialog.querySelector("[type=range]");
    const channels = [...dialog.querySelectorAll("[type=number]")];
    const apply = dialog.querySelector("[data-apply]");
    const output = dialog.querySelector("output");
    const controller = new AbortController();
    const options = { signal: controller.signal };
    let saturation, brightness;

    function preview(rgb) {
        output.value = "#" + rgb.map(c => c.toString(16).padStart(2, "0")).join("");
        dialog.querySelector(".sample").style.background = output.value;
        spectrum.style.setProperty("--hue", `hsl(${hue.value} 100% 50%)`);
        spectrum.firstElementChild.style.left = saturation * 100 + "%";
        spectrum.firstElementChild.style.top = (1 - brightness) * 100 + "%";
        apply.disabled = false;
    }

    function readChannels() {
        if (channels.some(input => !input.validity.valid)) {
            apply.disabled = true;
            return;
        }
        const rgb = channels.map(input => input.valueAsNumber);
        const [r, g, b] = rgb;
        const max = Math.max(...rgb);
        const delta = max - Math.min(...rgb);
        brightness = max / 255;
        saturation = max ? delta / max : 0;
        if (delta) {
            const sector = max === r ? (g - b) / delta :
                max === g ? 2 + (b - r) / delta : 4 + (r - g) / delta;
            hue.value = Math.round(sector * 60 + 360) % 360;
        }
        preview(rgb);
    }

    function readPalette() {
        // Interpolate between adjacent primary and secondary hues in HSV space.
        const sector = hue.valueAsNumber / 60;
        const high = 255 * brightness;
        const low = high * (1 - saturation);
        const mid = low + (high - low) * (1 - Math.abs(sector % 2 - 1));
        const rgb = [[high, mid, low], [mid, high, low], [low, high, mid],
            [low, mid, high], [mid, low, high], [high, low, mid]][Math.floor(sector)].map(Math.round);
        channels.forEach((input, i) => input.value = rgb[i]);
        preview(rgb);
    }

    function move(event) {
        const rect = spectrum.getBoundingClientRect();
        const clamp = n => Math.max(0, Math.min(1, n));
        saturation = clamp((event.clientX - rect.left) / rect.width);
        brightness = 1 - clamp((event.clientY - rect.top) / rect.height);
        readPalette();
    }

    spectrum.addEventListener("pointerdown", event => {
        if (!event.isPrimary || event.button !== 0) return;
        spectrum.setPointerCapture(event.pointerId);
        move(event);
    }, options);
    spectrum.addEventListener("pointermove", event => {
        if (spectrum.hasPointerCapture(event.pointerId)) move(event);
    }, options);
    hue.value = 0;
    hue.addEventListener("input", readPalette, options);
    channels.forEach((input, i) => {
        input.value = parseInt(host.dataset.color.slice(1 + i * 2, 3 + i * 2), 16);
        input.addEventListener("input", readChannels, options);
    });
    dialog.addEventListener("keydown", event => {
        event.stopPropagation();
        if (event.key === "Enter" && event.target.matches("input")) {
            event.preventDefault();
            apply.click();
        }
    }, options);
    dialog.querySelector("footer button").addEventListener("click", () => dialog.close(), options);
    apply.addEventListener("click", () => {
        dialog.close();
        const result = host.querySelector("[type=hidden]");
        result.value = output.value;
        result.dispatchEvent(new Event("change", { bubbles: true }));
    }, options);
    dialog.addEventListener("close", () => controller.abort(), options);
    readChannels();
    dialog.showModal();
}
