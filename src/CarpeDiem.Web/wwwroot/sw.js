// Carpe Diem service worker: shows push reminders and opens the app when one is tapped.
const OFFLINE_CACHE = "carpe-offline-v1";
const OFFLINE_FILES = ["offline.html", "icon-192.png"];

self.addEventListener("install", (event) => {
    self.skipWaiting();
    event.waitUntil(caches.open(OFFLINE_CACHE).then((cache) => cache.addAll(OFFLINE_FILES)).catch(() => { }));
});

// Pages always come from the network (the app is live); only when that fails, show a friendly offline screen.
self.addEventListener("fetch", (event) => {
    if (event.request.mode !== "navigate" || event.request.method !== "GET") return;
    event.respondWith(fetch(event.request).catch(async () =>
        (await caches.match("offline.html", { ignoreSearch: true })) || Response.error()));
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
