using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Media;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media.Imaging;
using Windows.Media.Control;
using Windows.Storage.Streams;
using Windows.UI.Notifications;
using Windows.UI.Notifications.Management;

namespace Aura;

internal sealed partial class Island
{
    private GlobalSystemMediaTransportControlsSessionManager? mediaManager;
    private GlobalSystemMediaTransportControlsSession? mediaSession;
    private string track = "", artist = "", trackKey = "", artKey = "", currentMusicKey = "";
    private DateOnly musicDay;
    private DateTimeOffset nextThumbnailAttempt;
    private string lastPlayingSource = "", metadataSource = "";
    private DateTimeOffset keepMusicUntil;
    private string compactTrack = "";
    private BitmapImage? compactArt;

    private static bool IsPlaying(GlobalSystemMediaTransportControlsSession session)
    {
        try { return session.GetPlaybackInfo().PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing; }
        catch (System.Runtime.InteropServices.COMException) { return false; }
    }
    private BitmapImage? art;
    private bool playing, canSeek, updatingMedia;
    private TimeSpan trackPosition, trackLength;
    private UserNotificationListener? listener;
    private DateTimeOffset notificationStart;
    private bool checkingNotifications;
    internal static string? InstalledVoiceDirectory
    {
        get
        {
            var path = Path.Combine(AppContext.BaseDirectory, "voice-folder.txt");
            try { return File.Exists(path) ? File.ReadAllText(path).Trim() : null; }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return null; }
        }
    }

    internal static string ModelDirectory
    {
        get
        {
            if (InstalledVoiceDirectory is { Length: > 0 } installed)
            {
                var selected = Path.Combine(installed, "vosk-model-small-ru-0.22");
                if (File.Exists(Path.Combine(selected, "am", "final.mdl"))) return selected;
            }
            DirectoryInfo? folder = new DirectoryInfo(AppContext.BaseDirectory);
            for (var level = 0; folder is not null && level < 5; level++, folder = folder.Parent)
            {
                var model = Path.Combine(folder.FullName, "Голос", "vosk-model-small-ru-0.22");
                if (File.Exists(Path.Combine(model, "am", "final.mdl"))) return model;
            }
            return Path.Combine(AppContext.BaseDirectory, "Голос", "vosk-model-small-ru-0.22");
        }
    }

    private void Tick()
    {
        if ((long)uptime.Elapsed.TotalSeconds != trackedSecond) ExtraTick();
        UpdateAutomationAndSystem();
        _ = RefreshSteamDownloads();
        var now = DateTimeOffset.Now;
        var second = (long)uptime.Elapsed.TotalSeconds;
        if (second != trackedSecond)
        {
            var (app, fullscreen, pid) = Desktop.Foreground();
            var shouldHide = settings.HideFullscreen && fullscreen || settings.HideInBrowsers && now >= keepVisibleUntil && BrowserName(app).Length > 0;
            if (shouldHide && IsVisible && !capturing && actionSearch is null)
            {
                SetOpen(false);
                Hide();
            }
            else if (!IsVisible && !capturing && !hiddenByUser && !shouldHide) Show();
            RefreshIdleClock(shouldHide);

            if (!Desktop.Idle() && app.Length > 0)
            {
                if (pid > 0 && !settings.AppPaths.ContainsKey(app))
                {
                    try
                    {
                        using var process = System.Diagnostics.Process.GetProcessById(pid);
                        if (process.MainModule is { } module)
                        {
                            settings.AppPaths[app] = module.FileName;
                            var friendly = module.FileVersionInfo.FileDescription;
                            if (!string.IsNullOrWhiteSpace(friendly)) settings.AppNames[app] = friendly;
                        }
                    }
                    catch (Exception error) when (error is ArgumentException or InvalidOperationException or
                        System.ComponentModel.Win32Exception or NotSupportedException) { }
                }
                var apps = settings.Today.Apps;
                apps[app] = apps.GetValueOrDefault(app) + 1;
                if (focus.IsRunning) focusApps[app] = focusApps.GetValueOrDefault(app) + 1;
            }
            if (focus.IsRunning) settings.Today.FocusSeconds++;
            if (trackedSecond / 30 != second / 30) Save();
            trackedSecond = second;
        }
        if (settings.City.Length > 0 && now >= nextWeather)
        {
            if (weatherPage is { } forecastView) _ = LoadWeatherCards(forecastView, false);
            else _ = RefreshWeather(settings.City);
        }
        if (timerSet && Remaining == TimeSpan.Zero)
        {
            timer.Stop();
            timerSet = false;
            settings.Today.Timers++;
            Save();
            if (pomodoro && !pomodoroBreak)
            {
                pomodoroBreak = true;
                StartTimer(5 * 60);
                Notify("Помодоро: 5 минут отдыха");
            }
            else
            {
                RingTimer(pomodoro ? "Помодоро завершён" : "Таймер завершён");
                pomodoro = false;
            }
        }
        if(screen=="Заметки" && journalTab==1 && now>=nextDueRefresh && page.Content is FrameworkElement journal){
            nextDueRefresh=now.AddMinutes(1);
            foreach(TodoRow row in At<System.Windows.Controls.ItemsControl>(journal,"TodoList").Items)row.RefreshTime();
        }
        CheckReminders(now);
        if (wakePending && now > wakeUntil) wakePending = false;
        Refresh();
    }

    private void Notify(string message)
    {
        Announce(message);
        if (focus.IsRunning || verify || !settings.ReminderNotifications) return;
        if (!alarmRinging) PlayReminderSound();
    }

    private void TimerStart()
    {
        if (showStopwatch)
        {
            stopwatch.Start();
            return;
        }
        if (timerSet)
        {
            timer.Start();
            return;
        }
        if (!int.TryParse(minutesBox?.Text, out var minutes) || !int.TryParse(secondsBox?.Text, out var seconds) ||
            minutes is < 0 or > 1440 || seconds is < 0 or > 59 || minutes * 60 + seconds is <= 0 or > 86400)
        {
            Announce("Укажи время от 1 секунды до 24 часов");
            return;
        }
        pomodoro = false;
        StartTimer(minutes * 60 + seconds);
    }

    private void StartTimer(int seconds)
    {
        timerLength = TimeSpan.FromSeconds(seconds);
        timerSet = true;
        timer.Restart();
        if (minutesBox is not null) minutesBox.Text = (seconds / 60).ToString();
        if (secondsBox is not null) secondsBox.Text = (seconds % 60).ToString();
        Announce($"Таймер   {Format(timerLength)}");
    }

    private void ToggleFocus()
    {
        if (focus.IsRunning) focus.Stop();
        else
        {
            focusApps.Clear();
            focus.Restart();
        }
        Save();
        if (screen == "Фокус") Navigate("Фокус");
        Announce(focus.IsRunning ? "Фокус включён" : "Сеанс фокуса завершён");
    }

    private void AddReminder(string message, TimeSpan delay)
    {
        settings.Reminders.Add(new Reminder(message, DateTimeOffset.Now + delay));
        Save();
        Announce("Напоминание сохранено");
    }

    private void Launch(Shortcut shortcut)
    {
        if (verify) return;
        try { OpenShortcut(shortcut); Announce($"Открываю: {shortcut.Name}"); }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        { Announce("Программа не открылась"); }
    }

    private async Task<string> Screenshot()
    {
        if (verify) return "Команда скриншота распознана";
        if (capturing) return "Снимок уже делается";
        capturing = true;
        var visible = IsVisible;
        try
        {
            Hide();
            await Task.Delay(225);
            var path = await Task.Run(Desktop.Capture);
            settings.Today.Screenshots++;
            Save();
            Announce("Снимок сохранён");
            return $"Снимок сохранён: {path}";
        }
        catch (Exception) { Announce("Не удалось сохранить снимок"); return "Не удалось сохранить снимок"; }
        finally
        {
            capturing = false;
            if (visible && !hiddenByUser) Show();
        }
    }

    private void Snip()
    {
        SetOpen(false);
        try { Desktop.Open("ms-screenclip:"); }
        catch (Exception) { Announce("Не удалось открыть «Ножницы»"); }
    }

    private void OpenScreenshots()
    {
        try { Desktop.Open(Directory.CreateDirectory(Path.Combine(Preferences.Folder, "Скриншоты")).FullName); }
        catch (Exception) { Announce("Папка скриншотов не открылась"); }
    }

    private async Task SetVoice(bool enable)
    {
        if(reading){Toast2("Сначала останови суфлёр");return;}
        if (voiceStarting) return;
        if (!enable)
        {
            voice?.Dispose();
            voice = null;
            settings.Listen = false;
            wakePending = false;
            Save();
            Announce("Микрофон выключен");
            return;
        }
        if (string.IsNullOrWhiteSpace(settings.Name) && !AskAssistantName()) return;
        if (!Directory.Exists(ModelDirectory))
        {
            Announce("Не найдена русская модель голоса. Переустанови Ауру последним установщиком.");
            return;
        }
        voiceStarting = true;
        Refresh();
        try
        {
            var next = await Task.Run(() => new Voice(ModelDirectory,
                (text, audio) => Dispatcher.BeginInvoke(new Action(() => _ = ReceiveSpeech(text, audio))),
                error => Dispatcher.BeginInvoke(new Action(() => VoiceError(error))),
                () => voiceBusy || dictating, AddressedVoice,
                () => Dispatcher.BeginInvoke(new Action(() =>
                {
                    if(!wakePending || voiceBusy || closing || voice==null || DateTimeOffset.Now>wakeUntil || DateTimeOffset.Now>=wakeLimit)return;
                    wakeUntil=DateTimeOffset.Now.AddSeconds(12);
                    assistantDismiss?.Stop();assistantDismiss?.Start();
                }))));
            if (closing) { next.Dispose(); return; }
            voice = next;
            settings.Listen = true;
            Save();
            Announce($"Слушаю обращение «{settings.Name}»");
        }
        catch (Exception error)
        {
            settings.Listen = false;
            Save();
            VoiceError(error);
        }
        finally { voiceStarting = false; Refresh(); }
    }

    private void VoiceError(Exception error)
    {
        voice?.Dispose();
        voice = null;
        settings.Listen = false;
        Save();
        Announce("Микрофон недоступен. Проверь подключение и разрешения Windows.");
        if (verify) throw new InvalidOperationException("Voice initialization", error);
    }

    private void ExecuteVoice(string command, string spoken, long current, string language)
    {
        command = NormalizeActionPhrase(command);
        if (TryAwakeCommand(command) || TryAssistantMode(command, current) || TryRadioVoiceCommand(command, current)) return;
        switch (command)
        {
            case "открой радио": if (!verify) _ = ShowRadioStations(); return;
            case "найди музыку": if (!verify) ShowMusicSearch(); return;
            case "покажи текст песни": if (!verify) _ = ShowTrackLyrics(); return;
            case "покажи итоги недели": if (!verify) ShowWeeklyReport(); return;
            case "открой островок":
            case "покажи островок": Reveal(); return;
            case "закончили":
            case "хватит": wakePending = false; Announce("Жду обращения по имени"); return;
            case "сверни":
            case "сверни островок": SetOpen(false); return;
            case "поставь следующий трек":
            case "включи следующую песню":
            case "включи следующий трек":
            case "переключи на следующий трек":
            case "следующий трек": ShowCommandResult(MediaControl("next"), current); return;
            case "поставь предыдущий трек":
            case "включи предыдущую песню":
            case "включи предыдущий трек":
            case "переключи на предыдущий трек":
            case "предыдущий трек": ShowCommandResult(MediaControl("previous"), current); return;
            case "поставь видео на паузу":
            case "поставь ролик на паузу":
            case "останови видео":
            case "пауза ютуб":
            case "останови музыку":
            case "останови воспроизведение":
            case "выключи музыку":
            case "останови трек":
            case "пауза":
            case "поставь музыку на паузу":
            case "пауза музыки": ShowCommandResult(MediaControl("pause"), current); return;
            case "включи музыку":
            case "продолжи видео":
            case "продолжи музыку": ShowCommandResult(MediaControl("play"), current); return;
            case "выключи сигнал":
            case "останови сигнал":
            case "выключи звук таймера": StopTimerAlarm(); return;
            case "пауза таймера":
            case "останови таймер":
                if (alarmRinging) StopTimerAlarm();
                else { timer.Stop(); Announce("Таймер на паузе"); }
                return;
            case "продолжи таймер":
                if (timerSet) { timer.Start(); Announce("Таймер продолжен"); }
                else Announce("Сначала задай время таймера");
                return;
            case "сбрось таймер": StopTimerAlarm(); pomodoro = false; timer.Reset(); timerSet = false; Announce("Таймер сброшен"); return;
            case "запусти секундомер": stopwatch.Restart(); Announce("Секундомер запущен"); return;
            case "останови секундомер": stopwatch.Stop(); Announce($"Секундомер   {Format(stopwatch.Elapsed)}"); return;
            case "включи фокус": if (!focus.IsRunning) ToggleFocus(); return;
            case "выключи фокус": if (focus.IsRunning) ToggleFocus(); return;
            case "сделай скрин":
            case "сними экран":
            case "сфотографируй экран":
            case "сделать скрин":
            case "сделать скриншот":
            case "сделать снимок экрана":
            case "take a screenshot":
            case "take screenshot":
            case "сделай скриншот":
            case "сделай снимок экрана": ShowCommandResult(Screenshot(), current); return;
            case "покажи итоги": Reveal(); Navigate("Итоги"); return;
            case "сколько времени":
            case "который час": Announce(DateTime.Now.ToString("HH:mm")); return;
        }

        if (command is "прочитай экран" or "read the screen")
        {
            ShowCommandResult(ReadScreenText(), current);
            return;
        }
        if (IsScreenQuestion(command))
        {
            ShowCommandResult(AnalyzeScreen(command, language), current);
            return;
        }
        if (TryFileVoiceCommand(command, current) || TryPcUtilityCommand(command) || TryMusicVolumeCommand(command, current)) return;
        if (TryWindowCommand(command, current) || TryPlaylistCommand(command, current)) return;
        if (command.StartsWith("поставь таймер", StringComparison.Ordinal) ||
            command.StartsWith("таймер на ", StringComparison.Ordinal))
        {
            var duration = Voice.Duration(command);
            if (duration > 0) { pomodoro = false; StartTimer(duration); }
            else Announce("Скажи, на сколько поставить таймер");
            return;
        }
        if (command.StartsWith("открой ", StringComparison.Ordinal) ||
            command.StartsWith("перейди на ", StringComparison.Ordinal) ||
            command.StartsWith("запусти ", StringComparison.Ordinal))
        {
            var name = command.StartsWith("открой ", StringComparison.Ordinal)
                ? command["открой ".Length..] : command.StartsWith("запусти ", StringComparison.Ordinal)
                    ? command["запусти ".Length..] : command["перейди на ".Length..];
            var shortcut = ResolveShortcut(name);
            var wantsApp = IsAppRequest(name);
            var appName = System.Text.RegularExpressions.Regex.Replace(name, @"^(?:приложени[ея]|программу)\s+", "");
            var isYandexMusic = SimilarNameScore(appName, "Яндекс Музыка") >= 80 ||
                appName is "музыка яндекс" or "yandex music" or "яндекс мьюзик";
            if (!isYandexMusic && shortcut is not null && (!wantsApp || !TrySiteUri(shortcut.Path, out _))) Launch(shortcut);
            else ShowCommandResult(OpenSpokenTarget(name, spoken), current);
            return;
        }
        command=System.Text.RegularExpressions.Regex.Replace(command,@"^(создай напоминание|поставь напоминание|напомни мне) ","напомни ");
        if(command.StartsWith("добавь в заметку ") || command.StartsWith("запиши в заметку ")){
            if(AppendSpokenNote(command[(command.IndexOf("в заметку ",StringComparison.Ordinal)+"в заметку ".Length)..])){
                journalTab=0;
                if(screen=="Заметки")Navigate("Заметки");
                Announce("Текст добавлен в заметку");
            }
            return;
        }
        command=System.Text.RegularExpressions.Regex.Replace(command,@"^(создай заметку|добавь заметку|добавь в заметки|запиши в заметки|запиши заметку|сделай заметку) ","запиши ");
        if (command.StartsWith("запиши ", StringComparison.Ordinal) && !command.StartsWith("запиши в список дел ", StringComparison.Ordinal))
        {
            var note = command["запиши ".Length..];
            var title = note.Length > 40 ? note[..40].TrimEnd() + "…" : note;
            AddJournalNote(title, note);
            journalTab = 0;
            if (screen == "Заметки") Navigate("Заметки");
            Announce("Добавлено в заметки");
            return;
        }
        if (command.StartsWith("напомни ", StringComparison.Ordinal))
        {
            if ((TryScheduledVoiceReminder(spoken, out var scheduled) && scheduled is not null) || (scheduled=RelativeReminder(command)) is not null)
            {
                settings.Reminders.Add(scheduled);
                Save();
                journalTab = 2;
                if (screen == "Заметки") Navigate("Заметки");
                Announce(scheduled.Mode==ReminderMode.Once?$"Напомню {scheduled.Due.LocalDateTime:dd.MM в HH:mm}":"Напоминание добавлено");
            }
            else if (TryVoiceReminder(command, out var reminder, out var delay))
            {
                AddReminder(reminder, delay);
                journalTab = 2;
                if (screen == "Заметки") Navigate("Заметки");
            }
            else SetAssistantStage(AssistantStage.Error, "Скажи, о чём и через сколько напомнить.");
            return;
        }
        var todoPrefix = new[] { "добавь дело ", "добавь задачу ", "добавь в список дел ", "запиши в список дел " }
            .FirstOrDefault(prefix => command.StartsWith(prefix, StringComparison.Ordinal));
        if (todoPrefix is not null)
        {
            var task=command[todoPrefix.Length..];
            var match=System.Text.RegularExpressions.Regex.Match(Voice.ClockDigits(task),$@"^(.+?) до (?<day>{DayWords})(?: (?:в )?{ClockWords})?$");
            var due=match.Success?SpokenDue(match):null;
            if(match.Success && due==null){Announce("Проверь время дедлайна.");return;}
            AddTodo(match.Success?match.Groups[1].Value:task,due);
            journalTab = 1;
            if (screen == "Заметки") Navigate("Заметки");
            Announce(due is {} d?$"Дело добавлено · до {d.LocalDateTime:dd.MM HH:mm}":"Дело добавлено");
            return;
        }
        if (command.StartsWith("отметь дело ", StringComparison.Ordinal))
        {
            var title = command["отметь дело ".Length..];
            var item = settings.Todos.FirstOrDefault(todo => !todo.Done && Voice.Normalize(todo.Text) == title);
            if (item is null) SetAssistantStage(AssistantStage.Error, "Активное дело с таким названием не найдено.");
            else
            {
                item.Done = true;
                Save();
                journalTab = 1;
                if (screen == "Заметки") Navigate("Заметки");
                Announce("Дело отмечено выполненным");
            }
            return;
        }
        if (System.Text.RegularExpressions.Regex.IsMatch(command,
            @"^(?:открой|запусти|включи|выключи|переключи|поставь|останови|нажми|закрой|добавь|удали|сделай|отметь|перейди|напомни)(?:\s|$)"))
        {
            SetAssistantStage(AssistantStage.Error, "Команда не выполнена. Уточни, что именно нужно сделать.");
            return;
        }
        responseStarted = true;
        _ = AnswerQuestion(command, current, language);
    }

    private async Task RefreshMedia()
    {
        if (updatingMedia || closing) return;
        updatingMedia = true;
        try
        {
            mediaManager ??= await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            var preferred = mediaManager.GetCurrentSession();
            var active = preferred is not null && IsPlaying(preferred) ? preferred :
                mediaManager.GetSessions().Where(IsPlaying)
                    .OrderByDescending(candidate => candidate.SourceAppUserModelId == lastPlayingSource)
                    .FirstOrDefault();
            audibleMetadata = false;
            mediaSession = active ?? preferred;
            if (active is null)
            {
                ProbeBrowserAudio();
                if (DateTimeOffset.Now < audibleUntil)
                {
                    var matching = mediaManager.GetSessions()
                        .Where(candidate => BrowserName(candidate.SourceAppUserModelId) == audibleBrowser &&
                            candidate.GetPlaybackInfo().PlaybackStatus is
                                GlobalSystemMediaTransportControlsSessionPlaybackStatus.Opened or
                                GlobalSystemMediaTransportControlsSessionPlaybackStatus.Changing)
                        .Take(2).ToArray();
                    if (matching.Length == 1) mediaSession = matching[0];
                }
            }
            if (mediaSession is null)
            {
                track = artist = artKey = currentMusicKey = mediaSourceLabel = "";
                mediaVideo = false;
                syncShuffle = null;
                syncRepeat = null;
                art = null;
                playing = canSeek = false;
                ProbeBrowserAudio();
                Refresh();
                return;
            }
            var info = mediaSession.GetPlaybackInfo();
            syncShuffle = info.IsShuffleActive;
            syncRepeat = info.AutoRepeatMode;
            playing = info.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            var source = mediaSession.SourceAppUserModelId;
            mediaSourceLabel = BrowserName(source);
            mediaVideo = info.PlaybackType == Windows.Media.MediaPlaybackType.Video;
            if (playing)
            {
                if (lastPlayingSource != source)
                {
                    compactTrack = "";
                    compactArt = null;
                }
                lastPlayingSource = source;
                keepMusicUntil = DateTimeOffset.Now.AddSeconds(6);
            }
            else if (source == lastPlayingSource &&
                info.PlaybackStatus is GlobalSystemMediaTransportControlsSessionPlaybackStatus.Paused
                    or GlobalSystemMediaTransportControlsSessionPlaybackStatus.Stopped
                    or GlobalSystemMediaTransportControlsSessionPlaybackStatus.Closed)
            {
                keepMusicUntil = DateTimeOffset.MinValue;
            }
            canSeek = info.Controls.IsPlaybackPositionEnabled;
            var timing = mediaSession.GetTimelineProperties();
            trackPosition = timing.Position;
            nativeSample=Environment.TickCount64; nativeRate=info.PlaybackRate ?? 1;
            trackLength = timing.EndTime;
            if (playing && DateTimeOffset.Now - timing.LastUpdatedTime is { TotalSeconds: >= 0 and < 86400 } offset)
                trackPosition += TimeSpan.FromTicks((long)(offset.Ticks * (info.PlaybackRate ?? 1)));
            var metadata = await mediaSession.TryGetMediaPropertiesAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(4));
            mediaVideo |= metadata.PlaybackType == Windows.Media.MediaPlaybackType.Video;
            audibleMetadata = !playing && DateTimeOffset.Now < audibleUntil && mediaSourceLabel == audibleBrowser &&
                info.PlaybackStatus is GlobalSystemMediaTransportControlsSessionPlaybackStatus.Opened or
                    GlobalSystemMediaTransportControlsSessionPlaybackStatus.Changing &&
                !string.IsNullOrWhiteSpace(metadata.Title);
            if (string.IsNullOrWhiteSpace(metadata.Title) && source == metadataSource && track.Length > 0)
            {
                Refresh();
                return;
            }
            metadataSource = source;
            track = metadata.Title ?? "";
            artist = metadata.Artist ?? "";
            if (playing) compactTrack = track;
            var key = string.Join("|", mediaSession.SourceAppUserModelId, track, artist);
            currentMusicKey = track.Length == 0 ? "" : MusicKey(track, artist);
            if (playing && !mediaVideo && currentMusicKey.Length > 0) RecordMusic(key);
            if (key != artKey)
            {
                artKey = key;
                art = null;
                nextThumbnailAttempt = DateTimeOffset.MinValue;
            }
            if (art is null && metadata.Thumbnail is not null && DateTimeOffset.Now >= nextThumbnailAttempt)
            {
                nextThumbnailAttempt = DateTimeOffset.Now.AddSeconds(8);
                using var stream = await metadata.Thumbnail.OpenReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(4));
                if (stream.Size is > 0 and <= 8000000)
                {
                    using var input = stream.GetInputStreamAt(0);
                    using var reader = new DataReader(input);
                    var count = await reader.LoadAsync((uint)stream.Size);
                    var data = new byte[count];
                    reader.ReadBytes(data);
                    using var memory = new MemoryStream(data);
                    var image = new BitmapImage();
                    image.BeginInit();
                    image.CacheOption = BitmapCacheOption.OnLoad;
                    image.DecodePixelWidth = 144;
                    image.StreamSource = memory;
                    image.EndInit();
                    art = image;
                }
            }
            if (playing) compactArt = art;
            Refresh();
        }
        catch (Exception)
        {
            if (!playing) ProbeBrowserAudio();
            Refresh();
        }
        finally { updatingMedia = false; }
    }

    private async Task<string> MediaControl(string action, bool liveCheck = false)
    {
        if (verify && !liveCheck) return $"Медиакоманда: {action}";
        if (QueueBrowserCommand(action)) return "Передаю команду в браузер";
        var current = mediaSession;
        if (BrowserAudioOnly && mediaManager is not null)
        {
            var browserSessions = mediaManager.GetSessions()
                .Where(item => BrowserName(item.SourceAppUserModelId) == audibleBrowser).Take(2).ToArray();
            if (browserSessions.Length == 1) current = browserSessions[0];
            else if (current is not null && BrowserName(current.SourceAppUserModelId) != audibleBrowser) current = null;
        }
        if (!BrowserAudioOnly && action == "pause" && mediaManager is not null)
        {
            current = mediaManager.GetSessions().FirstOrDefault(session =>
                Voice.Normalize(session.SourceAppUserModelId).Replace(" ", "") == "ruyandexdesktopmusic" &&
                IsPlaying(session)) ?? current;
        }
        if (BrowserAudioOnly && current is null)
        {
            const string message = "Браузер не передал управление. Проверь, что расширение Ауры включено, и обнови вкладку.";
            Announce(message);
            return message;
        }
        if (current is null) { Announce("Нет активного плеера Windows"); return "Нет активного плеера Windows"; }
        try
        {
            var done = action switch
            {
                "next" => await current.TrySkipNextAsync(),
                "previous" => await current.TrySkipPreviousAsync(),
                "pause" => await current.TryPauseAsync(),
                "play" => await current.TryPlayAsync(),
                _ => await current.TryTogglePlayPauseAsync()
            };
            if (!done) Announce("Плеер не поддерживает эту команду");
            await RefreshMedia();
            return done ? action switch
            {
                "play" => "Воспроизведение включено", "pause" => "Музыка на паузе",
                "next" => "Следующий трек", "previous" => "Предыдущий трек", _ => "Плеер переключён"
            } : "Плеер не поддерживает эту команду";
        }
        catch (Exception) { Announce("Плеер не отвечает"); return "Плеер не отвечает"; }
    }

    private async Task Seek(double seconds)
    {
        if (QueueBrowserCommand("seek", seconds)) return;
        if (!canSeek || mediaSession is null) return;
        musicSeekUntil = DateTimeOffset.Now.AddSeconds(5);
        try
        {
            if (!await mediaSession.TryChangePlaybackPositionAsync(TimeSpan.FromSeconds(seconds).Ticks))
                Announce("Перемотка недоступна");
        }
        catch (Exception) { Announce("Перемотка недоступна"); }
    }

    private async Task<bool> ReadNotifications(bool ask)
    {
        if (listener is not null) return true;
        try
        {
            var source = UserNotificationListener.Current;
            var access = ask ? await source.RequestAccessAsync() : source.GetAccessStatus();
            if (access != UserNotificationListenerAccessStatus.Allowed)
            {
                if (ask) Announce("Windows не разрешила доступ к уведомлениям");
                return false;
            }
            listener = source;
            notificationStart = DateTimeOffset.Now;
            listener.NotificationChanged += NotificationChanged;
            return true;
        }
        catch (Exception)
        {
            if (ask) Announce("Доступ к уведомлениям недоступен для этой сборки");
            return false;
        }
    }

    private void StopNotifications()
    {
        if (listener is null) return;
        listener.NotificationChanged -= NotificationChanged;
        listener = null;
    }

    private void NotificationChanged(UserNotificationListener sender, UserNotificationChangedEventArgs change)
    {
        if (change.ChangeKind != UserNotificationChangedKind.Added) return;
        Dispatcher.BeginInvoke(new Action(async () =>
        {
            if (focus.IsRunning || listener is null || checkingNotifications) return;
            checkingNotifications = true;
            try
            {
                var alerts = await sender.GetNotificationsAsync(NotificationKinds.Toast);
                var item = alerts.FirstOrDefault(alert => alert.Id == change.UserNotificationId);
                if (item is null || item.CreationTime < notificationStart) return;
                var app = item.AppInfo.DisplayInfo.DisplayName;
                if (!app.Contains("Telegram", StringComparison.OrdinalIgnoreCase) &&
                    !app.Contains("Discord", StringComparison.OrdinalIgnoreCase)) return;
                var text = item.Notification.Visual.GetBinding(KnownNotificationBindings.ToastGeneric)?
                    .GetTextElements().FirstOrDefault()?.Text;
                Announce(string.IsNullOrWhiteSpace(text) ? app : $"{app} · {text}");
            }
            catch (Exception) { }
            finally { checkingNotifications = false; }
        }));
    }
}
























