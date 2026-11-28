using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;

namespace Aura;

internal sealed partial class Island
{
    private readonly HashSet<string> observedReminderApps = new(StringComparer.OrdinalIgnoreCase);
    private DateTimeOffset nextReminderProcessCheck;

    private static DateTimeOffset ReminderTime(DateTime localDay, TimeSpan time)
    {
        var local = DateTime.SpecifyKind(localDay.Date + time, DateTimeKind.Unspecified);
        while (TimeZoneInfo.Local.IsInvalidTime(local)) local = local.AddMinutes(1);
        return new DateTimeOffset(local, TimeZoneInfo.Local.GetUtcOffset(local));
    }

    private void CheckReminders(DateTimeOffset now)
    {
        if (settings.Reminders.Count == 0) { observedReminderApps.Clear(); return; }
        var today = DateOnly.FromDateTime(now.LocalDateTime);
        var opened = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (now >= nextReminderProcessCheck)
        {
            nextReminderProcessCheck = now.AddSeconds(2);
            var active = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var name in settings.Reminders.Where(reminder => reminder.Mode == ReminderMode.Application)
                .Select(reminder => reminder.Process).Where(name => name.Length != 0).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var processes = Process.GetProcessesByName(name);
                if (processes.Length > 0) active.Add(name);
                foreach (var process in processes) process.Dispose();
            }
            opened.UnionWith(active.Except(observedReminderApps, StringComparer.OrdinalIgnoreCase));
            observedReminderApps.Clear();
            observedReminderApps.UnionWith(active);
        }
        var messages = new List<string>();
        for (var index = settings.Reminders.Count - 1; index >= 0; index--)
        {
            var item = settings.Reminders[index];
            if (item.Mode == ReminderMode.Application)
            {
                if (item.LastDay == today || !opened.Contains(item.Process)) continue;
                settings.Reminders[index] = item with { LastDay = today };
            }
            else
            {
                if (item.Due > now) continue;
                if (item.Mode == ReminderMode.Daily)
                    settings.Reminders[index] = item with { Due = ReminderTime(now.LocalDateTime.Date.AddDays(1), DailyReminderClock(item)) };
                else settings.Reminders.RemoveAt(index);
            }
            messages.Add(item.Text);
        }
        if (messages.Count == 0) return;
        Save();
        messages.Reverse();
        var message = string.Join(Environment.NewLine, messages);
        Notify(message);
        SetAssistantStage(AssistantStage.Done, "Напоминание: " + message);
        if (screen == "Заметки" && journalTab == 2) Navigate("Заметки");
    }

    private static bool TryScheduledVoiceReminder(string raw, out Reminder? reminder)
    {
        reminder = null;
        var match = Regex.Match(raw, @"\bнапомни(?:\s+мне)?\s+(?<text>.+?)\s+(?:(?<daily>каждый день|ежедневно)|(?<date>\d{1,2}\.\d{1,2}\.\d{4}))\s+в\s+(?<time>\d{1,2}:\d{2})",
            RegexOptions.IgnoreCase);
        if (!match.Success)
        {
            var application = Regex.Match(raw, @"\bнапомни(?:\s+мне)?\s+(?<text>.+?)\s+(?:когда открою|при запуске)\s+(?<app>.+)$",
                RegexOptions.IgnoreCase);
            if (!application.Success) return false;
            var app = DesktopAppAlias(Regex.Replace(Voice.Normalize(application.Groups["app"].Value), @"^(?:приложение|игру)\s+", ""));
            if (app.Length == 0) return false;
            reminder = new Reminder(application.Groups["text"].Value.Trim(), DateTimeOffset.Now, ReminderMode.Application, app);
            return true;
        }
        if (!TimeSpan.TryParseExact(match.Groups["time"].Value, new[] { @"h\:mm", @"hh\:mm" },
            CultureInfo.InvariantCulture, out var time)) return false;
        var today = DateTime.Today;
        var daily = match.Groups["daily"].Success;
        if (!daily && !DateTime.TryParseExact(match.Groups["date"].Value, "d.M.yyyy", CultureInfo.InvariantCulture,
            DateTimeStyles.None, out today)) return false;
        var due = ReminderTime(today, time);
        if (daily && due <= DateTimeOffset.Now) due = ReminderTime(today.AddDays(1), time);
        if (due <= DateTimeOffset.Now) return false;
        reminder = new Reminder(match.Groups["text"].Value.Trim(), due, daily ? ReminderMode.Daily : ReminderMode.Once,
            DailyMinute: daily ? (int)time.TotalMinutes : null);
        return true;
    }

    private static TimeSpan DailyReminderClock(Reminder item) => item.DailyMinute is int minute
        ? TimeSpan.FromMinutes(minute) : item.Due.LocalDateTime.TimeOfDay;

    private void ConfigureReminderList(FrameworkElement view)
    {
        At<ItemsControl>(view, "Reminders").ItemsSource = settings.Reminders
            .OrderBy(item => item.Mode == ReminderMode.Application ? DateTimeOffset.MaxValue : item.Due)
            .Select(item => new ReminderRow(item.Text, item.Mode switch
            {
                ReminderMode.Application => $"При запуске {item.Process} · один раз в день",
                ReminderMode.Daily => "Каждый день в " + DailyReminderClock(item).ToString(@"hh\:mm"),
                _ => $"{item.Due.LocalDateTime:dd.MM.yyyy HH:mm}"
            }, new ClickCommand(() =>
            {
                settings.Reminders.Remove(item);
                Save();
                ConfigureReminderList(view);
            }))).ToArray();
    }

    private sealed record ReminderRow(string Text, string Schedule, System.Windows.Input.ICommand Remove);
}
