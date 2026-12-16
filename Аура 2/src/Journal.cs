using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Aura;

internal sealed partial class Island
{
    private int journalTab;
    private Guid? selectedNote;
    private JournalNote? deletedNote;
    private (Todo Item, int Index)? removedTodo;

    private JournalNote AddJournalNote(string title, string text)
    {
        var entry = new JournalNote { Title = title, Text = text };
        settings.Notes.Insert(0, entry);
        selectedNote = entry.Id;
        Save();
        return entry;
    }

    private void AddTodo(string text)
    {
        settings.Todos.Insert(0, new Todo { Text = text });
        Save();
    }

    private void ConfigureNotes(FrameworkElement view)
    {
        var search = At<TextBox>(view, "SearchNotes");
        var list = At<ListBox>(view, "NoteList");
        var title = At<TextBox>(view, "NoteTitle");
        var body = At<RichTextBox>(view, "Note");
        SetupRich(body,At<WrapPanel>(view,"EditTools"));
        var editor = At<StackPanel>(view, "NoteEditor");
        var todo = At<TextBox>(view, "TodoText");
        var tasks = At<ItemsControl>(view, "TodoList");
        var count = At<TextBlock>(view, "TodoCount");
        var panes = new[] { "NotesPane", "TodosPane", "RemindersPane" }.Select(key => At<Border>(view, key)).ToArray();
        var tabs = new[] { "NotesTab", "TodosTab", "RemindersTab" }.Select(key => At<Button>(view, key)).ToArray();

        void SelectTab(int index)
        {
            journalTab = index;
            for (var i = 0; i < panes.Length; i++)
            {
                panes[i].Visibility = i == index ? Visibility.Visible : Visibility.Collapsed;
                tabs[i].SetResourceReference(Control.BackgroundProperty, i == index ? "ThemeGlow" : "ThemeButton");
            }
        }
        for (var i = 0; i < tabs.Length; i++)
        {
            var index = i;
            tabs[i].Click += (_, _) => SelectTab(index);
        }
        SelectTab(journalTab);

        bool updating = false;
        JournalNote? entry = null;
        void DisplayNote()
        {
            updating = true;
            entry = list.SelectedItem as JournalNote;
            if (entry is not null) selectedNote = entry.Id;
            editor.Visibility = entry is null ? Visibility.Hidden : Visibility.Visible;
            title.Text = entry?.Title ?? "";
            LoadRich(body,entry);
            updating = false;
        }
        void FilterNotes()
        {
            var filter = search.Text.Trim();
            var matches = settings.Notes.OrderByDescending(note => note.Updated)
                .Where(note => filter.Length == 0 || note.Title.Contains(filter, StringComparison.CurrentCultureIgnoreCase)
                    || note.Text.Contains(filter, StringComparison.CurrentCultureIgnoreCase)).ToArray();
            list.ItemsSource = matches;
            list.SelectedItem = matches.FirstOrDefault(note => note.Id == selectedNote) ?? matches.FirstOrDefault();
            DisplayNote();
        }
        list.SelectionChanged += (_, _) => DisplayNote();
        search.TextChanged += (_, _) => FilterNotes();
        title.TextChanged += (_, _) => Edit();
        body.TextChanged += (_, _) => Edit();
        void Edit()
        {
            if (updating || entry is null) return;
            entry.Title = title.Text;
            var range=new System.Windows.Documents.TextRange(body.Document.ContentStart,body.Document.ContentEnd);
            entry.Text=range.Text.TrimEnd('\r','\n');
            using var stream=new System.IO.MemoryStream();
            range.Save(stream,DataFormats.Rtf);entry.Rich=Convert.ToBase64String(stream.ToArray());
            entry.Updated = DateTimeOffset.Now;
        }
        title.LostKeyboardFocus += (_, _) => { Save(); list.Items.Refresh(); };
        body.LostKeyboardFocus += (_, _) => Save();
        Bind(view, "NewNote", () =>
        {
            AddJournalNote("Новая заметка", "");
            search.Text = "";
            FilterNotes();
            title.Focus();
            title.SelectAll();
        });
        Bind(view, "SaveNote", () => { Save(); FilterNotes(); Announce("Заметка сохранена"); });
        var undoNote = At<Button>(view, "UndoNote");
        undoNote.Visibility = deletedNote is null ? Visibility.Collapsed : Visibility.Visible;
        Bind(view, "DeleteNote", () =>
        {
            if (entry is null) return;
            deletedNote = entry;
            settings.Notes.Remove(entry);
            selectedNote = null;
            Save();
            FilterNotes();
            undoNote.Visibility = Visibility.Visible;
            Announce("Заметка удалена");
        });
        Bind(view, "UndoNote", () =>
        {
            if (deletedNote is null) return;
            settings.Notes.Add(deletedNote);
            selectedNote = deletedNote.Id;
            deletedNote = null;
            Save();
            search.Text = "";
            FilterNotes();
            undoNote.Visibility = Visibility.Collapsed;
        });
        FilterNotes();

        void CountTodos() => count.Text = $"Выполнено {settings.Todos.Count(item => item.Done)} из {settings.Todos.Count}";
        var undoTodo = At<Button>(view, "UndoTodo");
        undoTodo.Click += (_, _) =>
        {
            if (removedTodo is not { } removed) return;
            settings.Todos.Insert(Math.Min(removed.Index, settings.Todos.Count), removed.Item);
            removedTodo = null;
            Save();
            DisplayTodos();
            Announce("Дело восстановлено");
        };
        void DeleteTodo(Todo item)
        {
            var index = settings.Todos.IndexOf(item);
            if (index < 0) return;
            removedTodo = (item, index);
            settings.Todos.RemoveAt(index);
            Save();
            DisplayTodos();
            Announce("Дело удалено");
        }
        void DisplayTodos()
        {
            tasks.ItemsSource = settings.Todos.Select(item => new TodoRow(item, () => { Save(); CountTodos(); },
                new ClickCommand(() => DeleteTodo(item)))).ToArray();
            undoTodo.Visibility = removedTodo is null ? Visibility.Collapsed : Visibility.Visible;
            CountTodos();
        }
        void CreateTodo()
        {
            var text = todo.Text.Trim();
            if (text.Length == 0) return;
            AddTodo(text);
            todo.Clear();
            DisplayTodos();
            todo.Focus();
        }
        DisplayTodos();
        Bind(view, "AddTodo", CreateTodo);
        todo.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            CreateTodo();
            e.Handled = true;
        };

        ConfigureReminderList(view);
        ConfigureReminderSounds(view);
        var reminder = At<TextBox>(view, "Reminder");
        var delay = At<TextBox>(view, "Delay");
        var mode = At<ComboBox>(view, "ReminderMode");
        mode.ItemsSource = new[] { "Через несколько минут", "Один раз по дате", "Каждый день", "При запуске программы" };
        var time = At<TextBox>(view, "ReminderTime");
        var date = At<TextBox>(view, "ReminderDate");
        var process = At<TextBox>(view, "ReminderProcess");
        void UpdateFields()
        {
            delay.Visibility = mode.SelectedIndex == 0 ? Visibility.Visible : Visibility.Collapsed;
            time.Visibility = mode.SelectedIndex is 1 or 2 ? Visibility.Visible : Visibility.Collapsed;
            date.Visibility = mode.SelectedIndex == 1 ? Visibility.Visible : Visibility.Collapsed;
            process.Visibility = mode.SelectedIndex == 3 ? Visibility.Visible : Visibility.Collapsed;
        }
        mode.SelectionChanged += (_, _) => UpdateFields();
        mode.SelectedIndex = 0;
        date.Text = DateTime.Today.ToString("dd.MM.yyyy");
        Bind(view, "Add", () =>
        {
            var title = reminder.Text.Trim();
            if (title.Length == 0) { Announce("Введи текст напоминания"); return; }
            var now = DateTimeOffset.Now;
            Reminder entry;
            if (mode.SelectedIndex == 3)
            {
                var typed = process.Text.Trim();
                var stem = Path.GetFileNameWithoutExtension(typed);
                var normalized = Voice.Normalize(stem);
                var canonical = DesktopAppAlias(normalized);
                var name = canonical == normalized ? stem : canonical;
                if (name.Length == 0) { Announce("Укажи имя процесса, например steam"); return; }
                entry = new Reminder(title, now, ReminderMode.Application, name);
            }
            else if (mode.SelectedIndex is 1 or 2)
            {
                var culture = System.Globalization.CultureInfo.InvariantCulture;
                var day = DateTime.Today;
                if (!TimeSpan.TryParseExact(time.Text.Trim(), new[] { @"h\:mm", @"hh\:mm" }, culture, out var hour))
                { Announce("Укажи время в формате 10:00"); return; }
                if (mode.SelectedIndex == 1 && !DateTime.TryParseExact(date.Text.Trim(), "d.M.yyyy", culture,
                    System.Globalization.DateTimeStyles.None, out day))
                { Announce("Укажи дату в формате ДД.ММ.ГГГГ"); return; }
                var due = ReminderTime(day, hour);
                if (mode.SelectedIndex == 2 && due <= now) due = ReminderTime(day.AddDays(1), hour);
                if (due <= now) { Announce("Выбери дату и время в будущем"); return; }
                entry = new Reminder(title, due, mode.SelectedIndex == 2 ? ReminderMode.Daily : ReminderMode.Once,
                    DailyMinute: mode.SelectedIndex == 2 ? (int)hour.TotalMinutes : null);
            }
            else
            {
                if (!int.TryParse(delay.Text, out var minutes) || minutes is < 1 or > 1440)
                { Announce("Введи от 1 до 1440 минут"); return; }
                entry = new Reminder(title, now.AddMinutes(minutes));
            }
            settings.Reminders.Add(entry);
            Save();
            reminder.Clear();
            ConfigureReminderList(view);
            Announce("Напоминание добавлено");
        });
    }

    private sealed class TodoRow(Todo item, Action update, ICommand remove)
    {
        public string Text => item.Text;
        public ICommand Remove => remove;
        public bool Done
        {
            get => item.Done;
            set { if (item.Done != value) { item.Done = value; update(); } }
        }
    }
}



