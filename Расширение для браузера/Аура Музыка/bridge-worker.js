const sentCover = new Map();

async function coverAsPng(source) {
  let url;
  try { url = new URL(source); } catch { return ""; }
  if (url.protocol !== "https:" || !/^(?:avatars\.(?:mds\.)?yandex\.net|i\.ytimg\.com)$/.test(url.hostname)) return "";
  try {
    const response = await fetch(url, {credentials:"omit", signal:AbortSignal.timeout(3500)});
    if (!response.ok) return "";
    const image = await response.blob();
    if (!image.type.startsWith("image/") || image.size > 3000000) return "";
    const bitmap = await createImageBitmap(image, {resizeWidth:128, resizeQuality:"high"});
    try {
      const canvas = new OffscreenCanvas(bitmap.width, Math.min(bitmap.height, 192));
      canvas.getContext("2d").drawImage(bitmap, 0, 0, canvas.width, canvas.height);
      const bytes = new Uint8Array(await (await canvas.convertToBlob({type:"image/png"})).arrayBuffer());
      if (bytes.length > 80000) return "";
      return btoa(Array.from(bytes, value => String.fromCharCode(value)).join(""));
    } finally { bitmap.close(); }
  } catch { return ""; }
}

chrome.tabs.onRemoved.addListener(tab => sentCover.delete(tab));
chrome.runtime.onMessage.addListener((message, sender, sendResponse) => {
  let site;
  try { site = new URL(sender.url); } catch { return; }
  if (site.protocol !== "https:" || !sender.tab ||
      !/^(?:www\.youtube\.com|music\.yandex\.(?:ru|com|kz|by))$/.test(site.hostname)) return;
  const field = (key, max) => typeof message?.[key] === "string" ? message[key].slice(0, max) : "";
  const title = field("title", 300), image = field("image", 1500), tab = sender.tab.id;
  if (!title || typeof tab !== "number") return;
  const numeric = key => Number.isFinite(message?.[key]) ? message[key] : 0;
  const send = fields => fetch("http://127.0.0.1:43187/aura/", {
    method:"POST", credentials:"omit", cache:"no-store", headers:{"Content-Type":"application/json"},
    body:JSON.stringify(fields)
  });
  (async () => {
    const fields = {title, artist:field("artist", 200), image, type:field("type", 10), tab,
      playing:message.playing !== false, position:numeric("position"), duration:numeric("duration")};
    const response = await send(fields);
    sendResponse(response.status === 200 ? await response.json() : null);
    if (!response.ok || !image || sentCover.get(tab) === image) return;
    sentCover.set(tab, image);
    const png = await coverAsPng(image);
    if (sentCover.get(tab) !== image) return;
    if (png) {
      const result = await send({...fields, png});
      if (result.ok) return;
    }
    // Retry a transient cover failure without fetching the same URL on every heartbeat.
    setTimeout(() => { if (sentCover.get(tab) === image) sentCover.delete(tab); }, 10000);
  })().catch(() => { try { sendResponse(null); } catch {} });
  return true;
});
