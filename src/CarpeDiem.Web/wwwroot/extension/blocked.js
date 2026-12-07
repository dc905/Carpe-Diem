import { api } from "./shared.js";

const $ = (id) => document.getElementById(id);

function render(status) {
  const b = status?.blocking;
  if (!b) return;
  if (b.reason) $("reason").textContent = b.reason + ".";
  $("habits").replaceChildren(...b.unlock.filter((h) => !h.done).map((h) => {
    const button = document.createElement("button");
    button.textContent = `${h.icon} I did “${h.name}”`;
    button.onclick = async () => {
      button.disabled = true;
      try {
        await api(`/habits/${h.id}/check-in`, { method: "POST" });
      } catch (e) {
        $("reason").textContent = e.message;
      }
      render(await chrome.runtime.sendMessage("refresh"));
      if (!(await chrome.storage.local.get("status")).status?.blocking?.blocked && history.length > 1) history.back();
    };
    return button;
  }));
}

render((await chrome.storage.local.get("status")).status);
