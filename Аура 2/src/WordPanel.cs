using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Aura;
internal sealed partial class Island
{
    private bool songExpanded,manualSongScroll;
    private ScrollViewer? wordsScroller;
    private StackPanel? wordsList;
    private int highlighted=-1;
    private void SetupSongPanel(FrameworkElement view)
    {
        wordsScroller=At<ScrollViewer>(view,"SongScroll");
        wordsList=At<StackPanel>(view,"SongLines");
        wordsScroller.PreviewMouseWheel+=(_,_)=>manualSongScroll=true;
        wordsScroller.PreviewMouseLeftButtonDown+=(_,_)=>manualSongScroll=true;
        Bind(view,"FollowSong",()=>{manualSongScroll=false;CenterLine();});
        Bind(view,"NoSong",()=>EnableWords(false));
        DisplayWords(view);
    }
    private void EnableWords(bool value)
    {
        settings.AutoLyrics=value;
        if(!value)
        {
            songExpanded=false;
            lyricCancel?.Cancel();
            lyricClock.Stop();
            songId=songHint=fullSong="";
            verses.Clear();
        }
        Save();
        Refresh();
        if(screen=="Обзор" && page.Content is FrameworkElement view)DisplayWords(view);
    }
    private void ToggleSongPanel()
    {
        if(!songExpanded){_=ShowTrackLyrics();return;}
        songExpanded=false;
        DisplayWords((FrameworkElement)page.Content);
    }
    private void DisplayWords(FrameworkElement view)
    {
        var card=At<Border>(view,"SongPanel");
        foreach(var name in new[]{"ClockPanel","StatsPanel","TrackInfo"})
            At<FrameworkElement>(view,name).Visibility=songExpanded?Visibility.Collapsed:Visibility.Visible;
        card.Visibility=songExpanded?Visibility.Visible:Visibility.Collapsed;
        At<Button>(view,"SongWords").Content=songExpanded?"⌃  Свернуть":settings.AutoLyrics?"♫  Развернуть":"♫  Текст";
        At<TextBlock>(view,"SongRow").Visibility=songExpanded?Visibility.Collapsed:Visibility.Visible;
        if(!songExpanded)return;
        card.BeginAnimation(OpacityProperty,new DoubleAnimation(0,1,TimeSpan.FromMilliseconds(225)));
        RenderWords();
    }
    private void RenderWords()
    {
        if(!songExpanded || wordsList==null || wordsScroller==null)return;
        highlighted=-1;
        manualSongScroll=false;
        wordsList.Children.Clear();
        wordsList.Margin=new Thickness(4,verses.Count>0?109:6,4,verses.Count>0?109:6);
        var lines=verses.Count>0?verses.Select(v=>v.Line.Length>0?v.Line:"•   •   •"):
            new[]{fullSong.Length>0?fullSong:songHint.Length>0?songHint:"Жду название песни и исполнителя"};
        foreach(var line in lines)
        {
            var label=new TextBlock{Text=line,FontSize=21,FontWeight=FontWeights.SemiBold,
                TextAlignment=TextAlignment.Center,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,7,0,7),
                Opacity=verses.Count==0?1:.5,RenderTransformOrigin=new Point(.5,.5),RenderTransform=new ScaleTransform()};
            label.SetResourceReference(TextBlock.ForegroundProperty,"ThemeInk");
            wordsList.Children.Add(label);
        }
        wordsScroller.ScrollToTop();
        PaintSong();
        wordsScroller.Dispatcher.InvokeAsync(CenterLine,System.Windows.Threading.DispatcherPriority.Loaded);
    }
    private void HighlightLine(int index)
    {
        if(!songExpanded || wordsList==null || highlighted==index || index>=wordsList.Children.Count)return;
        if(highlighted>=0 && highlighted<wordsList.Children.Count)StyleLine(highlighted,false);
        highlighted=index;
        if(index>=0)StyleLine(index,true);
        if(!manualSongScroll)CenterLine();
        void StyleLine(int i,bool active)
        {
            var text=(TextBlock)wordsList.Children[i];
            text.SetResourceReference(TextBlock.ForegroundProperty,active?"ThemeAccent":"ThemeInk");
            text.BeginAnimation(OpacityProperty,new DoubleAnimation(active?1:.5,TimeSpan.FromMilliseconds(210)));
            var scale=(ScaleTransform)text.RenderTransform;
            var anim=new DoubleAnimation(active?1:.92,TimeSpan.FromMilliseconds(315)){EasingFunction=new BackEase{Amplitude=.48,EasingMode=EasingMode.EaseOut}};
            scale.BeginAnimation(ScaleTransform.ScaleXProperty,anim);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty,anim);
        }
    }
    private void CenterLine()
    {
        if(wordsScroller==null || wordsList==null || highlighted<0 || highlighted>=wordsList.Children.Count || !wordsScroller.IsVisible)return;
        var item=(TextBlock)wordsList.Children[highlighted];
        if(!item.IsArrangeValid)return;
        double delta=item.TranslatePoint(new Point(0,item.ActualHeight/2),wordsScroller).Y-wordsScroller.ViewportHeight/2;
        var dest=Math.Clamp(wordsScroller.VerticalOffset+delta,0,wordsScroller.ScrollableHeight);
        var shift=new TranslateTransform();
        wordsList.RenderTransform=shift;
        shift.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(Math.Clamp(dest-wordsScroller.VerticalOffset,-110,110),0,
            TimeSpan.FromMilliseconds(320)){EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut}});
        wordsScroller.ScrollToVerticalOffset(dest);
    }
}
