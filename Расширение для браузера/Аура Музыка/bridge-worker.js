chrome.runtime.onMessage.addListener((message, sender) => {
  let site;
  try { site = new URL(sender.url); } catch { return; }
  if (site.protocol !== "https:" ||
      !/^(?:www\.youtube\.com|music\.yandex\.(?:ru|com|kz|by))$/.test(site.hostname)) return;
  const field = (key, max) => typeof message?.[key] === "string" ? message[key].slice(0, max) : "";
  const title = field("title", 300);
  if (!title) return;
  fetch("http://127.0.0.1:43187/aura/", {
    method: "POST", credentials: "omit", cache: "no-store",
    headers: {"Content-Type": "application/json"},
    body: JSON.stringify({title, artist: field("artist", 200), image: field("image", 1500), type: field("type", 10)})
  }).catch(() => {});
});
