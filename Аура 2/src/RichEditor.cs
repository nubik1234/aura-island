using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Interop;
using System.Windows.Threading;
using UI=System.Windows.Automation;
namespace Aura;
internal sealed partial class Island
{
 void SetupRich(RichTextBox body,WrapPanel tools)
 {
  void Add(string label,string hint,Action run){
   var b=Chip(label,()=>{body.Focus();run();});b.Focusable=false;b.ToolTip=hint;b.Padding=new Thickness(9,4,9,4);b.FontWeight=FontWeights.Bold;tools.Children.Add(b);}
  Add("Ж","Полужирный",()=>System.Windows.Documents.EditingCommands.ToggleBold.Execute(null,body));
  Add("К","Курсив",()=>System.Windows.Documents.EditingCommands.ToggleItalic.Execute(null,body));
  Add("Ч","Подчеркнуть",()=>System.Windows.Documents.EditingCommands.ToggleUnderline.Execute(null,body));
  Add("H","Заголовок",()=>body.Selection.ApplyPropertyValue(FontSizeProperty,body.Selection.GetPropertyValue(FontSizeProperty) is double size && size==22?14d:22d));
  Add("▰","Маркер",()=>body.Selection.ApplyPropertyValue(System.Windows.Documents.TextElement.BackgroundProperty,
    body.Selection.GetPropertyValue(System.Windows.Documents.TextElement.BackgroundProperty) is SolidColorBrush brush && brush.Color.A>0?Brushes.Transparent:new SolidColorBrush(MixColor(deep23.Color,Colors.Black,.36))));
  Add("•","Пункты",()=>System.Windows.Documents.EditingCommands.ToggleBullets.Execute(null,body));
  Add("1.","Нумерация",()=>System.Windows.Documents.EditingCommands.ToggleNumbering.Execute(null,body));
  Add("☑","Добавить или убрать флажок",()=>{
   var p=body.CaretPosition.Paragraph;if(p==null)return;
   var first=p.ContentStart.GetInsertionPosition(System.Windows.Documents.LogicalDirection.Forward);
   var text=first.GetTextInRun(System.Windows.Documents.LogicalDirection.Forward);
   if(text.StartsWith("☐")||text.StartsWith("☑"))
    first.DeleteTextInRun(text.Length>1 && text[1]==' '?2:1);
   else first.InsertTextInRun("☐ ");
  });
  body.PreviewMouseLeftButtonDown+=(_,e)=>{
   if(ToggleNoteAt(body,e.GetPosition(body))){e.Handled=true;Save();}
  };
 }
 static bool ToggleNoteAt(RichTextBox body,Point point){

   var paragraph=body.GetPositionFromPoint(point,false)?.Paragraph;
   if(paragraph==null)return false;
   var first=paragraph.ContentStart.GetInsertionPosition(System.Windows.Documents.LogicalDirection.Forward);
   var text=first.GetTextInRun(System.Windows.Documents.LogicalDirection.Forward);
   if(text.Length==0 || text[0] is not ('☐' or '☑'))return false;
   var end=first.GetPositionAtOffset(1)!;
   var hit=Rect.Union(first.GetCharacterRect(System.Windows.Documents.LogicalDirection.Forward),
                      end.GetCharacterRect(System.Windows.Documents.LogicalDirection.Backward));
   hit.Inflate(2,1);
   if(!hit.Contains(point))return false;
   new System.Windows.Documents.TextRange(first,end).Text=text[0]=='☐'?"☑":"☐";
   return true;
 }
 void LoadRich(RichTextBox body,JournalNote? note)
 {
  body.Document=new System.Windows.Documents.FlowDocument{PagePadding=new Thickness(2)};
  var range=new System.Windows.Documents.TextRange(body.Document.ContentStart,body.Document.ContentEnd);
  if(!string.IsNullOrEmpty(note?.Rich))try{
   using var stream=new MemoryStream(Convert.FromBase64String(note.Rich));range.Load(stream,DataFormats.Rtf);return;
  }catch(Exception){}
  range.Text=note?.Text??"";
 }
}
