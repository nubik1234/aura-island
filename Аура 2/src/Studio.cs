using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Threading.Tasks;

namespace Aura;

internal sealed partial class Island
{
    private bool inWelcome;
    private Border TabLabel(string icon, string text, bool active)
    {
        var row = IconLabel(icon, text, out var label);
        label.Margin = new Thickness(6,0,0,0);
        label.FontWeight = active ? FontWeights.Bold : FontWeights.Medium;
        var box = new Border { Child = row, Width = 132, Padding = new Thickness(10,0,0,0) };
        void Resize()
        {
            var narrow = ActualWidth < 830;
            label.Visibility = narrow ? Visibility.Collapsed : Visibility.Visible;
            box.Width = narrow ? 38 : 132;
        }
        SizeChangedEventHandler change = (_,_) => Resize();
        box.Loaded += (_,_) => { Resize(); SizeChanged += change; };
        box.Unloaded += (_,_) => SizeChanged -= change;
        return box;
    }

    private static readonly string[] Colors2 = { "#BE93FF","#D5B8FF","#F2A2DE","#76E3A0","#FFE18C","#999FA9","#87BBFF","#EA7A77","#57D4D0","#9177EA","#E39A56","#9ACBDC" };
    private static readonly string[] Names2 = { "Аметист","Сирень","Орхидея","Лес","Лимон","Графит","Океан","Коралл","Лагуна","Черника","Янтарь","Лёд" };
    private WrapPanel Swatches(Action<int> select)
    {
        var row = new WrapPanel();
        void Mark(int selected)
        {
            for(int j=0;j<row.Children.Count;j++)
                ((Button)row.Children[j]).Content = j == selected ? "✓" : "";
        }
        for(int j=0;j<Colors2.Length;j++)
        {
            int id=j;
            var b=new Button { Width=40, Height=37, Padding=new Thickness(0), Margin=new Thickness(0,0,8,8),
                ToolTip=Names2[j], Background=Paint(Colors2[j]), Foreground=Brushes.Black, FontWeight=FontWeights.Bold, FontSize=18 };
            System.Windows.Automation.AutomationProperties.SetName(b,Names2[j]);
            b.Click += (_,_) => { select(id); Mark(id); };
            row.Children.Add(b);
        }
        Mark(settings.Theme);
        return row;
    }

    private void StudioSettings(StackPanel root)
    {
        var sounds=At<ContentControl>(root,"SoundsSettings");
        void BuildAudio(){
            var audio=View("AudioSettings");
            ConfigureAlarmSound(audio);ConfigureReminderSounds(audio,BuildAudio);
            sounds.Content=audio;
        }
        BuildAudio();
        var startup=new StackPanel();
        foreach(var extra in new[]{DeckSettings(),WidgetSettings(),SessionSettings(),Board(startup)})root.Children.Add(extra);
        var soon=new StackPanel();
        soon.Children.Add(Caption2("Скоро в Ауре",23));
        foreach(var (icon,title,desc) in new[]{
          ("system","Игровые сессии","Автоматическое начало игры, время, FPS и нагрузка на компьютер."),
          ("focus","Растяжение островка","Островок потянется к курсору и плавно вернётся на место."),
          ("aura","Выбор значка помощника","Пока доступен стандартный значок Ауры."),
          ("apps","Питомцы","Котики и другие компаньоны с реакциями на рабочем столе.")}){
            var line=new DockPanel();var art=AssetIcon(icon);art.Width=art.Height=34;art.Margin=new Thickness(4,0,14,0);line.Children.Add(art);
            var words=new StackPanel();words.Children.Add(Txt23(title,17,"ink",true));words.Children.Add(Caption2(desc,13));
            line.Children.Add(words);var card=Glass23(line,soon.Children.Count);card.IsVisibleChanged+=(_,_)=>{if(card.IsVisible)Arrive23(card);};soon.Children.Add(card);
        }
        root.Children.Add(Board(soon));
        var sections = root.Children.OfType<Border>().ToArray();
        var tabs=new WrapPanel();
        var captions = new[]{"Оформление","Помощник","Инструменты","Модель","Stream Deck","Виджеты","Связь и игры","Звук и уведомления","Общие","Автозапуск","Скоро"};
        var order = new[]{3,0,2,1,6,7,8,4,5,9,10};
        void Select(int id)
        {
            for(int j=0;j<sections.Length;j++)
            {
                sections[j].Visibility = j==order[id]?Visibility.Visible:Visibility.Collapsed;
                var b=(Button)tabs.Children[j];
                b.SetResourceReference(BackgroundProperty,j==id?"ThemeAccent":"ThemeButton");
                b.SetResourceReference(ForegroundProperty,j==id?"ThemeInkDark":"ThemeInk");
            }
            if(id==9&&startup.Children.Count==0){
                var system=(StackPanel)View("Система");
                ConfigureSystem(system,true);
                var rules=system.Children[2];
                system.Children.Remove(rules);
                startup.Children.Add(rules);
            }
            scroller.ScrollToTop();
            sections[order[id]].BeginAnimation(OpacityProperty,new DoubleAnimation(.25,1,TimeSpan.FromMilliseconds(190)));
        }
        for(int j=0;j<captions.Length;j++)
        {
            int id=j;
            var b=new Button {Content=captions[j],Margin=new Thickness(0,0,7,9)};
            b.Click+=(_,_)=>Select(id);
            tabs.Children.Add(b);
        }
        root.Children.Insert(1,tabs);
        var appearance=(StackPanel)sections[3].Child;
        var palette=At<WrapPanel>(root,"ThemePalette");
        foreach(Button b in palette.Children.OfType<Button>())
            if(b.Name!="Background" && b.Name!="Clear") b.Visibility=Visibility.Collapsed;
        appearance.Children.Insert(1,Swatches(SetTheme));
        var options=new StackPanel();
        IslandOptions(options);
        appearance.Children.Insert(2,options);

        Select(0);
    }

    private bool Welcome(string? capture = null)
    {
        inWelcome=true;
        var previous=settings.Theme;
        var grid=new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(204)});
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.Children.Add(new Border { Background=new ImageBrush(Art("orbit")){Stretch=Stretch.UniformToFill},CornerRadius=new CornerRadius(26,0,0,26) });
        grid.Children.Add(new TextBlock{Text="А У Р А    /    02",FontWeight=FontWeights.Bold,FontSize=17,Margin=new Thickness(24,30,0,0),Foreground=Brushes.White});
        var body=new DockPanel {Margin=new Thickness(30)};
        Grid.SetColumn(body,1);
        grid.Children.Add(body);
        var card = new Border {Child=grid,CornerRadius=new CornerRadius(26)};
        card.SetResourceReference(Border.BackgroundProperty,"ThemeCard");
        var dialog=new Window {Owner=this,Width=630,Height=422,Title="Аура 2 · Знакомство",Content=card,
            WindowStyle=WindowStyle.None,AllowsTransparency=true,Background=Brushes.Transparent,ResizeMode=ResizeMode.NoResize,
            WindowStartupLocation=WindowStartupLocation.CenterScreen,Topmost=true,FontFamily=FontFamily};
        dialog.Resources.MergedDictionaries.Add(Resources);
        var footer=new DockPanel();
        DockPanel.SetDock(footer,Dock.Bottom);
        body.Children.Add(footer);
        var back=new Button{Content="Назад",HorizontalAlignment=HorizontalAlignment.Left};
        var next=new Button{IsDefault=true,Style=(Style)FindResource("Accent"),HorizontalAlignment=HorizontalAlignment.Right};
        footer.Children.Add(back);
        footer.Children.Add(next);
        var stack=new StackPanel();
        body.Children.Add(stack);
        var name=new TextBox{Text=settings.Name,MaxLength=40,FontSize=17};
        var widget=new CheckBox{Content="Закрепить виджет с часами и погодой",IsChecked=settings.PinDesktopWidget};
        var keys=new CheckBox{Content="Показывать нажатия WASD",IsChecked=settings.PinKeysWidget};
        var hide=new CheckBox{Content="Прятать островок в играх на весь экран",IsChecked=settings.HideFullscreen};
        var lyrics=new CheckBox{Content="Строки песен · передавать название и артиста в LRCLIB",IsChecked=settings.AutoLyrics,FontSize=11};
        int step=0;
        void Draw()
        {
            stack.Children.Clear();
            var counter=new TextBlock{Text=$"НАСТРОЙКА     {step+1}   /   3",FontWeight=FontWeights.Bold,Margin=new Thickness(0,0,0,17)};
            counter.SetResourceReference(TextBlock.ForegroundProperty,"ThemeAccent");
            stack.Children.Add(counter);
            stack.Children.Add(new TextBlock{Text=new[]{"Привет, я Аура","Выбери оттенок","Всё под рукой"}[step],FontWeight=FontWeights.Bold,FontSize=28});
            stack.Children.Add(new TextBlock{Text=new[]{"Как ты хочешь называть помощника? Введи имя из двух или более букв.","Посмотри, как меняется оформление. Остальные настройки доступны в разделе «Параметры».","Нажми на островок, чтобы раскрыть его. Быстрые команды открываются по Ctrl + Alt + Пробел."}[step],FontSize=14,Margin=new Thickness(0,9,0,18)});
            if(step==0) { stack.Children.Add(name); name.Focus(); }
            if(step==1) stack.Children.Add(Swatches(i=>{settings.Theme=i;ApplyTheme();}));
            if(step==2) {stack.Children.Add(widget);stack.Children.Add(keys);stack.Children.Add(hide);stack.Children.Add(lyrics);}
            next.IsEnabled=step!=0 || Voice.Normalize(name.Text).Count(char.IsLetter)>=2;
            next.Content=step==2?"Открыть Ауру":"Продолжить   →";
            back.Content=step==0?"Выйти":"Назад";
            if(capture==null) stack.BeginAnimation(OpacityProperty,new DoubleAnimation(.1,1,TimeSpan.FromMilliseconds(220)));
        }
        name.TextChanged+=(_,_)=>next.IsEnabled=Voice.Normalize(name.Text).Count(char.IsLetter)>=2;
        back.Click+=(_,_)=>{if(step==0)dialog.DialogResult=false;else{step--;Draw();}};
        next.Click+=(_,_)=>{if(step==2)dialog.DialogResult=true;else{step++;Draw();}};
        dialog.Loaded+=(_,_)=>{
            Draw();
            if(capture!=null)
            {
                for(int i=0;i<3;i++)
                {
                    dialog.UpdateLayout();
                    StudioShot(card,capture,"Шаг "+i);
                    next.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                }
            }
        };
        bool ok=dialog.ShowDialog()==true;
        inWelcome=false;
        if(!ok){settings.Theme=previous;ApplyTheme();return false;}
        settings.Name=name.Text.Trim();
        settings.PinDesktopWidget=widget.IsChecked==true;
        settings.PinKeysWidget=keys.IsChecked==true;
        settings.HideFullscreen=hide.IsChecked==true;
        settings.AutoLyrics=lyrics.IsChecked==true;
        settings.StudioReady=true;
        if(tray!=null)tray.Text=settings.Name;
        Save();
        Refresh();
        return true;
    }

    private static void StudioShot(FrameworkElement el,string folder,string file)
    {
        var bmp=new RenderTargetBitmap((int)el.ActualWidth,(int)el.ActualHeight,96,96,PixelFormats.Pbgra32);
        bmp.Render(el);
        var enc=new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bmp));
        using var output=File.Create(Path.Combine(folder,file+".png"));
        enc.Save(output);
    }
    public async Task CheckStudio(string folder)
    {
        if(!Welcome(folder)||!settings.StudioReady)throw new InvalidOperationException();
        if(cover?.Clip is not RectangleGeometry mask || mask.Rect.Width!=cover.Width || mask.Rect.Height!=cover.Height)throw new InvalidOperationException("cover");
        settings.Pet=1; UpdatePet();
        if(petWindow!=null)throw new InvalidOperationException("Pet");
        settings.WinterMode=true; Refresh();
        await Task.Delay(380);
        StudioShot(frame2,folder,"Зима");
        playing=true; track="Тестовый трек"; artist="Аура"; settings.AutoLyrics=true;
        Refresh();
        verses=ParseSong("[00:00.15]Первый снег\n[00:02.30][00:12.50]Город зажигает огни\n[00:05.00]");
        trackPosition=TimeSpan.FromSeconds(3); Refresh();
        await Task.Delay(420);
        if(At<TextBlock>(pill,"Sung").Text!="Город зажигает огни")throw new InvalidOperationException("sync");
        StudioShot(frame2,folder,"Музыка");
        trackPosition=TimeSpan.FromSeconds(1); PaintSong();
        if(At<TextBlock>(pill,"Sung").Text!="Первый снег")throw new InvalidOperationException("seek");
        var startScale=beat.ScaleY;
        PulseIsland(0); startScale=beat.ScaleY; PulseIsland(.85);
        if(beat.ScaleY<=startScale)throw new InvalidOperationException("pulse");
        track="Believer";artist="Imagine Dragons"; Refresh();
        await FetchSong(track,artist);
        File.WriteAllText(Path.Combine(folder,"LRCLIB.txt"),"Строк с временными метками: "+verses.Count);
        playing=false;track=artist="";trackPosition=TimeSpan.Zero;Refresh();settings.AutoLyrics=false;
        if(verses.Count>0 || lyricClock.IsEnabled)throw new InvalidOperationException("song cleanup");
        settings.WinterMode=false; Refresh();
        await Task.Delay(350);
        if(Height!=Short || winter.IsVisible)throw new InvalidOperationException("trim disabled");
        settings.WinterMode=true;Refresh();
        SetOpen(true);
        await Task.Delay(500);
        foreach(var item in navigation)
        {
            Navigate(item.Name);
            await Task.Delay(260);
            UpdateLayout();
            StudioShot(frame2,folder,item.Name);
        }
        Navigate("Время");
        var input = At<TextBox>((FrameworkElement)page.Content,"Seconds");
        var wheel = new System.Windows.Input.MouseWheelEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0,-120)
            { RoutedEvent=UIElement.PreviewMouseWheelEvent };
        input.RaiseEvent(wheel);
        if(input.Text!="01" || timerLength.Seconds!=1)throw new InvalidOperationException("wheel");
        At<Button>((FrameworkElement)page.Content,"WatchTab").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        stopwatch.Start();
        await Task.Delay(320);
        At<Button>((FrameworkElement)page.Content,"Lap").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if(laps.Count!=1)throw new InvalidOperationException("lap");
        await Task.Delay(120);
        StudioShot(frame2,folder,"Секундомер");
        stopwatch.Reset();
        Navigate("Обзор");
        playing=true; track="Тест";artist="Аура";settings.AutoLyrics=true;Refresh();
        verses=ParseSong("[00:00.15]Первый снег\n[00:02.30]Город зажигает огни\n[00:05.00]За окном мерцают звёзды\n[00:09.00]И тихо падает снег");
        fullSong="Тест";trackPosition=TimeSpan.FromSeconds(3);
        await ShowTrackLyrics();
        await Task.Delay(500);
        StudioShot(frame2,folder,"Строки");
        if(highlighted!=1 || compactTitle.Visibility!=Visibility.Collapsed)throw new InvalidOperationException("line only");
        ToggleSongPanel();
        if(songExpanded||!settings.AutoLyrics)throw new InvalidOperationException("fold");
        track="Второй";Refresh();
        if(!settings.AutoLyrics||verses.Count>0)throw new InvalidOperationException("switch");
        playing=false;track=artist="";settings.AutoLyrics=false; Refresh();
        Navigate("Параметры");
        var tools=(WrapPanel)((StackPanel)page.Content).Children[1];
        ((Button)tools.Children[2]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Task.Delay(350);
        StudioShot(frame2,folder,"Инструменты");
        var holder=At<StackPanel>((FrameworkElement)page.Content,"AssistantCustomization");
        var modeName=holder.Children.OfType<TextBox>().Single(b=>b.MaxLength==60);
        modeName.Text="Тест запуска";
        var choices=(WrapPanel)holder.Children.OfType<ScrollViewer>().First().Content;
        foreach(var choice in choices.Children.OfType<CheckBox>().Take(2))choice.IsChecked=true;
        holder.Children.OfType<WrapPanel>().SelectMany(group=>group.Children.OfType<Button>()).Single(b=>b.Content as string=="Сохранить режим").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if(settings.AssistantModes.Single(m=>m.Name=="Тест запуска").Targets().Length!=2)throw new InvalidOperationException("mode UI");
        var modeTest=new AssistantMode("Игры","A",false){LaunchNames=new[]{"A","B","A"}};
        if(System.Text.Json.JsonSerializer.Deserialize<AssistantMode>(System.Text.Json.JsonSerializer.Serialize(modeTest))!.Targets().Length!=2 ||
           new AssistantMode("Старый","A",false).Targets().Single()!="A")throw new InvalidOperationException("multi");
        Navigate("Обзор"); Width=590;
        await Task.Delay(350);
        StudioShot(frame2,folder,"Узкий");
    }
}
