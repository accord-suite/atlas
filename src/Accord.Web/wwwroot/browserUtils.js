export function observeVisibility(callback) {
    const handler = () => callback.invokeMethodAsync("OnVisibilityChanged", document.hidden);
    document.addEventListener("visibilitychange", handler);
    return {
        isHidden: () => document.hidden,
        dispose: () => document.removeEventListener("visibilitychange", handler)
    };
}
