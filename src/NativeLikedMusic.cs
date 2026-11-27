using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Accessibility;
using System.IO;

namespace Aura;

internal sealed partial class Island
{
    private const string NativeCollection = "yandexmusic://collection";
    private const int ClientObject = -4;
    private const int DocumentRole = 15;
    private const int LinkRole = 30;
    private const int ButtonRole = 43;

    private static string NewMusicExecutable => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Programs", "YandexMusic", "Яндекс Музыка.exe");

    private static bool HasNewMusicClient() => File.Exists(NewMusicExecutable);

    private static void OpenNewMusic(string path = "")
    {
        var start = new ProcessStartInfo(NewMusicExecutable) { UseShellExecute = false };
        if (path.Length != 0) start.ArgumentList.Add(path);
        Process.Start(start)?.Dispose();
    }

    internal async Task<string?> VerifyNativeMusic(string playlist)
    {
        if (playlist == "--wave") return await PlayNativeWave();
        if (playlist != "--pause")
        {
            var command = TranslateEnglishCommand(Voice.Normalize(playlist));
            const string prefix = "включи ";
            var title = command.StartsWith(prefix, StringComparison.Ordinal) ? command[prefix.Length..] : playlist;
            if (title.StartsWith("плейлист ", StringComparison.Ordinal)) title = title["плейлист ".Length..];
            return await PlayNativePlaylist(title) ?? await PlayNativeMusicSearch(title);
        }
        await RefreshMedia();
        return await MediaControl("pause", true);
    }

    private async Task<string?> PlayNativeWave()
    {
        if (!HasNewMusicClient()) return null;
        OpenNewMusic("yandexmusic:///");
        for (var attempt = 0; attempt < 18 && !closing; attempt++)
        {
            var playingWave = await Task.Run(() => VisitNativeMusic(document =>
            {
                if (document.Value != "music-application://desktop/") return false;
                foreach (var group in Descendants(document))
                {
                    var buttons = group.Children().Where(item => item.Role == ButtonRole).ToArray();
                    var previous = Array.FindIndex(buttons, item => item.Name == "предыдущая песня");
                    if (previous < 0 || previous + 2 >= buttons.Length ||
                        buttons[previous + 2].Name != "следующая песня") continue;
                    var button = buttons[previous + 1];
                    if (button.Name == "пауза") return true;
                    if (button.Name == "воспроизведение") button.Activate();
                    return false;
                }
                return false;
            }));
            if (playingWave) return "Моя волна играет в Яндекс Музыке.";
            await Task.Delay(350);
        }
        return "Не удалось запустить «Мою волну» в установленной Яндекс Музыке.";
    }

    private async Task<string?> PlayNativePlaylist(string playlist)
    {
        if (!HasNewMusicClient()) return null;
        var target = Voice.Normalize(playlist);
        var collection = target == "мне нравится" ? NativeCollection : NativeCollection + "/playlists";
        if (!await Task.Run(() => VisitNativeMusic(_ => true)))
            OpenNewMusic(collection);

        var openedCollection = false;
        var openedPlaylist = false;
        for (var attempt = 0; attempt < 23 && !closing; attempt++)
        {
            var result = await Task.Run(() => TryPlayNativePlaylist(target, ref openedPlaylist));
            if (!result && attempt is 2 or 7 or 12 or 17)
            {
                var visual = await ClickNativeMusicText(target);
                if (visual == MusicClick.Play) result = true;
                if (visual == MusicClick.Playlist) openedPlaylist = true;
            }
            if (result)
            {
                for (var check = 0; check < 12 && !closing; check++)
                {
                    if (await Task.Run(() => VisitNativeMusic(document =>
                        IsMusicPlaylist(document.Name, target) && Descendants(document).Any(item =>
                            item.Role == ButtonRole && item.Name == "пауза"))))
                        return $"Плейлист «{playlist}» играет в Яндекс Музыке.";
                    await RefreshMedia();
                    if (mediaSession is { } session && IsPlaying(session) &&
                        Voice.Normalize(session.SourceAppUserModelId).Replace(" ", "").Contains("yandex", StringComparison.Ordinal) &&
                        Voice.Normalize(session.SourceAppUserModelId).Contains("music", StringComparison.Ordinal))
                        return $"Плейлист «{playlist}» играет в Яндекс Музыке.";
                    await Task.Delay(250);
                }
                return "Нажал «Воспроизведение» в плейлисте. Плеер пока не подтвердил запуск.";
            }
            if (!openedCollection && !openedPlaylist && attempt == 4)
            {
                OpenNewMusic(collection);
                openedCollection = true;
            }
            await Task.Delay(300);
        }
        return null;
    }

    private static bool TryPlayNativePlaylist(string target, ref bool playlistRequested)
    {
        var requested = playlistRequested;
        var clicked = VisitNativeMusic(document =>
        {
            var nodes = Descendants(document).ToArray();
            if (IsMusicPlaylist(document.Name, target))
            {
                requested = true;
                foreach (var cover in nodes.Where(node => node.Role == ButtonRole && (node.Name is "просмотр обложки" or "изменить обложку")))
                {
                    var parent = cover.Parent;
                    if (parent is null) continue;
                    foreach (var button in parent.Children())
                    {
                        if (button.Role != ButtonRole) continue;
                        if (button.Name == "пауза") return true;
                        if (button.Name is "воспроизведение" or "воспроизвести" or "слушать" && button.Activate())
                            return true;
                    }
                }
                return false;
            }

            if (requested) return false;
            foreach (var link in nodes.Where(node => node.Role == LinkRole &&
                (MusicTitleMatches(node.Name, target) || MusicTitleMatches(node.Name, "плейлист " + target))))
            {
                if (!link.Activate()) continue;
                requested = true;
                break;
            }
            return false;
        });
        playlistRequested = requested;
        return clicked;
    }

    private static bool MusicTitleMatches(string name, string target) =>
        name == target || name.Replace("пост панк", "post punk") == target.Replace("пост панк", "post punk");

    private static bool IsMusicPlaylist(string title, string target)
    {
        var suffix = title.IndexOf(" слушать онлайн", StringComparison.Ordinal);
        var name = suffix < 0 ? title : title[..suffix];
        return MusicTitleMatches(name, "плейлист " + target) ||
            suffix >= 0 && MusicTitleMatches(name, target);
    }

    private static bool VisitNativeMusic(Func<MusicAccessible, bool> visit)
    {
        foreach (var process in Process.GetProcessesByName("Яндекс Музыка"))
        {
            using (process)
            {
                try
                {
                    if (process.MainWindowHandle == IntPtr.Zero) continue;
                    var windows = new List<IntPtr> { process.MainWindowHandle };
                    EnumMusicChildren(process.MainWindowHandle, (window, _) => { windows.Add(window); return true; }, IntPtr.Zero);
                    foreach (var window in windows.AsEnumerable().Reverse())
                    {
                        var iid = typeof(IAccessible).GUID;
                        if (AccessibleObjectFromWindow(window, ClientObject, ref iid, out var accessible) != 0) continue;
                        var root = new MusicAccessible(accessible, 0, null);
                        var document = Descendants(root).Prepend(root).FirstOrDefault(node => node.Role == DocumentRole);
                        if (document is not null && visit(document)) return true;
                    }
                }
                catch (Exception ex) when (ex is COMException or InvalidOperationException or
                    UnauthorizedAccessException or System.ComponentModel.Win32Exception) { }
            }
        }
        return false;
    }

    private static IEnumerable<MusicAccessible> Descendants(MusicAccessible root)
    {
        var queue = new Queue<MusicAccessible>();
        foreach (var child in root.Children()) queue.Enqueue(child);
        for (var visited = 0; visited < 1000 && queue.TryDequeue(out var node); visited++)
        {
            yield return node;
            foreach (var child in node.Children()) queue.Enqueue(child);
        }
    }

    private sealed record MusicAccessible(IAccessible Item, int ChildId, MusicAccessible? Parent)
    {
        public string? Value => Item.get_accValue(ChildId);
        public string Name => Voice.Normalize(Item.get_accName(ChildId) ?? "");
        public int Role => Item.get_accRole(ChildId) is int role ? role : 0;

        public IEnumerable<MusicAccessible> Children()
        {
            if (ChildId != 0 || Item.accChildCount is not (> 0 and <= 3000)) yield break;
            var children = new object[Item.accChildCount];
            if (AccessibleChildren(Item, 0, children.Length, children, out var count) < 0) yield break;
            for (var index = 0; index < count; index++)
            {
                if (children[index] is IAccessible child) yield return new MusicAccessible(child, 0, this);
                else if (children[index] is int id && id != 0) yield return new MusicAccessible(Item, id, this);
            }
        }

        public bool Activate()
        {
            try { Item.accDoDefaultAction(ChildId); return true; }
            catch (COMException) { return false; }
        }
    }

    [DllImport("oleacc.dll")]
    private static extern int AccessibleObjectFromWindow(IntPtr window, int objectId, ref Guid iid,
        [MarshalAs(UnmanagedType.Interface)] out IAccessible accessible);
    [DllImport("oleacc.dll")]
    private static extern int AccessibleChildren(IAccessible accessible, int start, int count,
        [Out, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 2, ArraySubType = UnmanagedType.Struct)]
        object[] children, out int obtained);
    [DllImport("user32.dll", EntryPoint = "EnumChildWindows")]
    private static extern bool EnumMusicChildren(IntPtr parent, WindowVisitor callback, IntPtr data);
}
