// Carpe Diem service worker: shows push reminders and opens the app when one is tapped.
self.addEventListener("install", () => self.skipWaiting());
self.addEventListener("activate", (event) => event.waitUntil(self.clients.claim()));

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
