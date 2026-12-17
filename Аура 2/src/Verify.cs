using System;
using System.IO;
using System.Linq;
using System.Windows.Controls;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using Vosk;
using Windows.Media.SpeechSynthesis;
using Windows.Storage.Streams;

namespace Aura;

internal sealed partial class Island
{
    public async Task Verify(string folder)
    {
        void Check(bool condition, string step)
        {
            if (!condition) throw new InvalidOperationException(step);
        }

        void Render(string name)
        {
            UpdateLayout();
            var bitmap = new RenderTargetBitmap((int)ActualWidth, (int)ActualHeight, 96, 96,
                PixelFormats.Pbgra32);
            bitmap.Render(shell);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var stream = File.Create(Path.Combine(folder, name + ".png"));
            encoder.Save(stream);
        }

        Navigate("Время");
        var timeView = (FrameworkElement)page.Content;
        Check(ReferenceEquals(At<Button>(timeView, "TimerTab").Background, Resources["ThemeAccent"]),
            "timer tab follows theme");
        At<Button>(timeView, "WatchTab").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        timeView = (FrameworkElement)page.Content;
        Check(ReferenceEquals(At<Button>(timeView, "WatchTab").Background, Resources["ThemeAccent"]) &&
            At<Button>(timeView, "Start").Height == At<Button>(timeView, "Pause").Height &&
            At<Button>(timeView, "Pause").Height == At<Button>(timeView, "Reset").Height,
            "stopwatch tab and aligned controls");
        At<Button>(timeView, "TimerTab").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(BrowserName("ru.yandex.desktop.music").Length == 0 && BrowserName("browser") == "Яндекс Браузер",
            "native music distinguished from browser");
        Navigate("Обзор");

        Check(rail.RowDefinitions.Count == navigation.Count, "sidebar slots");
        foreach (var mistake in new[] { "дисковод", "дискриминант", "дск орд" })
        {
            Check(NormalizeWindowTarget("приложение " + mistake) == "discord", "Discord pronunciation alias");
            Check(PreferWindowTranscript("давай закроем дискорд", "давай закроем " + mistake),
                "prefers clearer Discord transcript");
        }
        Check(!PreferWindowTranscript("закрой дискорд", "закрой steam"), "preserve different app targets");
        File.WriteAllText(Path.Combine(folder, "Речь Discord.txt"), "Три варианта проверены.");
        Check(NormalizeActionPhrase("можешь запустить игру контр страйк пожалуйста") == "запусти игру контр страйк" &&
            NormalizeActionPhrase("давай закроем приложение дискорд") == "закрой приложение дискорд" &&
            DesktopAppAlias("контр страйк") == "counter strike 2", "forgiving game and close commands");
        var game = ParseSteamManifest("\"appid\" \"730\" \"name\" \"Counter-Strike 2\"");
        Check(game?.Id == "730" && SimilarNameScore(DesktopAppAlias("кс 2"), game.Name) == 100,
            "Steam game catalog and spoken alias");
        var testContract = Path.Combine(folder, "Контрольный договор.txt");
        File.WriteAllText(testContract, "Контрольный файл");
        Check(FindAcrossDisks("контрольный договор", false, folder).Single() == testContract &&
            FindAcrossDisks("договор", false, folder).Single() == testContract, "exact and partial file search");
        File.WriteAllText(Path.Combine(folder, "Команды ПК.txt"), "Проверены варианты фраз, каталог Steam и поиск файла.");
        Check(TryScheduledVoiceReminder("Моисей, напомни про урок каждый день в 10:00", out var daily) &&
            daily is { Mode: ReminderMode.Daily } && daily.Due.LocalDateTime.Hour == 10, "daily reminder speech");
        var futureDate = DateTime.Today.AddDays(3).ToString("dd.MM.yyyy");
        Check(TryScheduledVoiceReminder($"Моисей, напомни про встречу {futureDate} в 16:00", out var dated) &&
            dated is { Mode: ReminderMode.Once } && dated.Due.LocalDateTime.Hour == 16, "dated reminder speech");
        using (var sampleTone = new WaveFileReader(BuildReminderTone(new[] { 72, 76, 79 })))
            Check(sampleTone.Length > 0 && sampleTone.WaveFormat.SampleRate == 22050, "reminder audio format");
        Check(TryScheduledVoiceReminder("Моисей, напомни пройти дейлик когда открою стим", out var appReminder) &&
            appReminder is { Mode: ReminderMode.Application, Process: "steam" }, "application reminder speech");
        var reminderTime = DateTimeOffset.Now;
        using (var ownReminderProcess = System.Diagnostics.Process.GetCurrentProcess())
        {
            settings.Reminders.Add(new Reminder("Проверка запуска", reminderTime, ReminderMode.Application,
                ownReminderProcess.ProcessName));
            CheckReminders(reminderTime);
            Check(settings.Reminders.Last().LastDay == DateOnly.FromDateTime(reminderTime.LocalDateTime),
                "application reminder records the day");
            observedReminderApps.Clear();
            nextReminderProcessCheck = DateTimeOffset.MinValue;
            banner = "Контроль повторного запуска";
            CheckReminders(reminderTime.AddSeconds(3));
            Check(banner == "Контроль повторного запуска", "application reminder never repeats the same day");
            settings.Reminders.RemoveAt(settings.Reminders.Count - 1);
        }
        File.WriteAllText(Path.Combine(folder, "Расписание.txt"), "Проверены ежедневное, разовое напоминания, запуск программы раз в день и звук.");
        Check(TryPcUtilityCommand("открой микшер громкости") &&
            TryPcUtilityCommand("покажи диспетчер задач") && !TryPcUtilityCommand("открой игру"),
            "Windows utility commands");
        Navigate("Время");
        var alarmView = (FrameworkElement)page.Content;
        Check(ReferenceEquals(At<TextBlock>(alarmView, "AlarmVolumeLabel").Foreground, Resources["ThemeAccent"]),
            "alarm level is readable");
        Navigate("Запуск");
        var launchView = (FrameworkElement)page.Content;
        var shortcutGroups = At<ItemsControl>(launchView, "Groups");
        Check(shortcutGroups.Items.Count > 0 && shortcutGroups.Items[0] is ShortcutSection group &&
            group.Entries.Length > 0 && group.Entries[0].Edit.CanExecute(null) && group.Entries[0].Remove.CanExecute(null),
            "launcher offers shortcut edit and remove");
        Navigate("Обзор");
        StartBrowserBridge(43189);
        Check(browserBridge is not null, "browser bridge starts without administrator privileges");
        using (var client = new System.Net.Http.HttpClient())
        {
            const string address = "http://127.0.0.1:43189/aura/";
            using var disallowed = await client.PostAsync(address, new System.Net.Http.StringContent("{}"));
            Check((int)disallowed.StatusCode == 403, "browser bridge rejects ordinary websites");
            using var request = new System.Net.Http.HttpRequestMessage(System.Net.Http.HttpMethod.Post, address);
            request.Headers.Add("Origin", BridgeOrigin);
            request.Content = new System.Net.Http.StringContent(System.Text.Json.JsonSerializer.Serialize(
                new { title = "Sub-Floor", artist = "Forsch", type = "audio", tab = 7, duration = 240, position = 30 }));
            using var accepted = await client.SendAsync(request);
            Check((int)accepted.StatusCode == 204, "browser bridge accepts the extension origin");
            await Task.Delay(150);
            Check(BrowserBridgeActive && MediaTitle == "Sub-Floor" && MediaSubtitle.Contains("Forsch"),
                "direct browser title appears in the island");
            Check(browserDuration.TotalSeconds == 240 && browserPosition.TotalSeconds == 30 &&
                QueueBrowserCommand("seek", 120), "browser timing and seek are available");
            using var poll = new System.Net.Http.HttpRequestMessage(System.Net.Http.HttpMethod.Post, address);
            poll.Headers.Add("Origin", BridgeOrigin);
            poll.Content = new System.Net.Http.StringContent(
                System.Text.Json.JsonSerializer.Serialize(new { title = "Sub-Floor", tab = 7, duration = 240 }));
            using var queued = await client.SendAsync(poll);
            using var result = System.Text.Json.JsonDocument.Parse(await queued.Content.ReadAsStringAsync());
            Check(result.RootElement.GetProperty("action").GetString() == "seek" &&
                result.RootElement.GetProperty("fraction").GetDouble() == .5, "browser command reaches its tab");
        }
        browserBridge?.Close();
        browserTrackExpires = DateTimeOffset.MinValue;
        File.WriteAllText(Path.Combine(folder, "Браузерный канал.txt"), "Передача названия и исполнителя проверена.");
        Check(TryVolumePhrase("сделай потише музыку", out var change, out var absolute, out var system)
            && change == -10 && !absolute && !system, "relative music volume");
        Check(TryVolumePhrase("поставь громкость на 35", out change, out absolute, out system)
            && change == 35 && absolute && !system, "absolute music volume");
        Navigate("Параметры");
        var appearance = (FrameworkElement)page.Content;
        var browserGuide = At<Border>(appearance, "BrowserExtensionGuide");
        var guideButton = At<Button>(appearance, "ShowBrowserExtensionGuide");
        Check(browserGuide.Visibility == Visibility.Collapsed, "browser guide starts collapsed");
        guideButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(browserGuide.Visibility == Visibility.Visible, "browser guide opens");
        guideButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(browserGuide.Visibility == Visibility.Collapsed, "browser guide closes");
        File.WriteAllText(Path.Combine(folder, "Инструкция браузера.txt"), "Инструкция открывается и закрывается.");

        At<Slider>(appearance, "Transparency").Value = .42;
        Check(Math.Abs(shell.Opacity - .42) < .001, "live opacity slider");
        DisplayAssistant(AssistantStage.Done, "Проверка оформления");
        Check(assistantPopup is not null && Math.Abs(assistantPopup.Opacity - .42) < .001,
            "assistant follows island opacity");
        var originalTheme = settings.Theme;
        for (var palette = 3; palette <= 6; palette++)
        {
            SetTheme(palette);
            Check(Math.Abs(shell.Opacity - .42) < .001, "theme preserves opacity");
            Check(ReferenceEquals(compactWave.BarBrush, Resources["ThemeMeter"]) &&
                iconTint.Color == ((SolidColorBrush)Resources["ThemeAccent"]).Color &&
                ReferenceEquals(assistantPopup!.Pane.Background, Resources["ThemeTop"]) &&
                ReferenceEquals(assistantPopup.FacePlate.Background, Resources["ThemeButton"]) &&
                ReferenceEquals(assistantPopup.Dismiss.Background, Resources["ThemeButton"]) &&
                ReferenceEquals(assistantPopup.Reply.Foreground, Resources["ThemeInk"]), "theme propagates");
        }
        At<Slider>(appearance, "Transparency").Value = 1;
        assistantPopup?.Hide();
        SetTheme(originalTheme);
        Navigate("Обзор");
        var musicView = (FrameworkElement)page.Content;
        var elapsedLabel = At<TextBlock>(musicView, "Position");
        var lengthLabel = At<TextBlock>(musicView, "Length");
        SetTheme(3);
        Check(ReferenceEquals(elapsedLabel.Foreground, Resources["ThemeAccent"]) &&
            ReferenceEquals(lengthLabel.Foreground, Resources["ThemeAccent"]), "player time uses theme accent");
        var green = iconFinish.GradientStops[0].Color;
        SetTheme(4);
        Check(iconFinish.GradientStops[0].Color != green &&
            At<Button>(musicView, "Favorites").Content is System.Windows.Controls.Image, "music glyphs use theme finish");
        SetTheme(originalTheme);
        File.WriteAllText(Path.Combine(folder, "Громкость и оформление.txt"),
            "Проверены команды громкости, ползунок и четыре цветовые темы.");

        async Task CheckSpokenReply(string phrase, string expected)
        {
            Hear(phrase);
            for (var attempt = 0; attempt < 40 && assistantPopup?.Message.Contains(expected) != true; attempt++)
                await Task.Delay(100);
            Check(assistantPopup?.Message.Contains(expected) == true,
                $"Voice route for {phrase}: {assistantPopup?.Message}");
        }

        Hear("Аура");
        Check(wakePending && assistantPopup?.Message.Contains("Скажи команду") == true,
            "confirmed name opens the follow-up window");
        var followup = SelectSpeechTranscript("поставь видео на паузу",
            new MultilingualSpeech.Result("Аура", "ru"), true);
        Check(followup?.Text == "поставь видео на паузу",
            "a name-only second transcript does not replace the follow-up command");
        wakeUntil = DateTimeOffset.Now.AddSeconds(-1);
        wakePending = false;
        Hear(followup!.Text, followup.Language, acceptedFollowup: true);
        await Task.Delay(500);
        Check(assistantPopup?.Message.Contains("Медиакоманда: pause") == true,
            "a command accepted in time completes after the listening window expires");
        Check(SelectSpeechTranscript("поставь видео на паузу", null, false) is null,
            "unaddressed speech outside the follow-up is ignored");
        File.WriteAllText(Path.Combine(folder, "Команда после имени.txt"),
            "Проверены отдельное обращение, сохранение команды и завершение после окончания окна ожидания.");

        Check(IsFastSpeechCommand("выполни программу подпитски") &&
            IsFastSpeechCommand("поставь видео на паузу") &&
            !IsFastSpeechCommand("объясни почему не открываются подписки"),
            "fast commands bypass the second recognizer without intercepting questions");
        Check(TryRecognizeSite("подписки", "подписки", out var subscriptionUrl) &&
            subscriptionUrl.EndsWith("/feed/subscriptions", StringComparison.Ordinal),
            "subscription route points to the YouTube feed");
        await CheckSpokenReply("Аура, выполни программу подпитски", "Открываю www.youtube.com");
        File.WriteAllText(Path.Combine(folder, "Быстрые команды.txt"),
            "Подписки YouTube и пауза проходят быстрым путём. Свободный вопрос остаётся вопросом.");

        await CheckSpokenReply("Аура, понял", "Хорошо.");
        var incompleteModelFolder = Directory.CreateDirectory(Path.Combine(folder, "Неполная модель")).FullName;
        File.WriteAllText(Path.Combine(incompleteModelFolder, "qwen2.5-1.5b-instruct-q4_k_m.gguf"), "GGUF");
        try
        {
            await localAnswers.Ask("Что такое радуга?", "Аура", System.Threading.CancellationToken.None,
                modelFolder: incompleteModelFolder);
            Check(false, "an incomplete answer model must be rejected");
        }
        catch (InvalidDataException) { }
        File.WriteAllText(Path.Combine(folder, "Проверка файла модели.txt"),
            "Неполная модель отклонена. Подтверждения обрабатываются без модели.");

        await CheckSpokenReply("Аура, открой чад же пяти", "Открываю chatgpt.com");
        Check(NormalizeWindowTarget("диск") == "discord" && NormalizeWindowTarget("скотт") == "discord" &&
            NormalizeWindowTarget("дисковод") == "discord", "Discord speech aliases");
        var gameMode = new AssistantMode("Игровой режим", "", true);
        settings.AssistantModes.Add(gameMode);
        await CheckSpokenReply("Аура, включи игровой режим", "Режим «Игровой режим» включён.");
        settings.AssistantModes.Remove(gameMode);
        settings.AssistantAvatar = "raccoon";
        Check(AssistantAvatar() is null && settings.AssistantAvatar == "raccoon", "standard avatar preserves preference");
        settings.AssistantAvatar = "";
        settings.HiddenTabs.Add("Погода");
        Navigate("Обзор");
        var weatherTab = navigation.Single(tab => tab.Name == "Погода").Button;
        Check(weatherTab.Visibility == Visibility.Collapsed &&
            rail.RowDefinitions[Grid.GetRow(weatherTab)].Height.IsAuto, "hidden tab reclaims its space");
        settings.HiddenTabs.Remove("Погода");
        Navigate("Обзор");

        Check(ChangeKeyboardLayout("Ghbdtn") == "Привет" && ChangeKeyboardLayout("руддщ") == "hello", "selected layout conversion");
        Check(TryAwakeCommand("не спать на 30 минут") && stayAwake && awakeTimer.IsEnabled &&
            awakeTimer.Interval == TimeSpan.FromMinutes(30), "timed stay awake");
        Check(TryAwakeCommand("разреши сон") && !stayAwake && !awakeTimer.IsEnabled, "restore sleep");
        Check(SearchActions().Any(item => item.Label == "Итоги недели"), "quick command inventory");
        settings.Pet = 1;
        UpdatePet();
        Check(petWindow is null, "pets disabled");
        settings.Pet = 0;
        var uploaded = Directory.CreateDirectory(Path.Combine(folder, "Передача")).FullName;
        var (phoneServer, phoneAddress) = await StartPhoneTransfer(System.Net.IPAddress.Loopback, uploaded,
            _ => { }, System.Threading.CancellationToken.None);
        await using (phoneServer)
        {
            using var phone = new System.Net.Http.HttpClient();
            using var unknown = await phone.GetAsync(new Uri(new Uri(phoneAddress), "/"));
            Check(unknown.StatusCode == System.Net.HttpStatusCode.NotFound, "phone upload requires the QR token");
            using var payload = new System.Net.Http.MultipartFormDataContent();
            payload.Add(new System.Net.Http.StringContent("контрольный файл"), "file", "test.txt");
            using var upload = await phone.PostAsync(phoneAddress, payload);
            Check(upload.IsSuccessStatusCode &&
                File.ReadAllText(Directory.GetFiles(uploaded).Single()) == "контрольный файл", "phone upload saves selected file");
        }
        File.AppendAllText(Path.Combine(folder, "Инструменты 1.4.txt"), "\nПроверены токен ссылки и загрузка файла через локальный HTTP.");
        var steamDownload = ReadSteamTransfer("""
            "appid" "730"
            "name" "Counter-Strike 2"
            "StateFlags" "1026"
            "BytesToDownload" "1000"
            "BytesDownloaded" "400"
            """);
        Check(steamDownload is { Id: "730", Received: 400, Total: 1000 }, "Steam download manifest parses bytes");
        await CheckSpokenReply("Аура, можешь сделать скрин?", "Команда скриншота распознана");
        await CheckSpokenReply("Аура, поставь видео на паузу", "Медиакоманда: pause");
        await CheckSpokenReply("Аура, включи следующий трек", "Медиакоманда: next");
        await CheckSpokenReply("Аура, открою яндекс музыку", "Открываю");
        await CheckSpokenReply("Аура, включи понравившиеся третья", "aura_action=liked");
        await CheckSpokenReply("Аура, включил лучший плейлист", "aura_action=playlist");
        if (FindWindowTarget("discord", out _) is not null)
        {
            await CheckSpokenReply("Аура, закрой дис корт", "Выбрано окно");
            await CheckSpokenReply("Аура, закрой дискомфорт", "Выбрано окно");
            await CheckSpokenReply("Аура, закроют Discord", "Выбрано окно");
            File.WriteAllText(Path.Combine(folder, "Окно Discord.txt"), "Все три фразы нашли открытое приложение.");
        }
        await CheckSpokenReply("Аура, открой с тим", "Открываю «Steam»");
        await CheckSpokenReply("Аура, открой приложение стим", "Открываю «Steam»");
        await CheckSpokenReply("Аура, сделай потише музыку", "Громкость: -10");
        await CheckSpokenReply("Аура, поставь громкость на тридцать пять процентов", "Громкость: 35");
        await CheckSpokenReply("Аура, выключи неизвестную функцию", "Команда не выполнена");
        using (var process = System.Diagnostics.Process.GetCurrentProcess())
        {
            long ResidentMiB()
            {
                process.Refresh();
                return process.WorkingSet64 / (1024 * 1024);
            }
            var before = ResidentMiB();
            var peak = before;
            var answer = localAnswers.Ask("Что такое радуга? Ответь одним предложением.", "Аура",
                System.Threading.CancellationToken.None);
            while (!answer.IsCompleted)
            {
                peak = Math.Max(peak, ResidentMiB());
                await Task.Delay(100);
            }
            Check(!string.IsNullOrWhiteSpace(await answer) && localAnswers.ActiveModel?.Contains("1.5b") == true,
                "lightweight language model");
            File.WriteAllText(Path.Combine(folder, "Команды и память.txt"),
                $"Голосовые маршруты пройдены. ОЗУ (МиБ): до {before}, пик {peak}, после {ResidentMiB()}.");
        }

        Check(IsScreenQuestion("что изображено на экране"), "screen question routing");
        Check(IsScreenQuestion("что за машина на экране"), "visual object question routing");
        using (var fixture = new System.Drawing.Bitmap(400, 300))
        using (var graphics = System.Drawing.Graphics.FromImage(fixture))
        using (var image = new MemoryStream())
        {
            graphics.Clear(System.Drawing.Color.White);
            graphics.FillEllipse(System.Drawing.Brushes.Red, 80, 30, 240, 240);
            fixture.Save(image, System.Drawing.Imaging.ImageFormat.Png);
            var result = await LocalAnswers.DescribeImage(image.ToArray(), "What color and shape is the object?");
            File.WriteAllText(Path.Combine(folder, "Анализ изображения.txt"), result);
            Check(result.Contains("red", StringComparison.OrdinalIgnoreCase) &&
                result.Contains("circle", StringComparison.OrdinalIgnoreCase), "visual image inference");
        }

        Hear("Аура, включи следующий трек");
        await Task.Delay(600);
        Check(assistantPopup?.Message.Contains("Медиакоманда: next") == true,
            "voice next track reaches the player");
        settings.HideFullscreen = false;
        Check(!timerSet, "initial timer");
        Hear("поставь таймер на пять минут");
        Check(!timerSet, "wake word required");
        Hear("Аура, поставь таймер на пять минут");
        Check(timerSet && timerLength == TimeSpan.FromMinutes(5), "one-phrase timer");
        Hear("Аура, пауза таймера");
        Check(!timer.IsRunning, "follow-up pause");
        Hear("Аура, продолжи таймер");
        Check(timer.IsRunning, "second follow-up");
        Hear("Аура, сбрось таймер");
        Check(!timerSet, "timer reset");
        Check(Voice.Duration("двадцать пять минут тридцать секунд") == 1530, "combined duration");
        Hear("Аура, включи фокус");
        Check(focus.IsRunning, "focus");
        Hear("Аура, выключи фокус");
        Check(!focus.IsRunning, "focus stop");
        StartTimer(1);
        await Task.Delay(1150);
        Tick();
        Check(!timerSet && settings.Today.Timers == 1 && alarmRinging, "timer completion keeps ringing");
        using var sound = CreateTimerSound();
        var testSound = Path.Combine(folder, "Контрольный сигнал.wav");
        File.WriteAllBytes(testSound, sound.ToArray());
        using (var sample = new AudioFileReader(testSound))
        {
            var loop = new LoopingAudio(sample, sample);
            var twice = new float[sample.WaveFormat.SampleRate * 4];
            Check(loop.Read(twice, 0, twice.Length) == twice.Length &&
                twice.Take(twice.Length / 2).SequenceEqual(twice.Skip(twice.Length / 2)), "custom audio loops");
        }
        settings.TimerVolume = 35;
        Check(Math.Abs(AlarmVolume - .35f) < .001f, "timer volume gain");
        settings.TimerVolume = 100;
        Tick();
        Check(alarmRinging, "alarm still active on next tick");
        Hear("Аура, выключи сигнал");
        Check(!alarmRinging, "voice stops timer signal");
        Hear("Аура, запиши проверить заметку");
        Check(settings.Notes.Single().Text == "проверить заметку", "voice note");
        var screenBeforeNotes = screen;
        Navigate("Заметки");
        var notesView = (FrameworkElement)page.Content;
        At<Button>(notesView, "DeleteNote").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(settings.Notes.Count == 0, "delete selected note");
        At<Button>(notesView, "UndoNote").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(settings.Notes.Single().Text == "проверить заметку", "restore deleted note");
        Navigate(screenBeforeNotes);

        var legacy = new Preferences { Note = "Старая запись" };
        legacy.ImportLegacyNote();
        legacy.ImportLegacyNote();
        Check(legacy.Notes.Single().Text == "Старая запись", "legacy note imports once");
        Hear("Аура, добавь дело купить чай");
        Check(settings.Todos is [{ Done: false }], "voice todo");
        Hear("Аура, отметь дело купить чай");
        Check(settings.Todos is [{ Done: true }], "voice todo complete");
        Hear("Аура, сколько заметок");
        for (var attempt = 0; attempt < 25 && assistantPopup?.Message.EndsWith("Заметок: 1.") != true; attempt++)
            await Task.Delay(120);
        Check(assistantPopup?.Message.EndsWith("Заметок: 1.") == true, $"local question shown in assistant: {assistantPopup?.Message ?? "no popup"}");
        var speaking = assistantPopup!;
        var bubble = new RenderTargetBitmap((int)speaking.ActualWidth, (int)speaking.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        bubble.Render(speaking.Pane);
        var bubblePng = new PngBitmapEncoder();
        bubblePng.Frames.Add(BitmapFrame.Create(bubble));
        using (var output = File.Create(Path.Combine(folder, "Ответ ассистента.png"))) bubblePng.Save(output);
        speaking.Hide();
        journalTab = 0;
        Hear("Аура, напомни через пять минут проверить заметку");
        Check(settings.Reminders.Count == 1 && settings.Reminders[0].Text == "проверить заметку", "voice reminder");
        Hear("Аура, напомни Моисею сходить погулять через пять минут");
        var reminder = settings.Reminders.Last();
        Check(reminder.Text == "моисею сходить погулять" &&
            (reminder.Due - DateTimeOffset.Now).TotalSeconds is > 298 and <= 300, "voice reminder with time at end");
        Hear("Аура, добавь в список дел купить подарок");
        Check(settings.Todos.Any(item => item.Text == "купить подарок"), "alternate voice todo phrasing");
        settings.Todos.RemoveAll(item => item.Text == "купить подарок");
        journalTab = 0;
        settings.Reminders.Add(new Reminder("Контрольное напоминание", DateTimeOffset.Now.AddSeconds(-1)));
        Tick();
        Check(settings.Reminders.All(item => item.Text != "Контрольное напоминание"), "due reminder fired once");
        await Task.Delay(650);
        Check(banner.Contains("Контрольное напоминание"), "due reminder stays inside the island");
        Check(TryRecognizeSite("ютуб", "ютуб", out var youtube) && youtube == "https://www.youtube.com/" &&
            TryRecognizeSite("example точка com", "example точка com", out var website) && website == "https://example.com/",
            "recognized spoken sites");
        Check(TryRecognizeSite("понравившиеся на ютубе", "понравившиеся на ютубе", out var liked) &&
            liked == "https://www.youtube.com/playlist?list=LL", "YouTube liked playlist");
        Check(SimilarNameScore("яндекс музыки", "Яндекс.Музыка") >= 80 &&
            SimilarNameScore("яндекс музыку", "Яндекс Браузер") == 0, "fuzzy app identification");
        Check((await OpenSpokenTarget("приложение steam", "Коля, откроем приложение Steam.")).StartsWith("Открываю"),
            "Steam is resolved from the recognized wording");
        var installedMusic = await FindInstalledApp("Яндекс Музыка");
        Check(installedMusic.App?.AppId.Contains("music", StringComparison.OrdinalIgnoreCase) == true,
            "Yandex Music found in Windows app catalogue");
        Check((await OpenSpokenTarget("приложения яндекс музыка", "Аура, открой приложения Яндекс Музыка"))
            .StartsWith("Открываю"), "voice opens installed Yandex Music");
        Check((await OpenSpokenTarget("документы", "Аура, открой папку документы")).StartsWith("Открываю папку"),
            "recognized known folder");
        wakePending = false;
        bannerUntil = DateTimeOffset.MinValue;
        timerLength = TimeSpan.FromMinutes(5);
        Refresh();
        await Task.Delay(320);
        Render("Компактный режим");
        SetOpen(true);
        await Task.Delay(105);
        UpdateLayout();
        Check(Height > Short && Height < Tall, $"intermediate animation frame: {ActualHeight}, animated height {Height}, visible {IsVisible}");
        await Task.Delay(330);
        var bounds = IslandWorkArea();
        Check(ActualWidth == Math.Min(Wide, Math.Max(Small, bounds.Width - 24)) && ActualHeight <= Tall,
            "expanded size respects work area");
        ShowDesktopWidget();
        ShowKeysWidget();
        ShowTextTool("Перевод", "Привет! Вот пример перевода внутри островка.", "Hello! This is an example inside the island.");
        await Task.Delay(350);
        UpdateLayout();
        Check(inlineTool.Content is Border && desktopWidget?.Parent == widgetDock && keysWidget?.Parent == widgetDock,
            "translation and widgets are attached to the island");
        Check(ActualWidth < 944 || Grid.GetColumn(widgetDock) == 1, "wide layout places widgets alongside overview");
        Render("Островок — широкий");
        var wideBefore = Width;
        Width = 590;
        UpdateLayout();
        Check(Grid.GetColumn(widgetDock) == 0 && Grid.GetRow(widgetDock) == 2, "narrow layout stacks widgets under overview");
        Render("Островок — узкий");
        Width = wideBefore;
        inlineTool.Content = null;
        inlineTool.Visibility = Visibility.Collapsed;
        textToolResult = null;
        widgetDock.Children.Clear();
        desktopWidget = keysWidget = null;
        settings.PinDesktopWidget = settings.PinKeysWidget = false;
        dockClock = dockWeather = null;
        keysTimer?.Stop();
        keysTimer = null;
        PositionWidgets();
        File.WriteAllText(Path.Combine(folder, "Интерфейс 1.4.1.txt"), "Перевод и виджеты встроены. На узкой панели виджеты переходят вниз.");
        Check(ClassifySky(0, true) == Sky.Sun && ClassifySky(0, false) == Sky.Night &&
            ClassifySky(61, true) == Sky.Rain && ClassifySky(45, true) == Sky.Fog &&
            ClassifySky(3, true) == Sky.Cloud && ClassifySky(73, true) == Sky.Snow, "weather codes");
        foreach (var (sky, temp, description) in new[]
        {
            (Sky.Sun, "+18°", "ясно"), (Sky.Rain, "+7°", "дождь"),
            (Sky.Cloud, "+5°", "облачно"), (Sky.Fog, "+3°", "туман"), (Sky.Snow, "−4°", "снег")
        })
        {
            weatherSky = sky;
            weatherTemperature = temp;
            weather = "Москва · " + description;
            Refresh();
            Check(temperatureLabel?.Text == temp, "weather temperature layout");
            await Task.Delay(120);
            Render("Обзор — " + description);
        }
        weatherSky = Sky.Neutral;
        weatherTemperature = weather = "";
        playing = true;
        track = "Контроль воспроизведения";
        Refresh();
        Check(wave is { Active: true } && compactWave.Active, "music waveform enabled");
        await Task.Delay(150);
        Announce("Контрольное уведомление");
        wakePending = true;
        Refresh();
        Check(compactTitle.Text == track, "playing track has priority over banners and voice");
        Check(compactBadge.Clip is RectangleGeometry { RadiusX: > 0 }, "rounded compact cover");
        Render("Музыкальная волна");
        compactTrack = track;
        keepMusicUntil = DateTimeOffset.Now.AddSeconds(6);
        playing = false;
        track = "";
        Refresh();
        Check(compactTitle.Text == compactTrack && compactWave.Active, "transient media gap retains music");
        keepMusicUntil = DateTimeOffset.MinValue;
        wakePending = false;
        track = "";
        Refresh();
        Check(wave is { Active: false } && !compactWave.Active, "music waveform paused");
        settings.Today.Apps["explorer"] = 1830;
        settings.Today.Apps["notepad"] = 720;
        settings.Today.Apps["msedge"] = 450;
        settings.Today.Apps["calc"] = 120;
        settings.Today.Apps["mspaint"] = 60;
        track = "Проверочный трек";
        artist = "Проверочный артист";
        currentMusicKey = MusicKey(track, artist);
        RecordMusic("trackA");
        RecordMusic("trackA");
        RecordMusic("trackB");
        RecordMusic("trackA");
        Check(settings.Today.Tracks == 3, "play count ignores repeated polls");
        Check(settings.Today.TrackPlays.Values.Single() == 3, "top track count");
        ToggleFavorite();
        Check(settings.Favorites.Count == 1, "favorite added");
        ToggleFavorite();
        Check(settings.Favorites.Count == 0, "favorite removed");
        ToggleFavorite();
        Refresh();
        At<Button>((FrameworkElement)page.Content, "Favorites").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Task.Delay(160);
        Check(At<ItemsControl>((FrameworkElement)page.Content, "FavoriteRows").Items.Count == 1, "favorite list");
        Render("Понравившиеся");
        Check(NextRepeat(null) == Windows.Media.MediaPlaybackAutoRepeatMode.List &&
            NextRepeat(Windows.Media.MediaPlaybackAutoRepeatMode.List) == Windows.Media.MediaPlaybackAutoRepeatMode.Track &&
            NextRepeat(Windows.Media.MediaPlaybackAutoRepeatMode.Track) == Windows.Media.MediaPlaybackAutoRepeatMode.None,
            "repeat cycle");
        settings.AppPaths["explorer"] = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
        settings.AppPaths["notepad"] = Path.Combine(Environment.SystemDirectory, "notepad.exe");
        focusApps["notepad"] = 720;
        focusApps["explorer"] = 160;
        var moscow = await GetForecast("Москва");
        var kazan = await GetForecast("Казань");
        Check(moscow.Temperature.Length > 1 && kazan.Details.Contains("Влажность"), "real forecasts");
        settings.City = "Москва";
        RememberWeatherCity("Москва");
        RememberWeatherCity("Казань");
        RememberWeatherCity("казань");
        Check(SavedCities().Length == 2, "saved city deduplication");
        audibleBrowser = "Яндекс Браузер";
        audibleUntil = DateTimeOffset.Now.AddSeconds(5);
        Check(BrowserAudioOnly && MediaTitle.Contains("Яндекс Браузер"), "browser audio fallback reports playback");
        audibleUntil = DateTimeOffset.MinValue;
        Check(BrowserName("Chrome") == "Google Chrome" && BrowserName("browser.exe") == "Яндекс Браузер", "browser labels");
        foreach (var scene in new[] { "Обзор", "Время", "Фокус", "Итоги", "Запуск", "Заметки", "Параметры", "Снимки", "Система", "Погода" })
        {
            Navigate(scene);
            await Task.Delay(195);
            Render(scene);
            if (scene == "Погода")
            {
                var cities = (FrameworkElement)page.Content;
                Check(At<ItemsControl>(cities, "WeatherCards").Items.Count == 2,
                    "weather cards rendered for saved cities");
                foreach (var kind in new[] { Sky.Sun, Sky.Rain, Sky.Cloud })
                {
                    forecasts["Москва"] = moscow with { Sky = kind, Condition = kind switch
                    { Sky.Sun => "Ясно", Sky.Rain => "Дождь", _ => "Облачно" } };
                    DrawWeatherCards(cities);
                    await Task.Delay(150);
                    Render("Карточка — " + kind);
                }
                forecasts["Москва"] = moscow;
                DrawWeatherCards(cities);
            }
            if (scene == "Заметки")
            {
                var journal = (FrameworkElement)page.Content;
                var filter = At<TextBox>(journal, "SearchNotes");
                filter.Text = "несуществующая заметка";
                Check(At<ListBox>(journal, "NoteList").Items.Count == 0, "note search matches nothing");
                filter.Text = "проверить";
                Check(At<ListBox>(journal, "NoteList").Items.Count == 1, "note search finds body");
                At<Button>(journal, "TodosTab").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(At<TextBlock>(journal, "TodoCount").Text == "Выполнено 1 из 1", "todo count");
                var rows = At<ItemsControl>(journal, "TodoList");
                ((TodoRow)rows.Items[0]).Remove.Execute(null);
                Check(settings.Todos.Count == 0 && At<Button>(journal, "UndoTodo").IsVisible, "todo removal");
                At<Button>(journal, "UndoTodo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(settings.Todos is [{ Done: true }], "undo restores completion status");
                await Task.Delay(150);
                Render("Список дел");
            }
            if (scene is "Итоги" or "Фокус")
            {
                var report = (FrameworkElement)At<ContentControl>((FrameworkElement)page.Content, "Report").Content;
                var button = At<Button>(report, "Begin");
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Task.Delay(140);
                var rows = At<ItemsControl>(report, "Rows");
                Check(rows.Items.Count >= 2, "report row count");
                Check(rows.Items[0] is ReportEntry entry && entry.Icon is not null, "report app icon");
                var bar = FindBar(rows);
                Check(bar is not null && (double)bar.GetValue(RevealBar.ProgressProperty) > 0 &&
                    (double)bar.GetValue(RevealBar.ProgressProperty) < bar.Fraction, "report bar intermediate frame");
                Render(scene + " — анимация");
                await Task.Delay(950);
                Check(Math.Abs((double)bar!.GetValue(RevealBar.ProgressProperty) - bar.Fraction) < 0.001,
                    "report bar final fraction");
                Render(scene + " — результат");
                var reportTheme = settings.Theme;
                foreach (var palette in new[] { 3, 4, 5 })
                {
                    SetTheme(palette);
                    Check(ReferenceEquals(bar.FillBrush, Resources["ThemeMeter"]) &&
                        ReferenceEquals(bar.TrackBrush, Resources["ThemeButton"]) &&
                        ReferenceEquals(At<TextBlock>(report, "Total").Foreground, Resources["ThemeAccent"]),
                        $"{scene} follows theme {palette}");
                }
                SetTheme(reportTheme);
                File.WriteAllText(Path.Combine(folder, scene + " — цвета.txt"), "Палитры отчёта проверены.");
                if (scene == "Итоги")
                {
                    Check(rows.Items.Count == 3, "daily top three");
                    Check(At<TextBlock>(report, "TopTrack").Text.Contains("3×"), "favorite track metric");
                    var details = At<Button>(report, "Details");
                    details.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Check(rows.Items.Count >= 5, "all applications");
                    await Task.Delay(1050);
                    Render("Итоги — подробнее");
                    details.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Check(rows.Items.Count == 3, "collapse returns top three");
                }
            }
        }
        var health = WindowsMonitor.Read();
        Check(health.Rows.Length > 0 && health.RamText != "—", "system metrics");
        var ownProcess = health.Rows.Single(row => row.Pid == Environment.ProcessId);
        Check(ProcessIcon(ownProcess) is not null && processIcons[(ownProcess.Pid, ownProcess.ProcessName)] is not null,
            "extract actual executable icon");
        var unavailableProcess = new WindowsMonitor.Row(-1, "missing", "missing", "");
        Check(ReferenceEquals(ProcessIcon(unavailableProcess), Art("apps")), "fallback process icon");
        Check(TrySiteUri("https://www.youtube.com/feed/subscriptions", out var subscriptions) &&
            subscriptions.AbsolutePath == "/feed/subscriptions" && !TrySiteUri("javascript:alert(1)", out _), "site URL");
        settings.Shortcuts.Add(new Shortcut("Подписки", subscriptions.AbsoluteUri, "Сайты", BrowserChoice.Yandex));
        Check(ResolveShortcut("вкладку подписки")?.Browser == BrowserChoice.Yandex, "spoken site alias");
        var triggerId = Guid.NewGuid();
        Check(ShouldRunProcessRule(triggerId, true) && !ShouldRunProcessRule(triggerId, true) &&
            !ShouldRunProcessRule(triggerId, false) && ShouldRunProcessRule(triggerId, true),
            "process rule triggers once per run");
        bannerUntil = DateTimeOffset.MinValue;
        Refresh();
        SetOpen(false);
        await Task.Delay(300);
        Check(ActualWidth == Small && ActualHeight == Short, "collapsed size");
        var speech = await CheckSpeech();
        var microphone = await CheckSpeechDevice();
        await RefreshMedia();
        if (Environment.GetEnvironmentVariable("AURA_BROWSER_QA") == "1")
            Check(track.Contains("Aura Browser Fixture", StringComparison.Ordinal) || BrowserAudioOnly,
                "controlled browser video produced media information");
        var active = mediaSession is null ? "нет" : track.Length > 0 ? "название трека получено" : "сессия есть, название трека не передано";
        string notifications;
        try { notifications = Windows.UI.Notifications.Management.UserNotificationListener.Current.GetAccessStatus().ToString(); }
        catch (Exception error) { notifications = $"0x{error.HResult:X8}"; }
        await RefreshWeather("Казань");
        using var modelTest = new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(95));
        Check(LocalMath.TryAnswer("сколько будет два плюс два") == "Ответ: 4" &&
            LocalMath.TryAnswer("посчитай 15 процентов от 240") == "Ответ: 36" &&
            LocalMath.TryAnswer("двадцать три умножить на три") == "Ответ: 69" &&
            LocalMath.TryAnswer("какая сегодня погода") is null, "local calculator");
        var offline = await localAnswers.Ask("Назови столицу Японии по-русски одним словом.", "Аура", modelTest.Token);
        Check(offline.Contains("Токио", StringComparison.OrdinalIgnoreCase),
            "local model answers a Russian question: " + offline);
        Check(TryPlaylistCommand("откроет яндекс музыку и включи понравившиеся треки", interaction),
            "combined voice command reaches playlist routing");
        var likedMusic = BuildPlaylistAddress("понравившиеся", null);
        Check(likedMusic.AbsolutePath == "/collection" && likedMusic.Query.Contains("aura_action=liked"),
            "Yandex liked playlist action");
        var namedMusic = BuildPlaylistAddress("road trip", null);
        Check(namedMusic.AbsolutePath == "/search" && namedMusic.Query.Contains("aura_action=playlist") &&
            namedMusic.Query.Contains("aura_playlist=road%20trip"), "Yandex playlist search action");
        var aliasedMusic = BuildPlaylistAddress("игры", new Shortcut("игры", "https://music.yandex.ru/playlists/example", "Сайты"));
        Check(aliasedMusic.Query.Contains("aura_action=play") && aliasedMusic.AbsolutePath == "/playlists/example",
            "saved playlist action");
        Check(TranslateEnglishCommand("please open the calculator") == "открой калькулятор" &&
            TranslateEnglishCommand("play playlist road trip") == "включи плейлист road trip",
            "English command routing");
        var bilingual = await CheckBilingual(folder);
        var mathStory = await localAnswers.Ask("У Пети было 48 конфет. Он отдал четверть конфет. Сколько конфет осталось? Ответь числом.", "Аура", modelTest.Token);
        Check(mathStory.Contains("36", StringComparison.Ordinal), "local model solves word problem: " + mathStory);
        File.WriteAllText(Path.Combine(folder, "Проверка.txt"),
            $"Проверены маршруты к плейлистам Яндекс Музыки и команды RU/EN, Яндекс Музыка в каталоге Windows, понравившиеся YouTube, цикл собственного аудиофайла, повторяющийся сигнал и остановка голосом, обе формы напоминания, открытие папки и распознавание сайта, удаление и восстановление дела, локальный калькулятор, анимированные карточки солнца, облаков и дождя, две реальные карточки погоды, дедупликация городов, резервное обнаружение звука в браузере, мониторинг системы, голосовой ярлык сайта, срабатывание правила один раз за запуск процесса, приоритет музыки, удержание трека и закругление обложки, топ-3, полный список, избранное, подсчёт треков, цикл режимов повтора, раскрытие островка, включение музыкальной волны, промежуточное и конечное заполнение полос в обоих отчётах, таймер и голосовые команды.\n{speech}\n{bilingual}\n" +
            $"Локальная модель {localAnswers.ActiveModel}: {offline}. Задача про конфеты: {mathStory}.\nАктивный медиаплеер Windows: {active}. Уведомления: {notifications}.\n" +
            $"Тест погоды: {weather}.\n{microphone}");
    }

    private static RevealBar? FindBar(DependencyObject parent)
    {
        if (parent is RevealBar bar) return bar;
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(parent); index++)
        {
            var child = FindBar(VisualTreeHelper.GetChild(parent, index));
            if (child is not null) return child;
        }
        return null;
    }

    private static async Task<string> CheckSpeechDevice()
    {
        try
        {
            using var microphone = new WaveInEvent { WaveFormat = new WaveFormat(16000, 16, 1) };
            var packet = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            microphone.DataAvailable += (_, sample) => packet.TrySetResult(sample.BytesRecorded > 0);
            microphone.RecordingStopped += (_, _) => packet.TrySetResult(false);
            microphone.StartRecording();
            var available = await Task.WhenAny(packet.Task, Task.Delay(1800)) == packet.Task && await packet.Task;
            microphone.StopRecording();
            return available ? "Микрофон передаёт звук в приложение." : "Микрофон не передал данные в контрольном запуске.";
        }
        catch (Exception error) { return $"Микрофон недоступен: 0x{error.HResult:X8}."; }
    }

    private async Task<string> CheckBilingual(string folder)
    {
        using var synth = new SpeechSynthesizer();
        using var timeout = new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(70));
        var phrases = new[]
        {
            (Language: "en", Text: "Please open the calculator.", Expected: "calculator"),
            (Language: "ru", Text: "Пожалуйста, открой калькулятор.", Expected: "калькулятор")
        };
        var transcripts = new System.Collections.Generic.List<string>();
        foreach (var (language, phrase, expected) in phrases)
        {
            var voiceInfo = SpeechSynthesizer.AllVoices.FirstOrDefault(item => item.Language.StartsWith(language + "-"));
            byte[] wave;
            if (voiceInfo is null)
                wave = File.ReadAllBytes(Path.Combine(folder, $"Контрольная речь {language}.wav"));
            else
            {
                synth.Voice = voiceInfo;
                using var stream = await synth.SynthesizeTextToStreamAsync(phrase);
                using var reader = new DataReader(stream.GetInputStreamAt(0));
                await reader.LoadAsync((uint)stream.Size);
                wave = new byte[stream.Size];
                reader.ReadBytes(wave);
            }
            using var source = new WaveFileReader(new MemoryStream(wave));
            var samples = source.ToSampleProvider();
            if (samples.WaveFormat.Channels == 2) samples = new StereoToMonoSampleProvider(samples);
            var resampled = new SampleToWaveProvider16(new WdlResamplingSampleProvider(samples, 16000));
            using var memory = new MemoryStream();
            var buffer = new byte[4000];
            int read;
            while ((read = resampled.Read(buffer, 0, buffer.Length)) > 0) memory.Write(buffer, 0, read);
            var result = await bilingualSpeech.Recognize(memory.ToArray(), timeout.Token);
            if (result?.Language != language || !result.Text.Contains(expected, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"Whisper {language}: {result}");
            transcripts.Add($"{result.Language}: {result.Text}");
        }
        return "Автоопределение языка: " + string.Join(" / ", transcripts);
    }

    private async Task<string> CheckSpeech()
    {
        if (!Directory.Exists(ModelDirectory)) return "Модель отсутствует.";
        Vosk.Vosk.SetLogLevel(-1);
        using var model = new Model(ModelDirectory);
        using var recognition = new VoskRecognizer(model, 16000);
        using var synth = new SpeechSynthesizer();
        var russian = SpeechSynthesizer.AllVoices.FirstOrDefault(person => person.Language.StartsWith("ru-"));
        if (russian is null) return "Модель загружается. Русский голос Windows для контрольной записи не установлен.";
        synth.Voice = russian;
        ApplyName("Луна");
        Hear("Аура, сбрось таймер");
        if (wakePending) throw new InvalidOperationException("Старое имя осталось активным");
        var results = new System.Collections.Generic.List<string>();
        await Feed("Луна, поставь таймер на пять минут.");
        if (!timerSet || timerLength != TimeSpan.FromMinutes(5))
            throw new InvalidOperationException("Таймер не запущен: " + string.Join(" / ", results));
        await Feed("Луна, пауза таймера.");
        if (timer.IsRunning) throw new InvalidOperationException("Не распознана вторая фраза: " + string.Join(" / ", results));
        await Feed("Луна, продолжи таймер.");
        if (!timer.IsRunning) throw new InvalidOperationException("Не распознана третья фраза: " + string.Join(" / ", results));
        await Feed("Луна, сбрось таймер.");
        if (timerSet) throw new InvalidOperationException("Не распознана четвёртая фраза: " + string.Join(" / ", results));
        return "Четыре команды через один распознаватель с именем «Луна»: " + string.Join(" / ", results);

        async Task Feed(string phrase)
        {
        using var speech = await synth.SynthesizeTextToStreamAsync(phrase);
        using var reader = new DataReader(speech.GetInputStreamAt(0));
        await reader.LoadAsync((uint)speech.Size);
        var wave = new byte[speech.Size];
        reader.ReadBytes(wave);
        using var waveReader = new WaveFileReader(new MemoryStream(wave));
        var source = waveReader.ToSampleProvider();
        if (source.WaveFormat.Channels == 2) source = new StereoToMonoSampleProvider(source);
        var pcm = new SampleToWaveProvider16(new WdlResamplingSampleProvider(source, 16000));
        var buffer = new byte[3200];
        int read;
        while ((read = pcm.Read(buffer, 0, buffer.Length)) > 0)
            Accept(buffer, read);
        Array.Clear(buffer);
        for (var i = 0; i < 17; i++) Accept(buffer, buffer.Length);
        }

        void Accept(byte[] samples, int count)
        {
            var phrase = Voice.ReadSegment(recognition, samples, count);
            if (string.IsNullOrWhiteSpace(phrase)) return;
            results.Add(phrase);
            Hear(phrase);
        }
    }
}





























