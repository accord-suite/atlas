export function revealSection(id) {
    const section = document.getElementById(id);
    section.open = true;
    section.querySelector("summary").focus({ preventScroll: true });
    section.scrollIntoView();
}

export function observeVisibility(callback) {
    const handler = () => callback.invokeMethodAsync("OnVisibilityChanged", document.hidden);
    document.addEventListener("visibilitychange", handler);
    return {
        isHidden: () => document.hidden,
        dispose: () => document.removeEventListener("visibilitychange", handler)
    };
}
