(() => {
  if (location.hostname === "www.youtube.com") return;

  const session = navigator.mediaSession;
  const yandex = /^music\.yandex\.(ru|com|kz|by)$/.test(location.hostname);
  let published = null;
  let publishedKey = "";
  let publishedPage = "";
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

  const playerRoots = '[class*="VibePlayerBar_root"],[class*="PlayerBarDesktop_root"],[class*="PlayerBar_root"],footer';
  const pauseLabels = 'button[aria-label*="Пауз"],button[aria-label="Pause"],button[title*="Пауз"],button[title="Pause"]';
  const waveRoot = () => {
    const visible = Array.from(document.querySelectorAll(playerRoots)).filter(root => root.getClientRects().length);
    return visible.find(root => root.querySelector(pauseLabels)) ||
      visible.find(root => root.querySelector('[class*="trackName"],a[href*="/track/"]')) || visible[0];
  };
  const coverRoot = () => document.querySelector('[class*="VibeArtistCover_cover"],[class*="VibePlayerBar_cover"],[class*="PlayerBarDesktop_cover"]');
  let yandexWasPlaying = false;

  function artworkOf(player) {
    const root = coverRoot() || player;
    const images = [root, ...root.querySelectorAll("img,[style]")];
    for (const item of images) {
      const background = getComputedStyle(item).backgroundImage;
      const match = /url\(["']?(.*?)["']?\)/.exec(background);
      const image = [item.currentSrc, item.src, item.dataset?.src, match?.[1]].map(imageSource).find(Boolean);
      if (image) return image;
    }
    return "";
  }

  function yandexTrack() {
    const player = waveRoot();
    if (!player) return null;
    return {
      title: text(player.querySelector('[class*="trackNameText"],[class*="trackName"],[class*="TrackName"],a[href*="/track/"]')?.textContent),
      artist: text(player.querySelector('[class*="artists"],a[href*="/artist/"]')?.textContent),
      image: artworkOf(player)
    };
  }

  const getAudio = () => Array.from(document.querySelectorAll("audio,video")).find(
    item => !item.ended && item.readyState >= 2 && Number.isFinite(item.duration) && item.duration > 0);
  const timeline = root => root?.querySelector('[role="slider"][aria-label*="таймкод"],[role="slider"][aria-label*="перемот"],[class*="progress"][role="slider"]');
  const clockSeconds = value => /^\d{1,2}:\d{2}(?::\d{2})?$/.test(text(value))
    ? value.split(":").reduce((total, part) => total * 60 + Number(part), 0) : 0;

  function yandexTime(media) {
    const root = waveRoot();
    const slider = timeline(root);
    const labels = slider?.getAttribute("aria-valuetext")?.split("/") || [];
    const duration = media?.duration || clockSeconds(labels[1]) || clockSeconds(root?.querySelector('[class*="duration"],[class*="Duration"]')?.textContent);
    let position = media?.currentTime || clockSeconds(labels[0]);
    if (!media && slider && !labels.length && duration > 0) {
      const current = Number(slider.getAttribute("aria-valuenow")), maximum = Number(slider.getAttribute("aria-valuemax"));
      if (maximum > 0) position = duration * Math.max(0, Math.min(1, current / maximum));
    }
    return {duration, position};
  }

  function handleCommand(command) {
    const root = waveRoot();
    if (!root) return;
    const media = getAudio();
    if (command.action === "seek") {
      if (media && Number.isFinite(command.seconds)) {
        media.currentTime = Math.max(0, Math.min(media.duration, command.seconds));
        return;
      }
      const slider = timeline(root);
      if (!slider || !Number.isFinite(command.fraction)) return;
      const bounds = slider.getBoundingClientRect();
      if (bounds.width < 2) return;
      const options = {bubbles:true, button:0, clientX:bounds.left + Math.max(0, Math.min(1, command.fraction)) * bounds.width,
        clientY:bounds.top + bounds.height / 2};
      slider.dispatchEvent(new MouseEvent("mousedown", options));
      slider.dispatchEvent(new MouseEvent("mouseup", options));
      slider.dispatchEvent(new MouseEvent("click", options));
      return;
    }
    const labels = {next:/следующ|^next/i, previous:/предыдущ|^previous/i, play:/воспроизведени|воспроизвести|слушать|^play$/i,
      shuffle:/перемеш|случайн|shuffle/i, repeat:/повтор|repeat/i, pause:/пауза|^pause$/i, toggle:/пауза|воспроизведени|воспроизвести|слушать|^(?:play|pause)$/i};
    const label = labels[command.action];
    if (!label) return;
    const button = Array.from(root.querySelectorAll('button,[role="button"]')).find(item =>
      !item.disabled && item.getAttribute("aria-disabled") !== "true" && item.getClientRects().length &&
      label.test(item.getAttribute("aria-label") || item.title || item.getAttribute("data-tooltip-content") || ""));
    if (!button && command.action === "toggle" && media) {
      if (media.paused) media.play().catch(() => {});
      else media.pause();
      return;
    }
    if (button) button.click();
    else if (media && command.action === "pause") media.pause();
    else if (media && command.action === "play") media.play().catch(() => {});
  }

  if (yandex) window.addEventListener("message", event => {
    if (event.source === window && event.origin === location.origin && event.data?.kind === "aura-media-command")
      handleCommand(event.data);
  });

  function publish() {
    const media = Array.from(document.querySelectorAll("video,audio"))
      .find(item => !item.paused && !item.ended && !item.muted && item.volume > 0 && item.readyState >= 2);
    const wavePlaying = yandex && (waveRoot()?.querySelector(pauseLabels) || !published && session?.playbackState === "playing");
    if (wavePlaying || yandex && media) yandexWasPlaying = true;
    if (!media && !wavePlaying && !(yandex && yandexWasPlaying && waveRoot())) {
      if (published && session?.metadata === published) {
        session.metadata = null;
        session.playbackState = "none";
      }
      published = null;
      publishedKey = "";
      return;
    }

    const original = !published || session?.metadata !== published || yandex && publishedPage === location.href
      ? session?.metadata : null;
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

    if (yandex) window.postMessage({kind:"aura-browser-track", title, artist, image:preview, type:"audio",
      playing:!!(media || wavePlaying), ...yandexTime(getAudio())}, location.origin);
    if (!session) return;
    if (session.metadata !== published || key !== publishedKey) {
      if (original !== published && original?.title === title && (!preview || original.artwork?.some(item => item.src === preview))) {
        published = null;
      } else {
        session.metadata = published = new MediaMetadata({
          title, artist, album, artwork: preview ? [{ src: preview }] : []
        });
        publishedKey = key;
        publishedPage = location.href;
      }
    }
    if (published) session.playbackState = media || waveRoot()?.querySelector(pauseLabels) ? "playing" : "paused";
  }

  function update() {
    clearTimeout(timer);
    publish();
    if (yandex || Array.from(document.querySelectorAll("video,audio")).some(item => !item.paused && !item.ended))
      timer = setTimeout(update, yandex ? 750 : 1500);
  }
  for (const event of ["playing", "pause", "ended", "volumechange", "loadedmetadata"])
    document.addEventListener(event, update, true);
  update();
})();
