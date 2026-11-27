(() => {
  const url = new URL(location.href);
  const allowedHost = /^music\.yandex\.(ru|com|kz|by)$/.test(url.hostname);
  const action = url.searchParams.get("aura_action");
  if (!allowedHost || url.protocol !== "https:" || !["play", "liked", "playlist", "themed", "tracks"].includes(action)) return;

  const stamp = Number(url.searchParams.get("aura_at"));
  const age = Date.now() - stamp;
  if (!Number.isFinite(stamp) || age < -5000 || age > 90000) return;
  const title = url.searchParams.get("aura_playlist") ?? "";
  url.searchParams.delete("aura_action");
  url.searchParams.delete("aura_at");
  url.searchParams.delete("aura_playlist");
  history.replaceState(history.state, "", url);

  const normalize = value => value.toLowerCase().replaceAll("ё", "е").replace(/[^\p{L}\d]+/gu, " ").trim();
  const play = [
    'button[aria-label="Воспроизведение"]', 'button[aria-label="Воспроизвести"]',
    'button[aria-label="Слушать"]', 'button[aria-label="Play"]',
    'button[title="Воспроизвести"]', 'button[title="Слушать"]',
    'button[aria-label^="Воспроизвести "]', 'button[aria-label^="Слушать "]' 
  ].join(",");
  const root = url.pathname === "/" || /^\/(home|vibe)(\/|$)/.test(url.pathname);
  const scopes = root ? ['[aria-label="Моя волна"]', '[class*="VibePlayerBar_root"]'] :
    ['[class*="PlaylistHeader"]', '[class*="ContentHeader"]', 'main'];
  const shown = element => element.getClientRects().length > 0;

  function openMatchedPlaylist() {
    const desired = normalize(title);
    const links = Array.from(document.querySelectorAll('a[href*="/playlists"], a[href*="/playlist"]'));
    const candidates = new Map();
    for (const link of links) {
      if (!shown(link) || !link.href) continue;
      const destination = new URL(link.href, url);
      if (destination.origin !== url.origin) continue;
      const labels = [link.textContent, link.getAttribute("aria-label"), link.getAttribute("title"), link.querySelector("img[alt]")?.alt]
        .filter(Boolean).map(normalize);
      const liked = labels.some(label => label === "мне нравится" || label === "liked songs" || label === "любимые треки" || label === "понравившиеся треки" || label === "понравившиеся песни");
      if (action === "liked" ? liked : desired && labels.includes(desired))
        candidates.set(destination.pathname + destination.search, destination);
    }
    if (candidates.size !== 1) return false;
    const destination = candidates.values().next().value;
    destination.searchParams.set("aura_action", "play");
    destination.searchParams.set("aura_at", String(Date.now()));
    location.assign(destination.href);
    return true;
  }

  function playOnPage() {
    for (const scope of scopes) {
      const buttons = Array.from(document.querySelectorAll(scope))
        .flatMap(container => Array.from(container.querySelectorAll(root ? play + ',button[class*="VibePlayerBar_button_play"]' : play)));
      const button = buttons.find(item => {
        if (!shown(item) || item.disabled || item.getAttribute("aria-disabled") === "true" || item.getAttribute("aria-label") === "Пауза") return false;
        const inGlobalPlayer = item.closest("footer,[class*='PlayerBar_root']");
        return !inGlobalPlayer || root && item.closest('[class*="VibePlayerBar_root"]');
      });
      if (button) { button.click(); return true; }
    }
    return false;
  }

  function playSearchResult() {
    const main = document.querySelector("main");
    if (!main) return false;
    if (action === "themed") {
      const theme = normalize(title).replaceAll(" ", "");
      const cards = Array.from(main.querySelectorAll('[aria-label^="Моя волна "]'));
      const card = cards.find(item => normalize(item.getAttribute("aria-label"))
        .replace(/^моя волна (?:по жанру |треки исполнителя )?/, "").replaceAll(" ", "") === theme);
      const button = card?.querySelector(play);
      if (button && shown(button) && !button.disabled) { button.click(); return true; }
      return false;
    }
    for (const link of main.querySelectorAll('a[href*="/track"]')) {
      const row = link.closest('li,[role="listitem"],[class*="TrackSnippet"]');
      const button = row?.querySelector(play);
      if (button && shown(button) && !button.disabled) { button.click(); return true; }
    }
    return false;
  }

  function fallback() {
    if (action !== "playlist" && action !== "themed") return;
    const next = new URL(action === "playlist" ? "/" : "/search", url);
    if (action === "themed") {
      next.searchParams.set("text", title);
      next.searchParams.set("type", "tracks");
    }
    next.searchParams.set("aura_action", action === "playlist" ? "themed" : "tracks");
    next.searchParams.set("aura_at", String(Date.now()));
    next.searchParams.set("aura_playlist", title);
    location.assign(next.href);
  }

  const until = Date.now() + 10000;
  const attempt = () => {
    const performed = action === "play" ? playOnPage() :
      action === "playlist" || action === "liked" ? openMatchedPlaylist() : playSearchResult();
    if (performed) return;
    if (Date.now() < until) setTimeout(attempt, 450);
    else fallback();
  };
  attempt();
})();
