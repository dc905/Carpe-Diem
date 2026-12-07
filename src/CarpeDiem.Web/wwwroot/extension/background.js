import { api, normalizeSite } from "./shared.js";

const POLL_MINUTES = 1;

// Pulls the status from Carpe Diem and turns the block rules on or off to match.
async function refresh() {
  let status = null;
  let error = null;
  try {
    status = await api("/status");
  } catch (e) {
    error = e.message;
  }
  await chrome.storage.local.set({ status, error, checkedAt: Date.now() });
  await applyRules(status?.blocking?.blocked ? status.blocking.sites : []);
  await chrome.action.setBadgeText({ text: status?.blocking?.blocked ? "ON" : "" });
  await chrome.action.setBadgeBackgroundColor({ color: "#111111" });
  return status;
}

async function applyRules(sites) {
  const domains = [...new Set(sites.map(normalizeSite).filter(Boolean))];
  const existing = await chrome.declarativeNetRequest.getDynamicRules();
  const addRules = domains.map((domain, i) => ({
    id: i + 1,
    priority: 1,
    action: { type: "redirect", redirect: { extensionPath: "/blocked.html" } },
    condition: { requestDomains: [domain], resourceTypes: ["main_frame"] },
  }));
  await chrome.declarativeNetRequest.updateDynamicRules({
    removeRuleIds: existing.map((r) => r.id),
    addRules,
  });
}

chrome.runtime.onInstalled.addListener(() => {
  chrome.alarms.create("poll", { periodInMinutes: POLL_MINUTES });
  refresh();
  chrome.storage.sync.get(["server", "token"]).then(({ server, token }) => {
    if (!server || !token) chrome.runtime.openOptionsPage();
  });
});
chrome.runtime.onStartup.addListener(() => {
  chrome.alarms.create("poll", { periodInMinutes: POLL_MINUTES });
  refresh();
});
chrome.alarms.onAlarm.addListener((alarm) => alarm.name === "poll" && refresh());
chrome.storage.onChanged.addListener((changes, area) => area === "sync" && refresh());

// The popup and blocked page ask for a fresh check after an action.
chrome.runtime.onMessage.addListener((message, _sender, reply) => {
  if (message === "refresh") {
    refresh().then((status) => reply(status));
    return true;
  }
  return false;
});
