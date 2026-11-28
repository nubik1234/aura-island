(() => {
  if (location.hostname !== "www.youtube.com" || !("mediaSession" in navigator)) return;

  function videoId(url) {
    if (url.pathname === "/watch") return url.searchParams.get("v");
    return /^\/(?:shorts|live)\/([A-Za-z0-9_-]{11})(?:\/|$)/.exec(url.pathname)?.[1];
  }

  let previous, activeId;

  function currentVideo() {
    const player = document.querySelector("#movie_player");
    const media = player?.querySelector("video") ?? document.querySelector("ytd-reel-video-renderer[is-active] video");
    return {player, media};
  }

  window.addEventListener("message", event => {
    if (event.source !== window || event.origin !== location.origin || event.data?.kind !== "aura-media-command") return;
    const {player, media} = currentVideo();
    if (!media || player?.classList.contains("ad-showing")) return;
    const command = event.data;
    if (command.action === "pause" || command.action === "toggle" && !media.paused) media.pause();
    else if (command.action === "play" || command.action === "toggle") media.play().catch(() => {});
    else if (command.action === "seek" && Number.isFinite(media.duration) && Number.isFinite(command.seconds))
      media.currentTime = Math.max(0, Math.min(media.duration, command.seconds));
    else if (command.action === "next" || command.action === "previous") {
      const selector = command.action === "next" ? ".ytp-next-button" : ".ytp-prev-button";
      const button = player?.querySelector(selector);
      if (button && button.getAttribute("aria-disabled") !== "true" && !button.disabled) button.click();
    }
    publish();
  });
  function publish() {
    const url = new URL(location.href);
    const id = videoId(url);
    if (!id || !/^[A-Za-z0-9_-]{11}$/.test(id)) return;
    const {player, media} = currentVideo();
    if (!media || media.ended || media.readyState < 2 || player?.classList.contains("ad-showing")) return;
    if (!media.paused) activeId = id;
    if (media.paused && activeId !== id) return;

    const heading = document.querySelector("ytd-watch-metadata h1, ytd-reel-video-renderer[is-active] h2");
    const playerLink = player?.querySelector("a.ytp-title-link");
    const linkMatches = playerLink?.href && videoId(new URL(playerLink.href, url)) === id;
    const current = navigator.mediaSession.metadata;
    const title = (linkMatches ? playerLink.textContent.trim() : "") || heading?.textContent.trim() ||
      document.title.replace(/\s*[-–]\s*YouTube\s*$/i, "").trim();
    if (!title || /^YouTube$/i.test(title)) return;

    const author = document.querySelector("ytd-watch-metadata #channel-name a")?.textContent.trim() ||
      current?.artist || "YouTube";
    const preview = "https://i.ytimg.com/vi/" + id + "/hqdefault.jpg";
    window.postMessage({kind:"aura-browser-track", title, artist:author, image:preview, type:"video", playing:!media.paused, duration:media.duration, position:media.currentTime}, location.origin);
    const key = id + "\n" + title + "\n" + author;
    if (key === previous && current?.title === title &&
        current.artwork.some(image => image.src === preview)) return;

    navigator.mediaSession.metadata = new MediaMetadata({
      title, artist: author, album: "YouTube",
      artwork: [{ src: preview, sizes: "480x360", type: "image/jpeg" }]
    });
    previous = key;
  }

  // YouTube changes the video without loading a new document.
  document.addEventListener("playing", publish, true);
  document.addEventListener("pause", publish, true);
  document.addEventListener("seeked", publish, true);
  document.addEventListener("yt-navigate-finish", publish);
  setInterval(publish, 750);
  publish();
})();
