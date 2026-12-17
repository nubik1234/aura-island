using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;

namespace Aura;
internal sealed partial class Island
{
    private const string DayWords = "сегодня|завтра|послезавтра|понедельник[а]?|вторник[а]?|сред[уы]|четверг[а]?|пятниц[уы]|суббот[уы]|воскресень[ея]";
    private const string ClockWords = @"(?<hour>\d{1,2})(?:[: ](?<minute>\d{2}))?(?: часов| часа| час)?";

    private static DateTimeOffset? SpokenDue(Match m)
    {
        var day=m.Groups["day"].Value;
        var offset=day switch { "сегодня" or ""=>0,"завтра"=>1,"послезавтра"=>2,_=>-1 };
        if(offset<0){
            var names=new[]{"воскресень","понедельник","вторник","сред","четверг","пятниц","суббот"};
            var index=Array.FindIndex(names,n=>day.StartsWith(n,StringComparison.Ordinal));
            if(index<0)return null;
            offset=(index-(int)DateTime.Today.DayOfWeek+7)%7;
        }
        var hour=m.Groups["hour"].Success?int.Parse(m.Groups["hour"].Value):23;
        var minute=m.Groups["minute"].Success?int.Parse(m.Groups["minute"].Value):m.Groups["hour"].Success?0:59;
        if(hour>23||minute>59)return null;
        var due=ReminderTime(DateTime.Today.AddDays(offset),new TimeSpan(hour,minute,0));
        if(day=="" && due<=DateTimeOffset.Now)due=ReminderTime(DateTime.Today.AddDays(1),due.LocalDateTime.TimeOfDay);
        return due;
    }

    private static Reminder? RelativeReminder(string command)
    {
        var request=Regex.Replace(command,@"^напомни (?:мне )?(?:на (?=сегодня |завтра |послезавтра ))?","");
        var when=$@"(?:(?:(?:в|на) )?(?<day>{DayWords}) )?в {ClockWords}";
        var match=Regex.Match(Voice.ClockDigits(request),$@"^(?:{when} (?<body>.+)|(?<body>.+?) {when})$");
        if(!match.Success || SpokenDue(match) is not {} due || due<=DateTimeOffset.Now)return null;
        return new Reminder(match.Groups["body"].Value,due,ReminderMode.Once);
    }

    private bool AppendSpokenNote(string request)
    {
        var matches=settings.Notes.Where(n=>Voice.Normalize(n.Title).Length>0 &&
            request.StartsWith(Voice.Normalize(n.Title)+" ",StringComparison.Ordinal)).OrderByDescending(n=>Voice.Normalize(n.Title).Length).ToArray();
        if(matches.Length==0){Announce("Назови существующую заметку и текст для добавления.");return false;}
        var note=matches[0];
        var key=Voice.Normalize(note.Title);
        if(matches.Skip(1).Any(n=>Voice.Normalize(n.Title)==key)){
            Announce("Есть несколько заметок с таким названием. Уточни название в редакторе.");return false;
        }
        var editor=new RichTextBox();
        LoadRich(editor,note);
        var range=new TextRange(editor.Document.ContentStart,editor.Document.ContentEnd);
        if(range.Text.TrimEnd('\r','\n')!=note.Text.TrimEnd('\r','\n') && note.Rich.Length>0){
            Announce("Проверь формат заметки в редакторе.");return false;
        }
        editor.AppendText((note.Text.Length==0?"":"\r\n")+request[(key.Length+1)..]);
        range=new TextRange(editor.Document.ContentStart,editor.Document.ContentEnd);
        using var buffer=new MemoryStream();
        range.Save(buffer,DataFormats.Rtf);
        note.Rich=Convert.ToBase64String(buffer.ToArray());
        note.Text=range.Text.TrimEnd('\r','\n');
        note.Updated=DateTimeOffset.Now;
        selectedNote=note.Id;
        Save();
        return true;
    }
}
