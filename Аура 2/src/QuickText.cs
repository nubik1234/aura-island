using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;
using NAudio.Wave;

namespace Aura;

internal sealed partial class Island
{
    private WaveInEvent? dictation;
    private readonly DispatcherTimer dictationKeyTimer = new() { Interval = TimeSpan.FromMilliseconds(40) };
    private IntPtr dictationWindow;
    private volatile bool dictating;
    private bool textToolBusy;
    private TextBox? textToolResult;

    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);

    private void StartDictation()
    {
        if (dictating || textToolBusy || voiceBusy) return;
        dictationWindow = GetForegroundWindow();
        if (dictationWindow == IntPtr.Zero || IsFocusedPassword()) return;
        var samples = new MemoryStream();
        var input = new WaveInEvent { WaveFormat = new WaveFormat(16000, 16, 1), BufferMilliseconds = 40 };
        dictation = input;
        dictating = true;
        input.DataAvailable += (_, data) =>
        {
            if (samples.Length < 960000) samples.Write(data.Buffer, 0, data.BytesRecorded);
        };
        input.RecordingStopped += (_, result) => Dispatcher.BeginInvoke(new Action(async () =>
        {
            dictationKeyTimer.Stop();
            dictation = null;
            input.Dispose();
            using (samples)
            {
                try
                {
                    if (closing) return;
                    if (result.Exception is not null) { ShowTextTool("Диктовка", "Микрофон недоступен."); return; }
                    var text = await bilingualSpeech.Recognize(samples.ToArray(), speechLifetime.Token);
                    if (closing) return;
                    if (text is null) { ShowTextTool("Диктовка", "Речь не удалось распознать."); return; }
                    if (GetForegroundWindow() != dictationWindow || IsFocusedPassword() || !TryPasteText(text.Text))
                        ShowTextTool("Диктовка", text.Text);
                }
                catch (OperationCanceledException) { }
                catch (Exception) { if (!closing) ShowTextTool("Диктовка", "Проверь установку модели распознавания речи."); }
                finally { dictating = false; }
            }
        }));
        try
        {
            input.StartRecording();
            dictationKeyTimer.Start();
        }
        catch (Exception)
        {
            dictation = null;
            dictating = false;
            input.Dispose();
            samples.Dispose();
            ShowTextTool("Диктовка", "Не удалось открыть микрофон.");
        }
    }

    private static bool IsFocusedPassword()
    {
        try { return AutomationElement.FocusedElement?.Current.IsPassword == true; }
        catch (Exception error) when (error is COMException or InvalidOperationException) { return true; }
    }

    private static string? ReadSelection()
    {
        try
        {
            var focused = AutomationElement.FocusedElement;
            if (focused is null || focused.Current.IsPassword ||
                !focused.TryGetCurrentPattern(TextPattern.Pattern, out var pattern)) return null;
            var ranges = ((TextPattern)pattern).GetSelection();
            return ranges.Length == 1 ? ranges[0].GetText(1201) : null;
        }
        catch (Exception error) when (error is COMException or InvalidOperationException) { return null; }
    }

    [DllImport("user32.dll")] private static extern uint GetClipboardSequenceNumber();

    [DllImport("user32.dll")] private static extern IntPtr GetClipboardOwner();

    private async Task<string?> CopyForTranslation()
    {
        var window=GetForegroundWindow();
        bool Held()=>GetAsyncKeyState(0x11)<0 || GetAsyncKeyState(0x12)<0 || GetAsyncKeyState(0x78)<0;
        for(int i=0;i<50 && Held();i++)await Task.Delay(20);
        if(Held() || closing || window==IntPtr.Zero || window!=GetForegroundWindow() || IsFocusedPassword())return null;
        try{
            GetWindowThreadProcessId(window,out var pid);
            using var owner=System.Diagnostics.Process.GetProcessById((int)pid);
            if(owner.ProcessName.ToLowerInvariant() is "windowsterminal" or "cmd" or "conhost" or "powershell" or "pwsh" or "mintty")return null;
            var seq=GetClipboardSequenceNumber();
            var old=Clipboard.GetDataObject();
            var backup=new DataObject();
            if(old!=null)foreach(var format in old.GetFormats(false)){
                if(format is not ("Text" or "UnicodeText" or "System.String" or "OEMText" or "Locale" or "HTML Format" or "Rich Text Format"))return null;
                if(old.GetData(format,false) is {} value)backup.SetData(format,value);
            }
            if(seq!=GetClipboardSequenceNumber() || window!=GetForegroundWindow() || IsFocusedPassword())return null;
            System.Windows.Forms.SendKeys.SendWait("^c");
            for(int i=0;i<20 && seq==GetClipboardSequenceNumber();i++)await Task.Delay(25);
            var copied=GetClipboardSequenceNumber();
            if(seq==copied || window!=GetForegroundWindow() || !Clipboard.ContainsText())return null;
            GetWindowThreadProcessId(GetClipboardOwner(),out var writer);
            if(writer!=pid)return null;
            var text=Clipboard.GetText();
            if(GetClipboardSequenceNumber()==copied){
                if(old==null)Clipboard.Clear();else Clipboard.SetDataObject(backup,true);
            }
            return text;
        }catch(Exception e) when(e is ExternalException or InvalidOperationException or ArgumentException or System.Threading.ThreadStateException or System.ComponentModel.Win32Exception){return null;}
    }

    private async Task TranslateSelection()
    {
        if (textToolBusy || dictating || voiceBusy) return;
        if(IsFocusedPassword())return;
        textToolBusy=true;
        string? selection;
        try{
            selection=ReadSelection();
            if(string.IsNullOrWhiteSpace(selection))selection=await CopyForTranslation();
        }finally{textToolBusy=false;}
        if(closing)return;
        if (string.IsNullOrWhiteSpace(selection) || selection.Length>1200)
        {
            ShowTextTool("Перевод",selection?.Length>1200?"Сократи текст до 1200 символов.":"Вставь текст в поле выше и нажми «Перевести».");
            return;
        }
        await TranslateText(selection);
    }

    private async Task TranslateText(string selection)
    {
        if(textToolBusy || closing || string.IsNullOrWhiteSpace(selection) || selection.Length>1200)return;
        textToolBusy = true;
        ShowTextTool("Перевод", "Перевожу выделенный текст…", selection);
        var target = textToolResult;
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(speechLifetime.Token);
            timeout.CancelAfter(TimeSpan.FromSeconds(150));
            var answer = await localAnswers.Ask(selection, settings.Name, timeout.Token,
                modelFolder: settings.AnswerModelFolder, translate: true);
            Complete(answer==selection && System.Text.RegularExpressions.Regex.IsMatch(selection,"[A-Za-z]{4}") ?
                "Модель повторила исходный текст. Попробуй выделить одно предложение." : answer);
        }
        catch (FileNotFoundException) { Complete("Установи модель ответов в параметрах Ауры."); }
        catch (OperationCanceledException) { Complete("Перевод не успел завершиться."); }
        catch (Exception) { Complete("Локальная модель не смогла выполнить перевод."); }
        finally { textToolBusy = false; }

        void Complete(string answer)
        {
            if (!closing && target is not null && ReferenceEquals(target, textToolResult)) target.Text = answer;
        }
    }

    internal static string ChangeKeyboardLayout(string text)
    {
        const string english = "qwertyuiop[]asdfghjkl;'zxcvbnm,.\u0060";
        const string russian = "йцукенгшщзхъфывапролджэячсмитьбюё";
        var toRussian = System.Text.RegularExpressions.Regex.IsMatch(text, "[A-Za-z]") &&
            !System.Text.RegularExpressions.Regex.IsMatch(text, "[А-Яа-яЁё]");
        var from = toRussian ? english : russian;
        var to = toRussian ? russian : english;
        return string.Concat(System.Linq.Enumerable.Select(text, character =>
        {
            var index = from.IndexOf(char.ToLowerInvariant(character));
            return index < 0 ? character : char.IsUpper(character) ? char.ToUpperInvariant(to[index]) : to[index];
        }));
    }

    private void CorrectSelection()
    {
        var selection = ReadSelection();
        if (string.IsNullOrWhiteSpace(selection) || selection.Length > 1200)
        { ShowTextTool("Раскладка", "Выдели короткий текст в редактируемом поле."); return; }
        var corrected = ChangeKeyboardLayout(selection);
        if (!TryPasteText(corrected)) ShowTextTool("Раскладка", corrected);
    }

    private bool TryPasteText(string text)
    {
        if (closing || IsFocusedPassword()) return false;
        try
        {
            var previous = Clipboard.GetDataObject();
            Clipboard.SetText(text);
            try { System.Windows.Forms.SendKeys.SendWait("^v"); }
            finally
            {
                _ = RestoreClipboard();
                async Task RestoreClipboard()
                {
                    await Task.Delay(350);
                    try
                    {
                        if (!Clipboard.ContainsText() || Clipboard.GetText() != text) return;
                        if (previous is null) Clipboard.Clear();
                        else Clipboard.SetDataObject(previous, true);
                    }
                    catch (ExternalException) { }
                }
            }
            return true;
        }
        catch (Exception error) when (error is ExternalException or InvalidOperationException) { return false; }
    }

    private void ShowTextTool(string title, string text, string? original = null)
    {
        if (closing) return;
        var card = new Border { Style = (Style)Resources["StudioCard"] };
        var body = new StackPanel();
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        var dismiss = new Button { Content = "Закрыть" };
        var copy = new Button { Content = "Копировать" };
        DockPanel.SetDock(dismiss, Dock.Right);
        DockPanel.SetDock(copy, Dock.Right);
        header.Children.Add(dismiss);
        header.Children.Add(copy);
        var heading = new TextBlock { Text = title, FontSize = 21, FontWeight = FontWeights.SemiBold };
        heading.SetResourceReference(TextBlock.ForegroundProperty, "ThemeAccent");
        header.Children.Add(heading);
        body.Children.Add(header);
        if(title=="Перевод" && original==null){
            var input=new TextBox{MaxLength=1200,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,MinHeight=68,MaxHeight=130,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Margin=new Thickness(0,5,0,9)};
            body.Children.Add(input);
            var translate=Chip("Перевести",()=>_ = TranslateText(input.Text));
            translate.HorizontalAlignment=HorizontalAlignment.Left;
            translate.Margin=new Thickness(0,0,0,10);
            translate.SetResourceReference(StyleProperty,"Accent");
            body.Children.Add(translate);
            input.Loaded+=(_,_)=>input.Focus();
        }
        if (!string.IsNullOrWhiteSpace(original))
        {
            var source = new TextBlock { Text = original, TextTrimming = TextTrimming.CharacterEllipsis,
                TextWrapping = TextWrapping.NoWrap, Margin = new Thickness(0, 0, 0, 8), ToolTip = original };
            source.SetResourceReference(TextBlock.ForegroundProperty, "ThemeDim");
            body.Children.Add(source);
        }
        var result = new TextBox { Text = text, IsReadOnly = true, TextWrapping = TextWrapping.Wrap, MinHeight = 42,
            MaxHeight = 165, Margin = new Thickness(0), VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        body.Children.Add(result);
        card.Child = body;
        dismiss.Click += (_, _) =>
        {
            inlineTool.Visibility = Visibility.Collapsed;
            inlineTool.Content = null;
            textToolResult = null;
        };
        copy.Click += (_, _) =>
        {
            try { Clipboard.SetText(result.Text); copy.Content = "Скопировано"; }
            catch (ExternalException) { copy.Content = "Повторить"; }
        };
        textToolResult = result;
        inlineTool.Content = card;
        inlineTool.Visibility = Visibility.Visible;
        Reveal();
        scroller.ScrollToTop();
    }
}
