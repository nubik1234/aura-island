(() => {
  if (location.hostname !== "www.youtube.com" || !("mediaSession" in navigator)) return;

  function videoId(url) {
    if (url.pathname === "/watch") return url.searchParams.get("v");
    return /^\/(?:shorts|live)\/([A-Za-z0-9_-]{11})(?:\/|$)/.exec(url.pathname)?.[1];
  }

  let previous;
  function publish() {
    const url = new URL(location.href);
    const id = videoId(url);
    if (!id || !/^[A-Za-z0-9_-]{11}$/.test(id)) return;
    const player = document.querySelector("#movie_player");
    const media = player?.querySelector("video") ?? document.querySelector("ytd-reel-video-renderer[is-active] video");
    if (!media || media.paused || media.ended || media.readyState < 2 || player?.classList.contains("ad-showing")) return;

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
    window.postMessage({kind:"aura-browser-track", title, artist:author, image:preview, type:"video"}, location.origin);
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
  document.addEventListener("yt-navigate-finish", publish);
  setInterval(publish, 1200);
  publish();
})();
