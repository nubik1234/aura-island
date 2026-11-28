(() => {
  if (!("mediaSession" in navigator) || location.hostname === "www.youtube.com") return;

  const session = navigator.mediaSession;
  const yandex = /^music\.yandex\.(ru|com|kz|by)$/.test(location.hostname);
  let published = null;
  let publishedKey = "";
  let timer = 0;

  const text = value => value?.trim().replace(/\s+/g, " ") || "";
  const meta = (property, name = property) =>
    text(document.querySelector('meta[property="' + property + '"],meta[name="' + name + '"]')?.content);

  function imageSource(value) {
    if (!value) return "";
    try {
      const address = new URL(value, location.href);
      return address.protocol === "https:" ||
        (address.protocol === "http:" && address.origin === location.origin) ? address.href : "";
    } catch { return ""; }
  }

  function yandexTrack() {
    const player = document.querySelector('[class*="VibePlayerBar_root"],[class*="PlayerBarDesktop_root"]') ||
      document.querySelector('footer,[class*="PlayerBar_root"]');
    if (!player) return null;
    return {
      title: text(player.querySelector('[class*="trackNameText"],a[href*="/track/"]')?.textContent),
      artist: text(player.querySelector('[class*="artists"],a[href*="/artist/"]')?.textContent),
      image: imageSource(player.querySelector('[class*="cover"] img,[class*="Cover"] img,img')?.currentSrc ||
        player.querySelector('[class*="cover"] img,[class*="Cover"] img,img')?.src)
    };
  }

  function publish() {
    const media = Array.from(document.querySelectorAll("video,audio"))
      .find(item => !item.paused && !item.ended && !item.muted && item.volume > 0 && item.readyState >= 2);
    const wavePlaying = yandex && document.querySelector('[class*="VibePlayerBar_root"] button[aria-label="Пауза"],[class*="PlayerBar_root"] button[aria-label="Пауза"],footer button[aria-label="Пауза"]');
    if (!media && !wavePlaying) {
      if (published && session.metadata === published) {
        session.metadata = null;
        session.playbackState = "none";
      }
      published = null;
      publishedKey = "";
      return;
    }

    const original = session.metadata === published ? null : session.metadata;
    const player = yandex ? yandexTrack() : null;
    const pageTitle = text(document.title);
    const siteTitle = meta("og:site_name") || location.hostname.replace(/^www\./, "");
    const title = player?.title || text(original?.title) ||
      (!yandex ? meta("og:title") || (pageTitle !== siteTitle ? pageTitle : "") : "");
    if (!title) return;

    const artist = text(original?.artist) || player?.artist || meta("video:actor", "author");
    const preview = player?.image || Array.from(original?.artwork || [])
      .map(item => imageSource(item.src)).find(Boolean) ||
      imageSource(media?.poster) || imageSource(meta("og:image", "twitter:image"));
    const key = JSON.stringify([location.href, title, artist, preview]);
    const album = original?.album || (media?.tagName === "VIDEO" && media?.videoWidth ? "Видео" : siteTitle);

    if (yandex) window.postMessage({kind:"aura-browser-track", title, artist, image:preview, type:"audio"}, location.origin);
    if (session.metadata !== published || key !== publishedKey) {
      if (original?.title === title && (!preview || original.artwork?.some(item => item.src === preview))) {
        published = null;
      } else {
        session.metadata = published = new MediaMetadata({
          title, artist, album, artwork: preview ? [{ src: preview }] : []
        });
        publishedKey = key;
      }
    }
    if (published) session.playbackState = "playing";
  }

  function update() {
    clearTimeout(timer);
    publish();
    if (yandex || Array.from(document.querySelectorAll("video,audio")).some(item => !item.paused && !item.ended))
      timer = setTimeout(update, 1500);
  }
  for (const event of ["playing", "pause", "ended", "volumechange", "loadedmetadata"])
    document.addEventListener(event, update, true);
  update();
})();
