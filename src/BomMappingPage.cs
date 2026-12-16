using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Inventory.Bom;

namespace Inventory {
 internal sealed partial class Desk {
  bool manuallyMappedText;
  Button columnMapButton;
  Action<Window,Dictionary<string,ComboBox>,Button> mapProbe;
  readonly static string[] MappingNames={"位号","器件名称","值 / 注释","封装","规格","制造商料号","立创 C 编号","数量","不装 DNP","贴装"};
  void OpenCurrentMapping(){
   if(bomPath.Length>0)MapBom(bomPath,"");
   else if(!String.IsNullOrWhiteSpace(bomInput.Text))MapBom(null,bomInput.Text);
   else Say("先粘贴或打开一份 BOM");
  }
  void MapBom(string path,string text){
   var sheets=path==null?BomParser.InspectText(text):BomParser.InspectFile(path);
   if(sheets.Count==0||sheets.All(x=>x.Rows.Count==0))throw new FormatException("没有可以映射的工作表或文本行。");
   var d=Dialog("BOM 字段映射",760,650);
   var shell=new DockPanel{Margin=new Thickness(16)};
   var title=new StackPanel();
   title.Children.Add(OneLine("BOM 字段映射",22,ink,true));
   var intro=Txt("选择工作表、表头和字段。数量可用「位号」代推；切换映射不会改原文件或库存。",12,muted);
   intro.Margin=Gap(0,5,0,9);title.Children.Add(intro);Dock(shell,title,System.Windows.Controls.Dock.Top);
   var selectors=Slots(1,1);
   var ws=new StackPanel{Margin=Gap(0,0,8,0)};
   ws.Children.Add(Caption(path!=null&&String.Equals(Path.GetExtension(path),".xlsx",StringComparison.OrdinalIgnoreCase)?"工作表":"来源"));
   var sheetBox=new ComboBox{ItemsSource=sheets.Select(x=>String.IsNullOrEmpty(x.Name)?"分隔文本":x.Name).ToList()};
   System.Windows.Automation.AutomationProperties.SetName(sheetBox,"BOM 工作表");ws.Children.Add(sheetBox);Column(selectors,ws,0);
   var hr=new StackPanel();hr.Children.Add(Caption("表头行"));
   var headerBox=new ComboBox();System.Windows.Automation.AutomationProperties.SetName(headerBox,"BOM 表头行");hr.Children.Add(headerBox);Column(selectors,hr,1);
   selectors.Margin=Gap(0,0,0,9);Dock(shell,selectors,System.Windows.Controls.Dock.Top);
   var preview=new TextBox{IsReadOnly=true,TextWrapping=TextWrapping.NoWrap,AcceptsReturn=true,
      Height=76,FontSize=11,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto};
   System.Windows.Automation.AutomationProperties.SetName(preview,"BOM 源文件行预览");
   preview.Margin=Gap(0,0,0,9);Dock(shell,preview,System.Windows.Controls.Dock.Top);
   var fields=Slots(1,1);var left=new StackPanel{Margin=Gap(0,0,8,0)};var right=new StackPanel();
   Column(fields,left,0);Column(fields,right,1);
   var choice=new Dictionary<string,ComboBox>(StringComparer.OrdinalIgnoreCase);
   for(int i=0;i<BomParser.MappingFields.Count;i++){
    var key=BomParser.MappingFields[i];var caption=MappingNames[i];
    var col=i<5?left:right;
    col.Children.Add(Caption(caption));
    var selection=new ComboBox{Margin=Gap(0,0,0,6),MaxDropDownHeight=255};
    System.Windows.Automation.AutomationProperties.SetName(selection,"映射 "+caption);
    col.Children.Add(selection);choice[key]=selection;
   }
   var status=Txt("",12,Danger,true);status.Margin=Gap(0,4,0,6);
   var footer=new StackPanel();footer.Children.Add(status);
   var cancel=Btn("取消",d.Close);cancel.IsCancel=true;
   var open=Btn("应用映射",delegate{
    try{
     if(sheetBox.SelectedIndex<0||headerBox.SelectedIndex<0)throw new FormatException("选择包含表头的工作表。");
     var sheet=sheets[sheetBox.SelectedIndex];
     var map=new BomImportMapping{HeaderRow=sheet.Rows[headerBox.SelectedIndex].Number,Worksheet=sheet.Name,Delimiter=sheet.Delimiter};
     foreach(var field in choice)if(field.Value.SelectedIndex>0)map.Columns[field.Key]=field.Value.SelectedIndex-1;
     var parsed=path==null?BomParser.ParseText(text,map):BomParser.ParseFile(path,map);
     if(parsed.Count==0)throw new FormatException("没有物料数据。");
     if(path!=null) {
      bomPath=path;bomText="";bomInput.IsReadOnly=true;
      bomInput.Text="已映射 "+Path.GetFileName(path)+"\n"+parsed.Count+" 行；"+(String.IsNullOrEmpty(sheet.Name)?"分隔文本":sheet.Name)+"，表头 "+map.HeaderRow+" 行。";
     }else bomText=text;
     manuallyMappedText=path==null;
     bomCache=parsed;InvalidatePlan();
     d.DialogResult=true;
    }catch(Exception ex){status.Text=ex.Message;}
   },true);
   footer.Children.Add(Row(open,cancel));Dock(shell,footer,System.Windows.Controls.Dock.Bottom);
   shell.Children.Add(new ScrollViewer{Content=fields,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
   Action headerChanged=delegate{
    if(sheetBox.SelectedIndex<0||headerBox.SelectedIndex<0)return;
    var sheet=sheets[sheetBox.SelectedIndex];var row=sheet.Rows[headerBox.SelectedIndex];
    int width=row.Cells.Length;
    var names=(new[]{"— 不映射 —"}).Concat(Enumerable.Range(0,width).Select(i=>ColumnName(i)+"  ·  "+CellDisplay(row.Cells[i],45))).ToList();
    foreach(var field in choice){
     field.Value.ItemsSource=names;int col;
     field.Value.SelectedIndex=sheet.SuggestedMapping!=null&&sheet.SuggestedMapping.HeaderRow==row.Number&&
      sheet.SuggestedMapping.Columns.TryGetValue(field.Key,out col)&&col<width?col+1:0;
    }
    preview.Text=String.Join(Environment.NewLine,sheet.Rows.Skip(headerBox.SelectedIndex).Take(4).Select(r=>"第 "+r.Number+" 行  ·  "+
      String.Join("  │  ",r.Cells.Take(10).Select(x=>CellDisplay(x,24)))));
    status.Text="";
   };
   headerBox.SelectionChanged+=delegate{headerChanged();};
   sheetBox.SelectionChanged+=delegate{
    if(sheetBox.SelectedIndex<0)return;
    var sheet=sheets[sheetBox.SelectedIndex];
    headerBox.ItemsSource=sheet.Rows.Select(r=>"第 "+r.Number+" 行  ·  "+String.Join(" / ",r.Cells.Take(3).Select(x=>CellDisplay(x,19)))).ToList();
    var chosen=sheet.SuggestedMapping==null?0:sheet.Rows.FindIndex(r=>r.Number==sheet.SuggestedMapping.HeaderRow);
    headerBox.SelectedIndex=sheet.Rows.Count==0?-1:Math.Max(0,chosen);
    open.IsEnabled=sheet.Rows.Count>0;headerChanged();
   };
   sheetBox.SelectedIndex=Math.Max(0,sheets.FindIndex(x=>x.SuggestedMapping!=null));
   if(mapProbe!=null)d.ContentRendered+=delegate{
    d.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle,new Action(delegate{mapProbe(d,choice,open);}));
   };
   d.Content=shell;
   if(d.ShowDialog()==true)Say("已应用映射。点击「检查库存」计算当前清单。");
  }
  static string ColumnName(int i){string s="";for(i++;i>0;i=(i-1)/26)s=(char)('A'+(i-1)%26)+s;return s;}
  static string CellDisplay(string s,int n){
   if(s==null||String.IsNullOrWhiteSpace(s))return "空";
   s=s.Replace('\r',' ').Replace('\n',' ').Trim();return s.Length>n?s.Substring(0,n)+"…":s;
  }
 }
}
