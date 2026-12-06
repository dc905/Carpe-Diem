// Remember the browser's time zone so new accounts start their day at the right midnight.
try {
    const tz = Intl.DateTimeFormat().resolvedOptions().timeZone;
    if (tz) document.cookie = `carpe_tz=${encodeURIComponent(tz)}; path=/; max-age=31536000; samesite=lax`;
} catch { /* older browsers: the server default is used */ }

// Keyboard shortcut: press "q" anywhere (outside a text field) to jump to the quick add bar.
document.addEventListener("keydown", (e) => {
    if (e.key !== "q" || e.ctrlKey || e.metaKey || e.altKey) return;
    const target = e.target;
    if (target instanceof HTMLElement && (target.isContentEditable || /^(INPUT|TEXTAREA|SELECT)$/.test(target.tagName))) return;
    const input = document.querySelector(".quick-input");
    if (input) {
        e.preventDefault();
        input.focus();
    }
});
