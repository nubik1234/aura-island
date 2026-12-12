window.addEventListener("message", event => {
  if (event.source !== window || event.origin !== location.origin || event.data?.kind !== "aura-browser-track") return;
  const {title, artist, image, type, playing, duration, position} = event.data;
  if (typeof title !== "string" || !title || title.length > 300) return;
  try {
    chrome.runtime.sendMessage({title, artist, image, type, playing, duration, position}, command => {
      if (chrome.runtime.lastError || !command) return;
      window.postMessage({kind:"aura-media-command", ...command}, location.origin);
    });
  } catch { /* The extension may have been updated while this tab was open. */ }
});
