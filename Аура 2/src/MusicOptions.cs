using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Windows.Media;

namespace Aura;

internal sealed partial class Island
{
    private Button? like, shuffle, repeat;
    private Border? favoritesPanel;
    private bool? syncShuffle;
    private MediaPlaybackAutoRepeatMode? syncRepeat;
    private bool changingMusicMode;
    private TimeSpan previousMusicPosition;
    private DateTimeOffset musicSeekUntil;

    private static string MusicKey(string title, string artist) => $"{title.Trim()}\u001f{artist.Trim()}";

    private void RecordMusic(string sessionKey)
    {
        var today = DateOnly.FromDateTime(DateTime.Now);
        var looped = trackLength.TotalSeconds >= 10 && previousMusicPosition >= trackLength - TimeSpan.FromSeconds(4)
            && trackPosition.TotalSeconds < 4 && DateTimeOffset.Now >= musicSeekUntil;
        previousMusicPosition = trackPosition;
        if (musicDay == today && trackKey == sessionKey && !looped) return;
        musicDay = today;
        trackKey = sessionKey;
        var day = settings.Today;
        day.Tracks++;
        var label = string.IsNullOrWhiteSpace(artist) ? track : $"{track} — {artist}";
        day.TrackPlays.TryGetValue(label, out var count);
        day.TrackPlays[label] = count + 1;
    }

    private void SetupMusicOptions(FrameworkElement view)
    {
        favoritesPanel = At<Border>(view, "FavoritesPanel");
        like = Bind(view, "Like", ToggleFavorite);
        shuffle = Bind(view, "Shuffle", () => _ = ChangeMusicMode(true));
        repeat = Bind(view, "Repeat", () => _ = ChangeMusicMode(false));
        Bind(view, "Favorites", () =>
        {
            if (favoritesPanel is null) return;
            var opening = favoritesPanel.Visibility != Visibility.Visible;
            favoritesPanel.Visibility = opening ? Visibility.Visible : Visibility.Collapsed;
            if (!opening) return;
            PopulateFavorites();
            favoritesPanel.BringIntoView();
        });
    }

    private void ToggleFavorite()
    {
        if (currentMusicKey.Length == 0) return;
        var match = settings.Favorites.FindIndex(item => SameTrack(item.Key, currentMusicKey));
        if (match >= 0) settings.Favorites.RemoveAt(match);
        else settings.Favorites.Insert(0, new FavoriteTrack(currentMusicKey, track, artist));
        Save();
        PopulateFavorites();
        RefreshMusicButtons();
    }

    private static bool SameTrack(string first, string second) =>
        StringComparer.OrdinalIgnoreCase.Equals(first, second);

    private void PopulateFavorites()
    {
        if (page.Content is not FrameworkElement view || favoritesPanel?.Visibility != Visibility.Visible) return;
        At<ItemsControl>(view, "FavoriteRows").ItemsSource = settings.Favorites.Select(item =>
            new FavoriteEntry(item.Title, item.Artist, new ClickCommand(() =>
            {
                settings.Favorites.Remove(item);
                Save();
                PopulateFavorites();
                RefreshMusicButtons();
            }))).ToArray();
        At<TextBlock>(view, "EmptyFavorites").Visibility =
            settings.Favorites.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void RefreshMusicButtons()
    {
        if (like is null || shuffle is null || repeat is null) return;
        var liked = currentMusicKey.Length > 0 && settings.Favorites.Any(item => SameTrack(item.Key, currentMusicKey));
        SetMusicGlyph(like, liked ? "heart-filled" : "heart");
        like.ToolTip = liked ? "Убрать из понравившихся" : "Добавить в понравившиеся";
        like.IsEnabled = currentMusicKey.Length > 0 && !BrowserAudioOnly;
        SetMusicGlyph(shuffle, "shuffle");
        shuffle.SetResourceReference(Control.BackgroundProperty, syncShuffle == true ? "ThemeGlow" : "ThemeButton");
        shuffle.ToolTip = syncShuffle is null ? "Перемешивание зависит от плеера" :
            syncShuffle == true ? "Перемешивание включено" : "Перемешивание выключено";
        SetMusicGlyph(repeat, syncRepeat == MediaPlaybackAutoRepeatMode.Track ? "repeat-one" : "repeat");
        repeat.SetResourceReference(Control.BackgroundProperty, syncRepeat is MediaPlaybackAutoRepeatMode.List or MediaPlaybackAutoRepeatMode.Track
            ? "ThemeGlow" : "ThemeButton");
        repeat.ToolTip = syncRepeat switch
        {
            MediaPlaybackAutoRepeatMode.Track => "Повтор трека",
            MediaPlaybackAutoRepeatMode.List => "Повтор очереди",
            MediaPlaybackAutoRepeatMode.None => "Повтор выключен",
            _ => "Повтор зависит от плеера"
        };
        shuffle.IsEnabled = repeat.IsEnabled = BrowserControlsAvailable && !browserVideo || mediaSession is not null && !changingMusicMode && !BrowserAudioOnly;
    }

    private static MediaPlaybackAutoRepeatMode NextRepeat(MediaPlaybackAutoRepeatMode? mode) => mode switch
    {
        MediaPlaybackAutoRepeatMode.List => MediaPlaybackAutoRepeatMode.Track,
        MediaPlaybackAutoRepeatMode.Track => MediaPlaybackAutoRepeatMode.None,
        _ => MediaPlaybackAutoRepeatMode.List
    };

    private async Task ChangeMusicMode(bool changeShuffle)
    {
        if (QueueBrowserCommand(changeShuffle ? "shuffle" : "repeat")) return;
        var session = mediaSession;
        if (session is null || changingMusicMode) return;
        changingMusicMode = true;
        RefreshMusicButtons();
        try
        {
            var info = session.GetPlaybackInfo();
            var requestedShuffle = !(info.IsShuffleActive ?? false);
            var requestedRepeat = NextRepeat(info.AutoRepeatMode);
            var accepted = changeShuffle ? await session.TryChangeShuffleActiveAsync(requestedShuffle) :
                await session.TryChangeAutoRepeatModeAsync(requestedRepeat);
            if (!accepted)
            {
                Announce(changeShuffle ? "Этот плеер не поддерживает перемешивание из Ауры" :
                    "Этот плеер не поддерживает повтор из Ауры");
                return;
            }
            await RefreshMedia();
        }
        catch (Exception) { Announce("Плеер не ответил на команду"); }
        finally { changingMusicMode = false; RefreshMusicButtons(); }
    }

    private sealed record FavoriteEntry(string Title, string Artist, ICommand Remove);
}



