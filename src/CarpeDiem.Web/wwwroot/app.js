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

// Helpers called from Blazor (focus timer, notifications, Shortcuts).
window.carpe = {
    isApple() {
        return /iPhone|iPad|iPod/.test(navigator.userAgent) || (navigator.platform === "MacIntel" && navigator.maxTouchPoints > 1);
    },

    // Runs an iPhone Shortcut by name (e.g. one that turns on a Focus mode). Does nothing elsewhere.
    runShortcut(name) {
        if (!name || !this.isApple()) return false;
        window.location.href = `shortcuts://run-shortcut?name=${encodeURIComponent(name)}`;
        return true;
    },

    async askNotificationPermission() {
        if (!("Notification" in window)) return "unsupported";
        if (Notification.permission === "default") return await Notification.requestPermission();
        return Notification.permission;
    },

    async notifyLocal(title, body) {
        if (!("Notification" in window) || Notification.permission !== "granted") return;
        const reg = await navigator.serviceWorker?.getRegistration();
        if (reg) reg.showNotification(title, { body, icon: "icon-192.png", badge: "icon-192.png" });
        else new Notification(title, { body, icon: "icon-192.png" });
    },

    // Subscribes this device to push reminders and returns what the server needs to reach it.
    async subscribePush(publicKey) {
        const device = navigator.userAgent.includes("iPhone") ? "iPhone"
            : navigator.userAgent.includes("Android") ? "Android"
            : navigator.userAgent.includes("Mac") ? "Mac"
            : navigator.userAgent.includes("Windows") ? "Windows" : "Browser";
        try {
            if (!("serviceWorker" in navigator) || !("PushManager" in window)) {
                const standalone = window.matchMedia("(display-mode: standalone)").matches;
                return { error: this.isApple() && !standalone
                    ? "On iPhone, first add Carpe Diem to your Home Screen (Share → Add to Home Screen), then open it from there."
                    : "This browser doesn't support notifications." };
            }
            const permission = await Notification.requestPermission();
            if (permission !== "granted") return { error: "Notifications are blocked. Allow them in your browser or phone settings." };
            const reg = await navigator.serviceWorker.register("sw.js");
            await navigator.serviceWorker.ready;
            const key = Uint8Array.from(atob(publicKey.replace(/-/g, "+").replace(/_/g, "/").padEnd(Math.ceil(publicKey.length / 4) * 4, "=")), c => c.charCodeAt(0));
            let sub = await reg.pushManager.getSubscription();
            if (sub) {
                const current = new Uint8Array(sub.options.applicationServerKey || []);
                if (current.length && current.join() !== key.join()) { await sub.unsubscribe(); sub = null; }
            }
            sub ??= await reg.pushManager.subscribe({ userVisibleOnly: true, applicationServerKey: key });
            const json = sub.toJSON();
            return { endpoint: json.endpoint, p256dh: json.keys.p256dh, auth: json.keys.auth, device, error: null };
        } catch (e) {
            return { error: `Couldn't turn on notifications: ${e.message || e}` };
        }
    },
};

if ("serviceWorker" in navigator) {
    window.addEventListener("load", () => navigator.serviceWorker.register("sw.js").catch(() => { }));
}

// Coming back to the app: reconnect right away instead of waiting for the next retry,
// and if the server no longer remembers this tab (it restarted or slept), quietly reload.
(() => {
    const modal = document.getElementById("components-reconnect-modal");
    if (!modal) return;
    let reloading = false;
    const reload = () => { if (!reloading) { reloading = true; location.reload(); } };
    const isDown = () => modal.classList.contains("components-reconnect-show") || modal.classList.contains("components-reconnect-retrying");

    new MutationObserver(() => {
        if (modal.classList.contains("components-reconnect-failed") || modal.classList.contains("components-reconnect-rejected")) reload();
    }).observe(modal, { attributes: true, attributeFilter: ["class"] });

    const resume = async () => {
        if (document.visibilityState !== "visible" || !isDown() || !window.Blazor?.reconnect) return;
        try {
            if (!(await Blazor.reconnect())) reload();
        } catch {
            reload();
        }
    };
    document.addEventListener("visibilitychange", resume);
    window.addEventListener("pageshow", resume);
    window.addEventListener("online", resume);
})();

// Folded habit groups, remembered per device.
Object.assign(window.carpe, {
    foldedGroups() {
        try {
            const value = JSON.parse(localStorage.getItem("carpe.folded") || "[]");
            return Array.isArray(value) ? value : [];
        } catch { return []; }
    },
    setFoldedGroups(names) {
        try { localStorage.setItem("carpe.folded", JSON.stringify(names)); } catch { }
    },
});

// Drag-and-drop reordering on the Habits page (SortableJS). Groups move as a block; habits can move between groups.
(() => {
    let sortables = [];

    function layout(board) {
        return [...board.querySelectorAll(":scope > .reorder-group")].map(group => ({
            name: group.dataset.group || null,
            ids: [...group.querySelectorAll(".reorder-item")].map(item => item.dataset.id),
        }));
    }

    // Blazor owns the DOM: read the new layout, put the element back where it was, and let Blazor re-render.
    function finish(board, dotnet) {
        return (evt) => {
            const result = layout(board);
            const { item, from, oldIndex } = evt;
            item.remove();
            from.insertBefore(item, from.children[oldIndex] || null);
            dotnet.invokeMethodAsync("ApplyOrder", result);
        };
    }

    Object.assign(window.carpe, {
        initReorder(board, dotnet) {
            window.carpe.destroyReorder();
            if (!window.Sortable || !board) return;
            const options = { animation: 160, ghostClass: "drag-ghost", chosenClass: "drag-chosen", delay: 120, delayOnTouchOnly: true, onEnd: finish(board, dotnet) };
            sortables.push(Sortable.create(board, { ...options, handle: ".group-handle", draggable: ".reorder-group.movable" }));
            board.querySelectorAll(".reorder-list").forEach(list =>
                sortables.push(Sortable.create(list, { ...options, group: "habits", handle: ".item-handle", draggable: ".reorder-item" })));
        },
        destroyReorder() {
            sortables.forEach(s => s.destroy());
            sortables = [];
        },
    });
})();
