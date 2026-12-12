import { getTimeZone } from "./js/browser-time-zone.js";
const displayTime = new Intl.DateTimeFormat(undefined, {
    timeZone: getTimeZone(),
    year: "numeric", month: "short", day: "numeric", hour: "numeric", minute: "2-digit"
});

customElements.define("win-local-time", class extends HTMLElement {
    connectedCallback() {
        const date = new Date(this.closest("time").dateTime);
        if (!Number.isNaN(date.valueOf())) {
            // Keep Blazor's fallback text intact for subsequent renders.
            const local = document.createElement("span");
            local.textContent = displayTime.format(date);
            const root = this.shadowRoot ?? this.attachShadow({ mode: "open" });
            root.replaceChildren(local);
        }
    }
});
