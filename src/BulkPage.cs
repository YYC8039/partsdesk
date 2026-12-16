using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Inventory {
 internal sealed partial class Desk {
  sealed class Intake {
   public string Name{get;set;} public string Value{get;set;} public string Package{get;set;}
   public string Location{get;set;} public string Result{get;set;} public string Status{get;set;}
   public Part Part;
  }
  Action<Window, TextBox, Button, Button, DataGrid> bulkProbe;
  static string[] SplitIntake(string line){
    char split=line.IndexOf('\t')>=0?'\t':line.IndexOf('，')>=0&&line.IndexOf(',')<0?'，':',';
    var cells=new List<string>();var value=new StringBuilder();bool quotes=false,afterQuote=false;
    for(int i=0;i<line.Length;i++){
      char ch=line[i];
      if(quotes){
        if(ch=='"'){ if(i+1<line.Length&&line[i+1]=='"'){value.Append('"');i++;}else{quotes=false;afterQuote=true;} }
        else value.Append(ch);
      } else if(ch==split){cells.Add(value.ToString().Trim());value.Clear();afterQuote=false;}
      else if(ch=='"'&&!afterQuote&&value.ToString().Trim().Length==0){value.Clear();quotes=true;}
      else if(!afterQuote) value.Append(ch);
      else if(!Char.IsWhiteSpace(ch))throw new FormatException("引号后的字段无效");
    }
    if(quotes)throw new FormatException("引号未闭合");
    cells.Add(value.ToString().Trim());return cells.ToArray();
  }
  List<Intake> ParseIntake(string input,bool exact){
    var output=new List<Intake>();var existing=new HashSet<string>(StringComparer.OrdinalIgnoreCase);var batch=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    if(input.Length>2000000)throw new FormatException("文字太长，请分批入库。");
    foreach(var p in store.ListParts(true))existing.Add((string.IsNullOrWhiteSpace(p.Value)?p.Name:p.Value).Trim()+"|"+(p.Package??"").Trim());
    var rows=input.Replace("\r","").Split('\n');
    for(int i=0;i<rows.Length;i++){
     if(string.IsNullOrWhiteSpace(rows[i]))continue;
     var row=new Intake{Name=(i+1).ToString(),Value="",Result="",Status="格式错误"};
     string[] cells;
     try{cells=SplitIntake(rows[i]);}catch(FormatException error){row.Result=error.Message;output.Add(row);continue;}
     row.Value=cells[0];row.Package=cells.Length>3?cells[3]:"";row.Location=cells.Length>2?cells[2]:"";
     if(i==0&&(row.Value=="值"||row.Value=="值或型号"||row.Value=="型号"||String.Equals(row.Value,"Value",StringComparison.OrdinalIgnoreCase)))continue;
     long qty;
     if(cells.Length<3||cells.Length>4||row.Value==""||row.Location==""||!long.TryParse(cells[1],out qty)||qty<0||qty>int.MaxValue){
       row.Result="需要值或型号、非负数量、位置"; output.Add(row); continue;
     }
     string key=row.Value+"|"+row.Package;
     if(existing.Contains(key)){row.Status="库存冲突";row.Result="可能已有，请在库存页核对；未覆盖";}
     else if(!batch.Add(key)){row.Status="本批重复";row.Result="沿用本批第一条；这行不导入";}
     else {
       row.Status="可新增";row.Result=qty+(exact?" 件 · 精确":" 件 · 估算");
       var slots=row.Location.Split(new[]{':','：'},2);
       row.Part=new Part{Name=row.Value,Value=row.Value,ValueNorm=row.Value,Package=row.Package,Box=slots.Length==2?slots[0].Trim():"",Slot=slots[slots.Length-1].Trim(),
        QtyMode=exact?"exact":"approx",QtyExact=exact?(long?)qty:null,QtyApprox=exact?null:(long?)qty,LastConfirmedAt=DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss",System.Globalization.CultureInfo.InvariantCulture)};
     }
     output.Add(row);
    }
    return output;
  }
  void Bulk() {
    var d=Dialog("批量入库",870,650);
    var shell=new DockPanel{Margin=new Thickness(12)};
    var title=Txt("批量入库",22,ink,true);title.Margin=Gap(0,0,0,3);Dock(shell,title,System.Windows.Controls.Dock.Top);
    var intro=Txt("粘贴一行一件，或打开简式 CSV。先标出重复与错误，再新增通过的行。",12,muted);
    intro.Margin=Gap(0,0,0,8);Dock(shell,intro,System.Windows.Controls.Dock.Top);
    var top=new DockPanel();
    var source=new TextBox{AcceptsReturn=true,VerticalContentAlignment=VerticalAlignment.Top,Height=82,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
    System.Windows.Automation.AutomationProperties.SetName(source,"待入库文本");
    var label=Txt("来源：手工输入或粘贴",12,muted);label.Margin=Gap(5,0,0,0);
    var file=Btn("打开简式 CSV",delegate{
     var choose=new OpenFileDialog{CheckFileExists=true,Multiselect=false,Filter="简式文件 (*.csv;*.tsv;*.txt)|*.csv;*.tsv;*.txt"};
     if(choose.ShowDialog(d)!=true)return;
     var info=new FileInfo(choose.FileName);if(info.Length>3000000)throw new IOException("文件大于 3 MB，请先分批。");
     source.Text=Bom.BomParser.Decode(File.ReadAllBytes(choose.FileName));
     label.Text="来源："+info.Name;
    });
    var exact=new CheckBox{Content="已实点，记精确数量",Foreground=ink,VerticalAlignment=VerticalAlignment.Center};
    var command=Row(file,exact,label);command.Margin=Gap(0,0,0,5);Dock(top,command,System.Windows.Controls.Dock.Top);
    var fmt=Txt("格式：值或型号, 数量, 盒号:格号, 封装    例：100nF, 50, A:2-2, 0603",11,muted);
    fmt.Margin=Gap(0,5,0,0);Dock(top,fmt,System.Windows.Controls.Dock.Bottom);
    top.Children.Add(source);var first=Card(top,Gap(8,7,8,7));first.Margin=Gap(0,0,0,7);Dock(shell,first,System.Windows.Controls.Dock.Top);
    var status=Txt("预览后才知道哪些会写入。",12,muted,true);status.Margin=Gap(0,2,0,6);Dock(shell,status,System.Windows.Controls.Dock.Top);
    var table=Table("行|Name|36","审核|Status|1*|strong","器件|Value|1.15*","封装|Package|.65*","位置|Location|.8*","说明|Result|1.85*");
    table.RowHeight=32;System.Windows.Automation.AutomationProperties.SetName(table,"批量入库预览");
    var viewport=new Grid();viewport.Children.Add(table);
    var empty=Txt("等待预览，不会自动写入。",13,muted);empty.HorizontalAlignment=HorizontalAlignment.Center;empty.IsHitTestVisible=false;viewport.Children.Add(empty);
    List<Intake> preview=null;bool submitted=false;
    Button apply=null;apply=Btn("确认新增",delegate{
      if(preview==null||submitted)return;
      int count=preview.Count(r=>r.Part!=null);
      if(count==0)return;
      try{
       var before=preview.Select(r=>r.Name+"|"+r.Status+"|"+r.Result).ToArray();
       store.AddMany(new[]{0}.SelectMany(dummy=>{
         var now=ParseIntake(source.Text,exact.IsChecked==true);
         if(!before.SequenceEqual(now.Select(r=>r.Name+"|"+r.Status+"|"+r.Result)))throw new InvalidOperationException("库存已经变化，请重新预览，未写入任何记录。");
         return now.Where(r=>r.Part!=null).Select(r=>r.Part);
       }));
       submitted=true;d.DialogResult=true;
      }catch(Exception ex){preview=null;apply.IsEnabled=false;status.Text=ex.Message;}
    },true);
    apply.IsEnabled=false;
    Action reset=delegate{preview=null;table.ItemsSource=null;apply.IsEnabled=false;apply.Content="确认新增";empty.Visibility=Visibility.Visible;status.Text="内容有改动，请重新预览。";};
    source.TextChanged+=delegate{label.Text="来源：手工输入或粘贴";reset();};exact.Checked+=delegate{reset();};exact.Unchecked+=delegate{reset();};
    var pre=Btn("生成预览",delegate{
      preview=ParseIntake(source.Text,exact.IsChecked==true);table.ItemsSource=preview;
      int valid=preview.Count(x=>x.Part!=null), bad=preview.Count(x=>x.Status=="格式错误"), duplicates=preview.Count-valid-bad;
      status.Text=valid+" 条可新增    /    "+duplicates+" 条冲突或重复    /    "+bad+" 条格式错误";
      empty.Visibility=preview.Count==0?Visibility.Visible:Visibility.Collapsed;
      apply.IsEnabled=valid>0;apply.Content="确认新增 "+valid+" 条";Say("预览完成，库存未改动");
    },false);
    var cancel=Btn("关闭",delegate{d.Close();});cancel.IsCancel=true;
    var buttons=Row(pre,apply,cancel);buttons.Margin=Gap(0,6,0,0);Dock(shell,buttons,System.Windows.Controls.Dock.Bottom);
    shell.Children.Add(Card(viewport,new Thickness(0)));d.Content=shell;d.Loaded+=delegate{source.Focus();};
    if(bulkProbe!=null)d.ContentRendered+=delegate{d.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(delegate{bulkProbe(d,source,pre,apply,table);}));};
    if(d.ShowDialog()==true){ShowPage("stock");Say("已新增通过的记录；重复和错误未写入。");}
  }
 }
}
