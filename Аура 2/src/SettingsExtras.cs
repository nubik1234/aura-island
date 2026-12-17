using System;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;

namespace Aura;

internal sealed partial class Island
{
    private bool downloadingAnswerModel;

    private void ConfigureSettingsExtras(FrameworkElement view)
    {
        var tools=At<StackPanel>(view,"AssistantCustomization");
        void KeyRow(string title,params string[] keys){
            var row=new WrapPanel{Margin=new Thickness(0,3,0,4)};
            var label=Txt23(title,14,"ink",true);label.Width=190;
            row.Children.Add(label);
            foreach(var keyName in keys){
                if(row.Children.Count>1)row.Children.Add(Txt23(" + ",13,"soft"));
                var cap=Glass23(Txt23(keyName,13,"ink",true),1,7);
                cap.CornerRadius=new CornerRadius(8);
                cap.BorderThickness=new Thickness(1,1,1,3);
                cap.SetResourceReference(Border.BorderBrushProperty,"ThemeOutline");
                row.Children.Add(cap);
            }
            tools.Children.Add(row);
        }
        KeyRow("Быстрый поиск","Ctrl","Alt","Пробел");
        KeyRow("Диктовка · удерживать","Ctrl","Alt","F8");
        KeyRow("Перевод выделения","Ctrl","Alt","F9");
        KeyRow("Исправить раскладку","Ctrl","Alt","F10");
        KeyRow("Отменить ввод","Ctrl","Z");
        ConfigureAssistantCustomization(At<StackPanel>(view, "AssistantCustomization"), At<StackPanel>(view, "SearchOptions"));
        ConfigureDesktopTools(At<StackPanel>(view, "AssistantCustomization"));
        foreach(UIElement child in At<StackPanel>(view,"AssistantCustomization").Children)
        {
            if(child is TextBlock label)
            {
                label.SetResourceReference(TextBlock.ForegroundProperty,"ThemeInk");
                if(label.FontSize<16){label.FontSize=14;label.Margin=new Thickness(0,8,0,6);}
            }
        }
        var hotkey = At<TextBox>(view, "HotkeyCapture");
        var status = At<TextBlock>(view, "Hotkey");
        string Describe(uint modifiers, uint key) => string.Concat(
            (modifiers & 2) != 0 ? "Ctrl + " : "",
            (modifiers & 1) != 0 ? "Alt + " : "",
            (modifiers & 4) != 0 ? "Shift + " : "",
            KeyInterop.KeyFromVirtualKey((int)key).ToString());
        hotkey.Text = Describe(settings.HotkeyModifiers, settings.HotkeyKey);
        status.Text = HotkeyRegistered || verify ? "Показать или скрыть островок" : "Текущее сочетание занято.";
        hotkey.PreviewKeyDown += (_, args) =>
        {
            args.Handled = true;
            var key = args.Key == Key.System ? args.SystemKey : args.Key;
            var modifiers = Keyboard.Modifiers;
            if ((modifiers & (ModifierKeys.Control | ModifierKeys.Alt)) == 0 ||
                (modifiers & ModifierKeys.Windows) != 0 ||
                !(key is >= Key.A and <= Key.Z or >= Key.D0 and <= Key.D9 or >= Key.F1 and <= Key.F12))
            {
                status.Text = "Нажми Ctrl или Alt и букву, цифру или клавишу F1–F12.";
                return;
            }
            var flags = (uint)modifiers;
            var code = (uint)KeyInterop.VirtualKeyFromKey(key);
            if (!verify)
            {
                var handle = new WindowInteropHelper(this).Handle;
                var wasRegistered = HotkeyRegistered;
                if (wasRegistered) Desktop.UnregisterHotKey(handle, 1);
                HotkeyRegistered = Desktop.RegisterHotKey(handle, 1, 0x4000 | flags, code);
                if (!HotkeyRegistered)
                {
                    if (wasRegistered) HotkeyRegistered = Desktop.RegisterHotKey(handle, 1,
                        0x4000 | settings.HotkeyModifiers, settings.HotkeyKey);
                    status.Text = "Это сочетание занято. Попробуй другое.";
                    return;
                }
            }
            settings.HotkeyModifiers = flags;
            settings.HotkeyKey = code;
            hotkey.Text = Describe(flags, code);
            status.Text = "Сочетание сохранено";
            Save();
        };

        var reminders = At<CheckBox>(view, "ReminderNotifications");
        reminders.IsChecked = settings.ReminderNotifications;
        reminders.Click += (_, _) => { settings.ReminderNotifications = reminders.IsChecked == true; Save(); };
        Bind(view, "TestNotification", () =>
        {
            if (!settings.ReminderNotifications) { Announce("Включи звук напоминаний, чтобы проверить его"); return; }
            if (focus.IsRunning) { Announce("В сеансе фокуса звук напоминаний выключен"); return; }
            Notify("Проверка звука напоминаний");
        });
        var modelButton = At<Button>(view, "DownloadAnswerModel");
        var folderLabel = At<TextBlock>(view, "AnswerModelFolder");
        var chooseFolder = At<Button>(view, "ChooseAnswerFolder");
        var resetFolder = At<Button>(view, "ResetAnswerFolder");
        string CurrentFolder() => string.IsNullOrWhiteSpace(settings.AnswerModelFolder)
            ? LocalAnswers.DefaultAnswerModelFolder : settings.AnswerModelFolder;
        void RefreshModelButton()
        {
            folderLabel.Text = CurrentFolder();
            chooseFolder.IsEnabled = !downloadingAnswerModel;
            resetFolder.IsEnabled = !downloadingAnswerModel && !string.IsNullOrWhiteSpace(settings.AnswerModelFolder);
            var installed = LocalAnswers.HasTextModel(settings.AnswerModelFolder);
            modelButton.IsEnabled = !downloadingAnswerModel && !installed;
            modelButton.Content = installed ? "Модель ответов установлена" :
                downloadingAnswerModel ? "Модель скачивается…" : "Скачать модель ответов · 1,12 ГБ";
        }
        RefreshModelButton();
        chooseFolder.Click += (_, _) =>
        {
            var dialog = new Microsoft.Win32.OpenFolderDialog { Title = "Папка для модели ответов" };
            if (Directory.Exists(CurrentFolder())) dialog.InitialDirectory = CurrentFolder();
            if (dialog.ShowDialog(this) != true) return;
            settings.AnswerModelFolder = dialog.FolderName;
            Save();
            RefreshModelButton();
        };
        resetFolder.Click += (_, _) =>
        {
            settings.AnswerModelFolder = "";
            Save();
            RefreshModelButton();
        };
        modelButton.Click += async (_, _) =>
        {
            if (downloadingAnswerModel) return;
            downloadingAnswerModel = true;
            RefreshModelButton();
            try
            {
                await LocalAnswers.DownloadTextModel(settings.AnswerModelFolder, speechLifetime.Token);
                if (!closing) Announce("Модель ответов установлена");
            }
            catch (Exception error) when (error is IOException or System.Net.Http.HttpRequestException or
                UnauthorizedAccessException or OperationCanceledException)
            {
                if (!closing) Announce(error switch
                {
                    UnauthorizedAccessException => "Нет доступа к папке. Выбери другую папку для модели.",
                    System.Net.Http.HttpRequestException http when http.StatusCode is { } code =>
                        $"Сервер модели вернул ошибку {(int)code}.",
                    System.Net.Http.HttpRequestException => "Нет связи с сервером модели Hugging Face.",
                    OperationCanceledException => "Истекло время загрузки модели.",
                    _ => $"Не удалось сохранить модель. {error.Message}"
                });
            }
            finally
            {
                downloadingAnswerModel = false;
                if (!closing) RefreshModelButton();
            }
        };
        Bind(view, "InstallBrowserExtension", OpenBrowserExtensionInstall);
        var guide = At<Border>(view, "BrowserExtensionGuide");
        var guideToggle = At<Button>(view, "ShowBrowserExtensionGuide");
        guideToggle.Click += (_, _) =>
        {
            var show = guide.Visibility != Visibility.Visible;
            guide.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            guideToggle.Content = show ? "Скрыть инструкцию" : "Как установить расширение";
            if (show) guide.BringIntoView();
        };
    }

    private void OpenBrowserExtensionInstall() => RevealExtension(true);

    private void RevealExtension(bool openBrowser)
    {
        try
        {
            var package = Path.Combine(AppContext.BaseDirectory, "Browser", "Aura-Browser.crx");
            if (!File.Exists(package))
                package = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "Расширение для браузера", "Аура 1.4.crx"));
            if (!File.Exists(package)) { Announce("Файл расширения не найден"); return; }

            if (openBrowser)
            {
                try
                {
                    if (BrowserPath(BrowserChoice.Yandex) is { } browser)
                    {
                        var launch = new ProcessStartInfo(browser) { UseShellExecute = false };
                        launch.ArgumentList.Add("browser://tune");
                        Process.Start(launch)?.Dispose();
                    }
                }
                catch (Exception e) when (e is IOException or InvalidOperationException or System.ComponentModel.Win32Exception or UnauthorizedAccessException)
                { /* The extension folder is available even if the browser cannot start. */ }
            }
            if (!ExtensionLocation.Select(package))
            {
                var folder = Path.GetDirectoryName(package)!;
                Desktop.Open(folder);
                Announce($"Файл расширения — {Path.GetFileName(package)}");
                return;
            }
            if (!openBrowser) return;
            Announce("Перетащи выделенный CRX на страницу расширений и подтверди установку");
        }
        catch (Exception error) when (error is IOException or InvalidOperationException or System.ComponentModel.Win32Exception)
        { Announce("Не удалось открыть файл расширения"); }
    }
}
