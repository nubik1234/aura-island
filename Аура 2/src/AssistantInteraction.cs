using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;

namespace Aura;

internal sealed partial class Island
{
    private readonly LocalAnswers localAnswers = new();
    private AssistantPopover? assistantPopup;
    private DispatcherTimer? assistantDismiss;
    private CancellationTokenSource? answerRequest;
    private long interaction;
    private volatile bool voiceBusy;
    private DateTimeOffset wakeLimit;
    private string heardRequest = "";
    private bool handlingVoice, responseStarted;
    private DateTimeOffset thinkingSince;

    private void SetAssistantStage(AssistantStage stage, string message)
    {
        responseStarted = true;
        if (closing || !IsVisible || hiddenByUser) return;
        if (stage == AssistantStage.Thinking) thinkingSince = DateTimeOffset.Now;
        else if (stage is AssistantStage.Done or AssistantStage.Error)
        {
            var remaining = TimeSpan.FromMilliseconds(90) - (DateTimeOffset.Now - thinkingSince);
            if (remaining > TimeSpan.Zero)
            {
                var stamp = interaction;
                _ = FinishAfter(remaining, stamp, stage, message);
                return;
            }
        }
        DisplayAssistant(stage, message);
    }

    private void DisplayAssistant(AssistantStage stage, string message)
    {
        if (closing || !IsVisible || hiddenByUser) return;
        if (assistantPopup is null)
        {
            assistantPopup = new AssistantPopover { Owner = this };
            ApplyAssistantTheme();
            ApplyGlassOpacity();
            assistantDismiss = new DispatcherTimer();
            assistantDismiss.Tick += (_, _) =>
            {
                assistantDismiss.Stop();
                assistantPopup.Hide();
            };
        }
        assistantPopup.Avatar.Source = AssistantAvatar();
        assistantPopup.Avatar.Visibility = assistantPopup.Avatar.Source is null ? Visibility.Collapsed : Visibility.Visible;
        assistantPopup.Eyes.Visibility = assistantPopup.Avatar.Source is null ? Visibility.Visible : Visibility.Collapsed;
        message = FormatAssistantReply(message);
        assistantPopup.Display(settings.Name, stage, heardRequest.Length == 0 ? message :
            $"Услышал: «{heardRequest}»" + (message.Length == 0 ? "" : "\n\n" + message));
        PositionAssistant();
        if (!assistantPopup.IsVisible) assistantPopup.Show();
        assistantDismiss!.Stop();
        if (stage == AssistantStage.Thinking) return;
        assistantDismiss.Interval = TimeSpan.FromSeconds(stage == AssistantStage.Listening ? 12 :
            Math.Clamp(6 + message.Length / 18.0, 8, 32));
        assistantDismiss.Start();
    }

    private async Task FinishAfter(TimeSpan delay, long stamp, AssistantStage stage, string message)
    {
        await Task.Delay(delay);
        if (!closing && stamp == interaction) DisplayAssistant(stage, message);
    }

    private void ApplyAssistantTheme()
    {
        if (assistantPopup is null) return;
        System.Windows.Media.Brush Theme(string key) => (System.Windows.Media.Brush)Resources[key];
        var accent = Theme("ThemeAccent");
        var panel = Theme("ThemeButton");
        var ink = Theme("ThemeInk");
        var dark = Theme("ThemeTile");
        assistantPopup.Pane.Background = Theme("ThemeTop");
        assistantPopup.MessagePane.Background = dark;
        assistantPopup.FacePlate.Background = panel;
        assistantPopup.Dismiss.Background = panel;
        assistantPopup.Dismiss.Foreground = ink;
        assistantPopup.AssistantName.Foreground = ink;
        assistantPopup.Reply.Foreground = ink;
        assistantPopup.Phase.Foreground = accent;
        assistantPopup.Eyes.ApplyColors(accent, dark);
    }

    private void PositionAssistant()
    {
        if (assistantPopup is null) return;
        var usable = IslandWorkArea();
        assistantPopup.Left = Math.Clamp(Left + (ActualWidth - assistantPopup.Width) / 2,
            usable.Left + 4, Math.Max(usable.Left + 4, usable.Right - assistantPopup.Width - 4));
        assistantPopup.Top = Math.Max(usable.Top, Math.Min(Top + ActualHeight + 7, usable.Bottom - 240));
    }

    private void Hear(string text, string language = "ru", bool acceptedFollowup = false)
    {
        if (voiceBusy || string.IsNullOrWhiteSpace(settings.Name) || string.IsNullOrWhiteSpace(text)) return;
        var addressed = AddressedVoice(text);
        if (addressed is null && !acceptedFollowup && (!wakePending || DateTimeOffset.Now > wakeUntil)) return;
        var current = ++interaction;
        if (addressed is not null)
        {
            wakePending = true;
            wakeLimit=DateTimeOffset.Now.AddSeconds(42);
            wakeUntil = DateTimeOffset.Now.AddSeconds(12);
            if (addressed.Length == 0)
            {
                heardRequest = "";
                SetAssistantStage(AssistantStage.Listening, "Скажи команду или задай вопрос.");
                Refresh();
                return;
            }
        }
        wakePending = false;
        heardRequest = text.Trim();
        var command = addressed ?? Voice.Normalize(text);
        if (command.Length > 0 && command[0] is >= 'а' and <= 'я') language = "ru";
        command = TranslateEnglishCommand(command);
        SetAssistantStage(AssistantStage.Thinking, "");
        responseStarted = false;
        handlingVoice = true;
        try
        {
            ExecuteVoice(command, text, current, language);
            if (!responseStarted) SetAssistantStage(AssistantStage.Done, "Готово");
        }
        finally { handlingVoice = false; }
    }

    private void ShowCommandResult(Task<string> task, long current)
    {
        responseStarted = true;
        voiceBusy = true;
        _ = DisplayResult();

        async Task DisplayResult()
        {
            string reply;
            try { reply = await task; }
            catch (Exception) { reply = "Не удалось выполнить команду"; }
            voiceBusy = false;
            if (!closing && current == interaction) SetAssistantStage(AssistantStage.Done, reply);
        }
    }

    private string? QuickAnswer(string question)
    {
        if (Regex.IsMatch(question, @"^(?:купи|закажи)\s+"))
            return "Я могу записать покупку в список дел. Скажи «добавь в список дел купить …».";
        if (question is "понял" or "поняла" or "ясно" or "ок" or "окей" or "хорошо") return "Хорошо.";
        if (question is "спасибо" or "благодарю") return "Пожалуйста.";
        if (LocalMath.TryAnswer(question) is { } calculation) return calculation;
        if (question is "кто ты" or "как тебя зовут") return $"Я {settings.Name}, твой помощник в Windows.";
        if (question is "что ты умеешь" or "что умеешь") return
            "Могу открыть приложение или сайт, включить таймер, сохранить заметку, добавить дело и ответить на вопрос.";
        if (question is "какое сегодня число" or "какой сегодня день" or "какая сегодня дата" or "какая дата")
            return DateTime.Now.ToString("dddd, d MMMM yyyy", System.Globalization.CultureInfo.GetCultureInfo("ru-RU"));
        if (question is "какая погода" or "какая сейчас погода" or "что с погодой" or "скажи погоду")
            return string.IsNullOrWhiteSpace(weather) ? "Выбери город для погоды в параметрах." :
                string.Join(" · ", new[] { weather, weatherTemperature }.Where(item => item.Length > 0));
        if (question is "что в списке дел" or "какие дела" or "сколько дел" or "какие дела остались")
        {
            var remaining = settings.Todos.Where(item => !item.Done).ToArray();
            return remaining.Length == 0 ? "Активных дел сейчас нет." :
                $"Активных дел: {remaining.Length}\n" + string.Join("\n", remaining.Take(5).Select(item => "• " + item.Text));
        }
        if (question is "сколько заметок" or "сколько у меня заметок") return $"Заметок: {settings.Notes.Count}.";
        if (question is "как нагружен компьютер" or "сколько памяти занято")
        {
            var status = WindowsMonitor.Read();
            return $"Процессор: {status.CpuText}. Память: {status.RamText}.";
        }
        return null;
    }

    private async Task AnswerQuestion(string question, long current, string language)
    {
        if (!searchPrefix.IsMatch(question) && !weatherQuestion.IsMatch(question) && QuickAnswer(question) is { } quick)
        {
            SetAssistantStage(AssistantStage.Done, quick);
            return;
        }
        SetAssistantStage(AssistantStage.Thinking, "Готовлю ответ…");
        using var request = new CancellationTokenSource(TimeSpan.FromSeconds(105));
        answerRequest = request;
        voiceBusy = true;
        try
        {
            if (await Knowledge(question, request.Token) is { } info)
            {
                if (closing || current != interaction || request.IsCancellationRequested) return;
                DisplayAssistant(AssistantStage.Done, info.Text);
                if (info.Link != null && assistantPopup is not null)
                {
                    var source = new Uri(info.Link);
                    var link = new System.Windows.Documents.Hyperlink(new System.Windows.Documents.Run("Открыть · " + source.Host))
                    { Foreground = assistantPopup.Reply.Foreground, ToolTip = source.AbsoluteUri };
                    link.Click += (_, _) => {
                        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(source.AbsoluteUri) { UseShellExecute = true }); }
                        catch (System.ComponentModel.Win32Exception) { link.ToolTip = "Не удалось открыть браузер"; }
                    };
                    assistantPopup.Reply.Inlines.Add(new System.Windows.Documents.LineBreak());
                    assistantPopup.Reply.Inlines.Add(link);
                }
                return;
            }
            if (verify) return;
            var answer = await localAnswers.Ask(question, settings.Name, request.Token, language, settings.AnswerModelFolder,
                progress: partial => Dispatcher.BeginInvoke(new Action(() =>
                {
                    if(!closing && current==interaction && answerRequest==request && voiceBusy && assistantPopup?.IsVisible==true)
                        assistantPopup.Reply.Text=$"Услышал: «{heardRequest}»\n\n{FormatAssistantReply(partial)}";
                })));
            if (!closing && current == interaction) SetAssistantStage(AssistantStage.Done, answer);
        }
        catch (OperationCanceledException)
        {
            if (!closing && current == interaction)
                SetAssistantStage(AssistantStage.Error, "Локальная модель слишком долго отвечает. Попробуй ещё раз.");
        }
        catch (FileNotFoundException)
        {
            if (!closing && current == interaction)
                SetAssistantStage(AssistantStage.Error, "Для свободных вопросов установи модель ответов в разделе «Параметры». Команды для компьютера и списки дел доступны сразу.");
        }
        catch (Exception error)
        {
            if (!closing && current == interaction)
            {
                var reason = error is InvalidDataException ? error : error.GetBaseException();
                var message = reason switch
                {
                    InvalidDataException => "Файл модели неполный или повреждён. Выбери другую папку в параметрах и скачай модель заново.",
                    LLama.Exceptions.LoadWeightsFailedException =>
                        "Файл модели прошёл проверку, но Windows не смогла его загрузить. Закрой тяжёлые приложения и попробуй снова.",
                    UnauthorizedAccessException => "Нет доступа к файлу модели. Выбери другую папку в параметрах.",
                    DllNotFoundException or BadImageFormatException or EntryPointNotFoundException =>
                        "Не загрузился компонент локальной модели. Проверь установку Ауры.",
                    OutOfMemoryException => "Недостаточно свободной памяти для локальной модели.",
                    _ => $"Не удалось запустить локальную модель. Код ошибки: {reason.GetType().Name}."
                };
                SetAssistantStage(AssistantStage.Error, message);
            }
        }
        finally
        {
            voiceBusy = false;
            if (ReferenceEquals(answerRequest, request)) answerRequest = null;
        }
    }
}






