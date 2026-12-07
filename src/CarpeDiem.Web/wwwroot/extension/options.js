import { settings } from "./shared.js";

const $ = (id) => document.getElementById(id);
const current = await settings();
$("server").value = current.server;
$("token").value = current.token;

$("save").onclick = async () => {
  const server = $("server").value.trim().replace(/\/+$/, "");
  const token = $("token").value.trim();
  if (!/^https?:\/\//.test(server)) {
    $("result").textContent = "The address should start with https://";
    return;
  }
  await chrome.storage.sync.set({ server, token });
  $("result").textContent = "Testing…";
  const status = await chrome.runtime.sendMessage("refresh");
  const { error } = await chrome.storage.local.get("error");
  $("result").textContent = status ? `Connected${status.name ? ` as ${status.name}` : ""} ✓` : error;
};
