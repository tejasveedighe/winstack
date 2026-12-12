export function getTimeZone() {
    try {
        const zone = localStorage.getItem("winstack.zone");
        if (zone) {
            new Intl.DateTimeFormat(undefined, { timeZone: zone });
            return zone;
        }
    } catch { /* Fall back to the browser zone if storage is unavailable. */ }
    return Intl.DateTimeFormat().resolvedOptions().timeZone;
}

export function saveTimeZone(zone) {
    if (zone) {
        new Intl.DateTimeFormat(undefined, { timeZone: zone });
        localStorage.setItem("winstack.zone", zone);
    } else localStorage.removeItem("winstack.zone");
}
