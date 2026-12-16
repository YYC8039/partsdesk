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
  bool compact, shortWindow, dashboardWide;
  static readonly Dictionary<string,string> Map=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase) {
   {"#172B2D","#EEF1F6"},
   {"#536B6C","#AEB7C8"},
   {"#DCE7E3","#2B3340"},
   {"#F3F7F4","#11151D"},
   {"#FFFFFF","#181E27"},
   {"#146052","#67DEAA"},
   {"#815022","#F7BF75"},
   {"#EAF2EE","#202734"},
   {"#163335","#171C25"},
   {"#162F30","#151A23"},
   {"#294B47","#3B2B1B"},
   {"#42675F","#664726"},
   {"#DDEDE6","#293748"},
   {"#123E36","#F1F4FC"},
   {"#CFDEDA","#394353"},
   {"#ECF1EF","#252D3A"},
   {"#45605C","#AFB8CA"},
   {"#E8F3EC","#213343"},
   {"#9C393A","#FF8B92"},
   {"#C5D9D6","#DBE2EF"},
   {"#E0F9ED","#FFBE60"},
   {"#13644F","#F5AA42"},
   {"#FAFDFB","#1B222D"},
   {"#E1F3E9","#203A35"},
   {"#815922","#EFC078"},
   {"#F7F2E8","#393022"},
   {"#FCEDEA","#3D2831"},
   {"#F5F8F6","#1C2531"},
   {"#DBEFE7","#223A34"},
   {"#F5FAF7","#202937"},
   {"#E7EEEA","#344154"},
   {"#299581","#FFB64C"},
   {"#258572","#D99D52"},
   {"#A7DBBC","#FFC062"},
   {"#E1EEF5","#243444"},
   {"#2591A7","#65C8E8"},
   {"#D8E0EA","#405069"},
   {"#F9FAFC","#121822"},
   {"#DFE6F0","#252C39"},
   {"#A65F15","#FFB64C"},
   {"#FDF9EF","#1A1C22"}
  };
  static readonly Dictionary<string,string> LightMap=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase) {
   {"#172B2D","#182536"},
   {"#536B6C","#596A82"},
   {"#DCE7E3","#DCE3EE"},
   {"#F3F7F4","#F3F5F9"},
   {"#EAF2EE","#EDF1F7"},
   {"#163335","#EAF0F8"},
   {"#162F30","#EAF0F8"},
   {"#294B47","#F9E9CA"},
   {"#42675F","#E9C791"},
   {"#DDEDE6","#E0EAF8"},
   {"#123E36","#132638"},
   {"#CFDEDA","#CDD6E4"},
   {"#ECF1EF","#EAF0F7"},
   {"#45605C","#52647B"},
   {"#E8F3EC","#EAF2F9"},
   {"#DBEFE7","#E8F4ED"},
   {"#E1EEF5","#EAF2FB"},
   {"#258572","#9B6828"},
   {"#299581","#9B6828"},
   {"#F5F8F6","#F2F5FA"},
   {"#F5FAF7","#F3F6FC"},
   {"#F9FAFC","#F8FAFD"},
   {"#D8E0EA","#CBD5E2"},
   {"#DFE6F0","#E9EFF7"}
  };
  static string Palette(string hex) {
   string value;
   return (Dark?Map:LightMap).TryGetValue(hex,out value)?value:hex;
  }
  internal static void SetTheme(bool dark) {
   Dark=dark;
   using(var res=Assembly.GetExecutingAssembly().GetManifestResourceStream("PartsDesk.Theme"))
   using(var read=new StreamReader(res)) {
    var x=read.ReadToEnd();
    x=System.Text.RegularExpressions.Regex.Replace(x,@"#[0-9a-fA-F]{6}(?![0-9a-fA-F])",m=>Palette(m.Value));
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
  double PageInset {get{return compact?12:18;}}
  void Adapt() {
   var narrow=(ActualWidth>0&&ActualWidth<1120)||(ActualHeight>0&&ActualHeight<645);
   var wideNow=ActualWidth>=1190&&ActualHeight>=700;
   var shortNow=ActualHeight>0&&ActualHeight<505;
   if(compact==narrow&&shortWindow==shortNow&&dashboardWide==wideNow)return;
   compact=narrow;shortWindow=shortNow;dashboardWide=wideNow;
   root.ColumnDefinitions[0].Width=new GridLength(compact?57:198);
   side.Padding=compact?new Thickness(5,11,5,8):new Thickness(9,11,9,10);
   ShowPage(page);
  }
  internal static bool FindMatches(Part p,string input) {
   var terms=(input??"").Split((char[])null,StringSplitOptions.RemoveEmptyEntries);
   var hay=string.Join(" ",p.Name,p.Value,p.ValueNorm,p.Package,p.Spec,p.Category,p.Box,p.Slot,LocLabel(LocKey(p)),p.Id.ToString(CultureInfo.InvariantCulture),p.Note);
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
    ClearLocationFilter();stockScope="全部";stockQuery=query.Text;stockSelection=choice.Item.Id;ShowPage("stock");Say("已定位 "+choice.Name);
   }
  }
 }
}
