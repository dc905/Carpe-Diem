import { api, settings } from "./shared.js";

const $ = (id) => document.getElementById(id);

function render(status, error) {
  $("error").hidden = !error;
  $("error").textContent = error || "";
  if (!status) {
    $("state").textContent = error ? "Not connected" : "Checking…";
    return;
  }
  const b = status.blocking;
  $("state").textContent = b.blocked ? `🔒 ${b.reason}` : `🔓 Sites unlocked · ${status.today.habitsDone}/${status.today.habitsDue} habits done`;
  $("state").className = `state ${b.blocked ? "locked" : "open"}`;

  $("unlock").hidden = b.unlock.length === 0;
  $("habits").replaceChildren(...b.unlock.map((h) => {
    const button = document.createElement("button");
    button.className = `habit ${h.done ? "done" : ""}`;
    button.disabled = h.done;
    button.textContent = `${h.icon} ${h.name}${h.done ? " ✓" : ""}`;
    button.title = h.done ? "Done for today" : "Check in";
    button.onclick = () => act(() => api(`/habits/${h.id}/check-in`, { method: "POST" }));
    return button;
  }));

  $("focus-on").hidden = !status.focus;
  $("focus-off").hidden = !!status.focus;
  if (status.focus) {
    const end = new Date(status.focus.endsAt);
    $("focus-text").textContent = `Focusing on “${status.focus.label}” until ${end.toLocaleTimeString([], { hour: "numeric", minute: "2-digit" })}`;
  }
}

async function act(work) {
  try {
    await work();
  } catch (e) {
    render(null, e.message);
    return;
  }
  const status = await chrome.runtime.sendMessage("refresh");
  const { error } = await chrome.storage.local.get("error");
  render(status, error);
}

document.querySelectorAll("[data-min]").forEach((button) => {
  button.onclick = () => act(() => api("/focus/start", { method: "POST", body: JSON.stringify({ minutes: Number(button.dataset.min), label: "Focus" }) }));
});
$("stop").onclick = () => act(() => api("/focus/stop", { method: "POST" }));
$("open").onclick = async (e) => {
  e.preventDefault();
  const { server } = await settings();
  if (server) chrome.tabs.create({ url: server });
  else chrome.runtime.openOptionsPage();
};

const cached = await chrome.storage.local.get(["status", "error"]);
render(cached.status, cached.error);
act(async () => { });
