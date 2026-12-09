// Blazor JS initializer (picked up automatically because of its file name).
// Hides the splash screen once the live connection is up and the page responds to taps.

function hideSplash() {
    const splash = document.getElementById("splash");
    document.body.classList.remove("booting");
    if (!splash || splash.classList.contains("leaving")) return;
    splash.classList.add("leaving");
    setTimeout(() => splash.remove(), 400);
}

export function afterWebStarted() {
    // Safety net: never keep the splash up for long, even if the connection is slow to start.
    setTimeout(hideSplash, 8000);
}

export function afterServerStarted() {
    hideSplash();
}
