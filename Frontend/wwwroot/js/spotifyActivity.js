const intervalMs = 5 * 60 * 1000;
const dayMs = 24 * 60 * 60 * 1000;
let listeners;

export function register(reference, accountId) {
    unregister();
    listeners = new AbortController();
    const storageKey = `spotify:activity:${accountId}`;
    let lastSent = getLastSent(storageKey);

    function onInteraction(event) {
        if (!event.isTrusted || document.visibilityState !== "visible" || !document.hasFocus()) return;

        const now = Date.now();
        const day = Math.floor(now / dayMs);
        if (Math.floor(lastSent / dayMs) === day && now >= lastSent && now - lastSent < intervalMs) return;

        lastSent = now;
        try { sessionStorage.setItem(storageKey, String(now)); } catch { }
        reference.invokeMethodAsync("RecordInteraction").catch(() => {});
    }

    const options = { signal: listeners.signal, passive: true, capture: true };
    for (const event of ["click", "keydown", "wheel", "touchmove"]) {
        document.addEventListener(event, onInteraction, options);
    }
}

function getLastSent(key) {
    try { return Number(sessionStorage.getItem(key) ?? NaN); } catch { return NaN; }
}

export function unregister() {
    listeners?.abort();
    listeners = undefined;
}
