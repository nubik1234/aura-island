using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Aura;

internal sealed partial class Island
{
    private int journalTab;
    private Guid? selectedNote;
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
        var body = At<TextBox>(view, "Note");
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
            body.Text = entry?.Text ?? "";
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
            entry.Text = body.Text;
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

        At<ItemsControl>(view, "Reminders").ItemsSource = settings.Reminders.OrderBy(item => item.Due)
            .Select(item => $"{item.Due.LocalDateTime:g}   {item.Text}").ToArray();
        var reminder = At<TextBox>(view, "Reminder");
        var delay = At<TextBox>(view, "Delay");
        Bind(view, "Add", () =>
        {
            if (!int.TryParse(delay.Text, out var minutes) || minutes is < 1 or > 1440 ||
                string.IsNullOrWhiteSpace(reminder.Text))
            { Announce("Введи текст и от 1 до 1440 минут"); return; }
            AddReminder(reminder.Text.Trim(), TimeSpan.FromMinutes(minutes));
            Navigate("Заметки");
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



