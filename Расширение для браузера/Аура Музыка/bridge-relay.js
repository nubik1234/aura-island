window.addEventListener("message", event => {
  if (event.source !== window || event.origin !== location.origin || event.data?.kind !== "aura-browser-track") return;
  const {title, artist, image, type} = event.data;
  if (typeof title !== "string" || !title || title.length > 300) return;
  chrome.runtime.sendMessage({title, artist, image, type}).catch(() => {});
});
