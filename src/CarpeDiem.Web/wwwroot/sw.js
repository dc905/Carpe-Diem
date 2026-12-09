// Carpe Diem service worker: shows push reminders and opens the app when one is tapped.
const OFFLINE_CACHE = "carpe-offline-v2";
const OFFLINE_FILES = ["offline.html", "loading.html", "icon-192.png"];

// Pages that must always come straight from the server (sign-in redirects, downloads).
const PASS_THROUGH = ["/account/", "/signin-", "/extension.zip", "/export", "/calendar/", "/api/"];
const SLOW_AFTER_MS = 3500;

self.addEventListener("install", (event) => {
    self.skipWaiting();
    event.waitUntil(caches.open(OFFLINE_CACHE).then((cache) => cache.addAll(OFFLINE_FILES)).catch(() => { }));
});

// Pages always come from the network (the app is live). If the server is slow to answer (it sleeps when idle),
// show the loading screen while it wakes up; if there's no connection at all, show the offline screen.
self.addEventListener("fetch", (event) => {
    const request = event.request;
    if (request.mode !== "navigate" || request.method !== "GET") return;
    const url = new URL(request.url);
    if (url.origin !== self.location.origin || PASS_THROUGH.some((p) => url.pathname.startsWith(p))) return;

    event.respondWith((async () => {
        const network = fetch(request);
        const slow = new Promise((resolve) => setTimeout(() => resolve("slow"), SLOW_AFTER_MS));
        const first = await Promise.race([network.catch(() => "offline"), slow]);
        if (first === "offline") {
            return (await caches.match("offline.html", { ignoreSearch: true })) || Response.error();
        }

        if (first === "slow") {
            network.catch(() => { }); // keep waking the server in the background
            return (await caches.match("loading.html", { ignoreSearch: true })) || network;
        }

        return first;
    })());
});

self.addEventListener("activate", (event) => event.waitUntil((async () => {
    for (const key of await caches.keys()) if (key !== OFFLINE_CACHE) await caches.delete(key);
    await self.clients.claim();
})()));

self.addEventListener("push", (event) => {
    let data = {};
    try { data = event.data ? event.data.json() : {}; } catch { data = { body: event.data?.text() }; }
    const title = data.title || "Carpe Diem";
    event.waitUntil(self.registration.showNotification(title, {
        body: data.body || "",
        icon: "icon-192.png",
        badge: "icon-192.png",
        tag: data.tag || undefined,
        data: { url: data.url || "/" },
    }));
});

self.addEventListener("notificationclick", (event) => {
    event.notification.close();
    const target = new URL(event.notification.data?.url || "/", self.registration.scope).href;
    event.waitUntil((async () => {
        const windows = await self.clients.matchAll({ type: "window", includeUncontrolled: true });
        for (const client of windows) {
            if (client.url.startsWith(self.registration.scope)) {
                await client.focus();
                if ("navigate" in client) await client.navigate(target);
                return;
            }
        }
        await self.clients.openWindow(target);
    })());
});
