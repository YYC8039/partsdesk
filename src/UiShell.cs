using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;

namespace Inventory {
 internal sealed partial class Desk {
  static bool Dark;
  bool compact, shortWindow;
  static readonly Dictionary<string,string> Map=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase) {
   {"#172B2D","#E8F2EE"},{"#536B6C","#A7BFBA"},{"#DCE7E3","#304A49"},{"#F3F7F4","#122426"},
   {"#FFFFFF","#1B3032"},{"#146052","#8AD7B9"},{"#815022","#F3BE80"},{"#EAF2EE","#233B3A"},
   {"#163335","#132829"},{"#162F30","#132829"},{"#294B47","#294740"},{"#42675F","#477264"},
   {"#DDEDE6","#304B45"},{"#123E36","#E2F9EC"},{"#CFDEDA","#48625F"},{"#ECF1EF","#283E3F"},
   {"#45605C","#B6CEC6"},{"#E8F3EC","#274139"},{"#9C393A","#F2AAA5"},{"#A7DBBC","#A7DBBC"},
   {"#E1F3E9","#263E37"},{"#815922","#EABD85"},{"#F7F2E8","#3D362A"},{"#FCEDEA","#452B2C"},
   {"#F5F8F6","#203535"},{"#DBEFE7","#2A4039"},{"#F5FAF7","#223837"},{"#E7EEEA","#354B48"}
  };
  static string Palette(string hex) {
   string value;
   return Dark && Map.TryGetValue(hex,out value)?value:hex;
  }
  internal static void SetTheme(bool dark) {
   Dark=dark;
   using(var res=Assembly.GetExecutingAssembly().GetManifestResourceStream("PartsDesk.Theme"))
   using(var read=new StreamReader(res)) {
    var x=read.ReadToEnd();
    if(dark) {
     x=System.Text.RegularExpressions.Regex.Replace(x,@"#[0-9a-fA-F]{6}(?![0-9a-fA-F])",m=>Palette(m.Value));
    }
    var resources=(ResourceDictionary)XamlReader.Parse(x);
    var list=Application.Current.Resources.MergedDictionaries;
    list.Clear();list.Add(resources);
   }
  }
  void ResetPaint() {
   ink=C("#172B2D");muted=C("#536B6C");line=C("#DCE7E3");paper=C("#F3F7F4");leaf=C("#146052");amber=C("#815022");
   Background=paper;side.Background=C("#162F30");
  }
  void ToggleTheme() {
   SetTheme(!Dark);ResetPaint();ShowPage(page);Say(Dark?"已切换深色模式":"已切换浅色模式");
  }
  double PageInset {get{return compact?14:28;}}
  void Adapt() {
   var narrow=(ActualWidth>0&&ActualWidth<1120)||(ActualHeight>0&&ActualHeight<650);
   var shortNow=ActualHeight>0&&ActualHeight<505;
   if(compact==narrow&&shortWindow==shortNow)return;
   compact=narrow;shortWindow=shortNow;
   root.ColumnDefinitions[0].Width=new GridLength(compact?64:186);
   side.Padding=compact?new Thickness(8,15,8,9):new Thickness(14,18,14,12);
   ShowPage(page);
  }
  UIElement CommandBar() {
   var row=new DockPanel{LastChildFill=true,Margin=Gap(PageInset,0,PageInset,0),MinHeight=46};
   var theme=Btn(Dark?"浅色":"深色",ToggleTheme);theme.ToolTip="切换浅色或深色主题";theme.MinHeight=28;theme.Padding=new Thickness(9,4,9,4);
   var search=Btn(compact?"⌕  找料":"⌕   查找器件 / 盒位    Ctrl+K",OpenFinder);search.MinHeight=28;search.Padding=new Thickness(10,4,10,4);search.ToolTip="在任意页面查找库存";System.Windows.Automation.AutomationProperties.SetName(search,"全局搜索 Ctrl+K");
   var buttons=Row(search,theme);buttons.VerticalAlignment=VerticalAlignment.Center;
   Dock(row,buttons,System.Windows.Controls.Dock.Right);
   var label=Txt(demo?"工作区  /  演示数据":"工作区  /  本地预览",11,muted,true);
   row.Children.Add(label);
   return new Border{Background=C("#FFFFFF"),BorderBrush=line,BorderThickness=Gap(0,0,0,1),Child=row};
  }
  internal static bool FindMatches(Part p,string input) {
   var terms=(input??"").Split((char[])null,StringSplitOptions.RemoveEmptyEntries);
   var hay=string.Join(" ",p.Name,p.Value,p.ValueNorm,p.Package,p.Spec,p.Category,p.Box,p.Slot,p.Note);
   return terms.All(t=> hay.IndexOf(t,StringComparison.OrdinalIgnoreCase)>=0);
  }
  Action<Window,TextBox,DataGrid,Button> finderProbe;
  void OpenFinder(){
   var d=Dialog("全局找料",670,440);
   var query=new TextBox{MinHeight=42,ToolTip="输入器件型号、值、封装，或盒号与格号"};
   System.Windows.Automation.AutomationProperties.SetName(query,"跨页面查找器件和盒位");
   var shell=new DockPanel{Margin=new Thickness(15)};
   var title=Txt("跳到器件或盒位",20,ink,true);title.Margin=Gap(0,0,0,4);
   var tip=Txt("搜索型号、参数、封装或位置。↑ ↓ 选中，Enter 打开。",12,muted);tip.Margin=Gap(0,0,0,8);
   Dock(shell,title,System.Windows.Controls.Dock.Top);Dock(shell,tip,System.Windows.Controls.Dock.Top);Dock(shell,query,System.Windows.Controls.Dock.Top);
   var grid=Table("器件|Name|2*","值 / 型号|Value|1*","在手|Qty|78|strong","位置|Location|1*");
   System.Windows.Automation.AutomationProperties.SetName(grid,"器件搜索结果");
   var footer=Txt("",12,muted);var open=Btn("在库存中打开",delegate{if(grid.SelectedItem is StockRow)d.DialogResult=true;},true);
   var cancel=Btn("取消",delegate{d.Close();});cancel.IsCancel=true;
   var line=new DockPanel{Margin=Gap(0,8,0,0)};Dock(line,Row(open,cancel),System.Windows.Controls.Dock.Right);line.Children.Add(footer);Dock(shell,line,System.Windows.Controls.Dock.Bottom);
   var outBox=Card(grid,new Thickness(0));outBox.Margin=Gap(0,8,0,0);shell.Children.Add(outBox);
   var all=store.ListParts();
   Func<string,List<StockRow>> filter=s=>{
    return all.Where(p=>FindMatches(p,s)).OrderByDescending(p=>string.Equals(p.Value,s.Trim(),StringComparison.OrdinalIgnoreCase)||string.Equals(p.Name,s.Trim(),StringComparison.OrdinalIgnoreCase))
      .Take(80).Select(p=>new StockRow{Item=p}).ToList();
   };
   Action apply=delegate{var rows=filter(query.Text);grid.ItemsSource=rows;grid.SelectedIndex=rows.Count>0?0:-1;footer.Text=rows.Count==0?"没有符合条件的库存":rows.Count==80?"前 80 条，输入更多条件缩小范围":rows.Count+" 条";open.IsEnabled=rows.Count>0;};
   query.TextChanged+=delegate{apply();};apply();
   query.PreviewKeyDown+=delegate(object sender,KeyEventArgs e){
     if(e.Key==Key.Down||e.Key==Key.Up) { if(grid.Items.Count>0){grid.SelectedIndex=Math.Max(0,Math.Min(grid.Items.Count-1,grid.SelectedIndex+(e.Key==Key.Down?1:-1)));grid.ScrollIntoView(grid.SelectedItem);}e.Handled=true; }
     if(e.Key==Key.Enter&&grid.SelectedItem is StockRow){e.Handled=true;d.DialogResult=true;}
   };
   grid.PreviewKeyDown+=delegate(object sender,KeyEventArgs e){if(e.Key==Key.Enter&&grid.SelectedItem is StockRow){e.Handled=true;d.DialogResult=true;}};
   grid.MouseDoubleClick+=delegate{if(grid.SelectedItem is StockRow)d.DialogResult=true;};
   d.Content=shell;d.Loaded+=delegate{query.Focus();};
   if(finderProbe!=null)d.ContentRendered+=delegate{
    d.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle,new Action(delegate{finderProbe(d,query,grid,open);}));
   };
   if(d.ShowDialog()==true){
    var choice=(StockRow)grid.SelectedItem;
    stockScope="全部";stockQuery=query.Text;stockSelection=choice.Item.Id;ShowPage("stock");Say("已定位 "+choice.Name);
   }
  }
 }
}
