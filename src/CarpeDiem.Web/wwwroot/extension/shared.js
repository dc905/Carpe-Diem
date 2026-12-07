// Shared by the background worker, the popup, the options page and the blocked page.
export async function settings() {
  const { server = "", token = "" } = await chrome.storage.sync.get(["server", "token"]);
  return { server: server.replace(/\/+$/, ""), token };
}

export async function api(path, init = {}) {
  const { server, token } = await settings();
  if (!server || !token) throw new Error("Open the extension options and add your server address and key.");
  const response = await fetch(`${server}/api/v1${path}`, {
    ...init,
    headers: { "Authorization": `Bearer ${token}`, "Content-Type": "application/json", ...(init.headers || {}) },
  });
  if (response.status === 401) throw new Error("That key doesn't work any more. Create a new one in Carpe Diem → Settings → Focus.");
  if (!response.ok) throw new Error(`Carpe Diem answered ${response.status}.`);
  return response.status === 204 ? null : response.json();
}

export function normalizeSite(site) {
  return site.trim().toLowerCase().replace(/^https?:\/\//, "").replace(/^www\./, "").split(/[/?#]/)[0];
}
