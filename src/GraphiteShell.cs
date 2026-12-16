using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shell;
using PathShape = System.Windows.Shapes.Path;

namespace Inventory {
 internal sealed partial class Desk {
  readonly Stack<string> earlier=new Stack<string>(), later=new Stack<string>();

  Brush Graph(string dark,string light) { return C(Dark?dark:light); }
  Brush Accent {get{return Graph("#FFB64C","#A65F15");}}
  Brush Cyan {get{return Graph("#65C8E8","#157295");}}
  Brush Danger {get{return C("#9C393A");}}
  Brush Good {get{return C("#146052");}}
  Brush Panel {get{return C("#FFFFFF");}}
  Brush Recess {get{return Graph("#141820","#F2F4FA");}}
  Brush HeaderFill {get{return Graph("#1C222C","#EDF0F6");}}
  static readonly Dictionary<string,string> Marks=new Dictionary<string,string>(StringComparer.Ordinal){
   {"brand","M5,5 H19 V19 H5 Z M8,8 H16 V16 H8 Z M8,1 V5 M12,1 V5 M16,1 V5 M8,19 V23 M12,19 V23 M16,19 V23 M1,8 H5 M1,12 H5 M1,16 H5 M19,8 H23 M19,12 H23 M19,16 H23"},
   {"home","M3,11 L12,4 21,11 M5,10 V20 H19 V10 M10,20 V14 H14 V20"},
   {"stock","M5,8 H19 L21,13 V20 H3 V13 Z M8,8 V6 Q12,1 16,6 V8 M8,13 H16 M9,17 H15"},
   {"doc","M6,3 H15 L20,8 V21 H6 Z M15,3 V8 H20 M9,12 H17 M9,16 H17"},
   {"in","M12,16 V3 M7,8 L12,3 17,8 M4,14 V21 H20 V14"},
   {"box","M12,3 L21,8 12,13 3,8 Z M3,8 V17 L12,22 21,17 V8 M12,13 V22"},
   {"layers","M12,3 L21,8 12,13 3,8 Z M3,12 L12,17 21,12 M3,16 L12,21 21,16"},
   {"clock","M12,3 A9,9 0 1 1 11.99,3 Z M12,6 V12 L16,14"},
   {"db","M4,6 A8,3 0 1 1 20,6 A8,3 0 1 1 4,6 Z M4,6 V17 A8,3 0 0 0 20,17 V6 M4,11 A8,3 0 0 0 20,11"},
   {"search","M10,4 A6,6 0 1 1 9.99,4 Z M14.5,14.5 L20,20"},
   {"warn","M12,3 L22,20 H2 Z M12,9 V14 M12,16.5 V17.5"},
   {"folder","M3,5 H9 L12,8 H21 V20 H3 Z"},
   {"arrow","M4,12 H20 M14,6 L20,12 14,18"},
   {"back","M20,12 H4 M10,6 L4,12 10,18"},
   {"plus","M12,4 V20 M4,12 H20"},
   {"sun","M12,7 A5,5 0 1 1 11.99,7 Z M12,1 V4 M12,20 V23 M1,12 H4 M20,12 H23 M4,4 L6,6 M18,18 L20,20 M4,20 L6,18 M18,6 L20,4"},
   {"moon","M15,3 A9,9 0 1 0 21,15 A7,7 0 0 1 15,3 Z"},
   {"min","M6,13 H18"},
   {"max","M6,6 H18 V18 H6 Z"},
   {"restore","M8,6 H18 V16 M6,8 H16 V18 H6 Z"},
   {"close","M6,6 L18,18 M18,6 L6,18"},
   {"dots","M6,12 H7 M11.5,12 H12.5 M17,12 H18"},
   {"help","M12,3 A9,9 0 1 1 11.99,3 Z M9,9 A3,3 0 1 1 12,12 V14 M12,16.5 V17.5"},
   {"tag","M3,4 H13 L21,12 12,21 3,12 Z M7,8 H8"},
   {"check","M5,12 L10,17 20,7"},
   {"down","M12,3 V21 M7,16 L12,21 17,16"},
  };
  FrameworkElement Mark(string key,Brush color,double size=18) {
   var shape=new PathShape{Data=Geometry.Parse(Marks[key]),Stroke=color,Stretch=Stretch.Uniform,StrokeThickness=1.55,
    StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,StrokeLineJoin=PenLineJoin.Round,
    Width=size-3,Height=size-3,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,IsHitTestVisible=false};
   return new Grid{Width=size,Height=size,Children={shape}};
  }
  FrameworkElement GlyphLabel(string icon,string title,Brush color,double font=13,bool bold=false) {
   var row=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
   row.Children.Add(Mark(icon,color,18));
   if(!String.IsNullOrWhiteSpace(title)) {
    var t=Txt(title,font,color,bold);t.Margin=Gap(8,0,0,0);t.TextWrapping=TextWrapping.NoWrap;row.Children.Add(t);
   }
   return row;
  }
  Button GAction(string title,string icon,Action action,int kind=0) {
   var b=Btn(title,action);Brush color=kind==1?Accent:kind==2?Cyan:ink;
   b.Content=GlyphLabel(icon,title,color,12.5,true);
   b.Background=kind==1?Graph("#332719","#FFF2DC"):Panel;
   b.BorderBrush=kind==1?Graph("#975E2B","#E2B779"):kind==2?Graph("#38586A","#99C5D5"):line;
   b.HorizontalContentAlignment=HorizontalAlignment.Center;b.Padding=Gap(11,5,11,5);b.MinHeight=34;
   System.Windows.Automation.AutomationProperties.SetName(b,title);return b;
  }
  Button IconAction(string icon,string label,Action run) {
   var b=Btn(label,run);b.Content=Mark(icon,muted,18);b.ToolTip=label;b.Padding=Gap(0,0,0,0);
   b.Width=33;b.MinHeight=31;b.Background=Brushes.Transparent;b.BorderBrush=Brushes.Transparent;
   System.Windows.Automation.AutomationProperties.SetName(b,label);return b;
  }
  void RememberPage(string id,bool remember) {
   if(remember&&id!=page){earlier.Push(page);later.Clear();}
   page=id;
  }
  void Travel(bool ahead) {
   var source=ahead?later:earlier;var dest=ahead?earlier:later;
   if(source.Count==0)return;
   string next=source.Pop();dest.Push(page);ShowPage(next,false);
  }
  UIElement GraphiteBar() {
   var tools=new DockPanel{Margin=Gap(PageInset,0,9,0),MinHeight=47,LastChildFill=true};
   StackPanel group=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
   var back=IconAction("back","上一页",delegate{Travel(false);});back.IsEnabled=earlier.Count>0;
   var next=IconAction("arrow","下一页",delegate{Travel(true);});next.IsEnabled=later.Count>0;
   if(!compact){
    foreach(var b in new[]{back,next}){WindowChrome.SetIsHitTestVisibleInChrome(b,true);group.Children.Add(b);}
    group.Margin=Gap(0,0,9,0);Dock(tools,group,System.Windows.Controls.Dock.Left);
   }
   var theme=IconAction(Dark?"sun":"moon",Dark?"切换浅色":"切换深色",ToggleTheme);
   var min=IconAction("min","最小化",delegate{WindowState=WindowState.Minimized;});
   var max=IconAction(WindowState==WindowState.Maximized?"restore":"max","最大化或还原",delegate{WindowState=WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized;});
   var close=IconAction("close","关闭窗口",Close);
   close.MouseEnter+=delegate{close.Background=Graph("#5B292F","#F9DDE1");};
   close.MouseLeave+=delegate{close.Background=Brushes.Transparent;};
   var system=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
   var label=Txt(demo?"演示数据":"本地库存",11,muted,true);
   label.Margin=Gap(4,0,10,0);if(!shortWindow)system.Children.Add(label);
   system.Children.Add(theme);
   system.Children.Add(new Border{Width=1,Height=19,Margin=Gap(5,0,5,0),Background=line});
   foreach(var b in new[]{min,max,close}) system.Children.Add(b);
   foreach(var b in new[]{theme,min,max,close})WindowChrome.SetIsHitTestVisibleInChrome(b,true);
   Dock(tools,system,System.Windows.Controls.Dock.Right);
   var search=Btn("",OpenFinder);
   var prompt=compact?"搜索器件、型号或盒位   Ctrl+K":"搜索元器件、型号、C 编号、位置    （Ctrl+K）";
   search.Content=GlyphLabel("search",prompt,muted,13);search.Background=HeaderFill;
   search.HorizontalContentAlignment=HorizontalAlignment.Left;search.HorizontalAlignment=HorizontalAlignment.Stretch;
   search.VerticalAlignment=VerticalAlignment.Center;search.MinHeight=32;search.Padding=Gap(9,4,8,4);
   search.MaxWidth=662;search.Margin=Gap(0,0,12,0);search.ToolTip="在任意页面查找库存";
   WindowChrome.SetIsHitTestVisibleInChrome(search,true);
   System.Windows.Automation.AutomationProperties.SetName(search,"全局搜索 Ctrl+K");
   var center=new DockPanel{LastChildFill=false};Dock(center,search,System.Windows.Controls.Dock.Top);
   center.VerticalAlignment=VerticalAlignment.Center;tools.Children.Add(center);
   return new Border{Background=Graph("#11151D","#F7F8FC"),Child=tools,BorderBrush=line,BorderThickness=Gap(0,0,0,1)};
  }
  void DrawGraphiteNav() {
   var nav=new DockPanel();
   var nodes=new StackPanel();
   var brand=new StackPanel();
   var badge=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
   badge.Children.Add(Mark("brand",Accent,compact?22:27));
   if(!compact){var title=OneLine("PartDesk",22,ink,true);title.Margin=Gap(7,0,0,0);badge.Children.Add(title);}
   brand.Children.Add(badge);
   if(!compact){var sub=Txt("元器件仓库管理",11,muted);sub.Margin=Gap(34,1,0,0);brand.Children.Add(sub);}
   else brand.HorizontalAlignment=HorizontalAlignment.Center;
   brand.Margin=Gap(compact?0:10,2,0,compact?18:23);
   nodes.Children.Add(brand);
   var defs=new[]{
    new[]{"workbench","工作台","home","Ctrl+0"},new[]{"stock","元器件库存","stock","Ctrl+1"},
    new[]{"bom","BOM 对账","doc","Ctrl+2"},new[]{"bulk","批量入库","in",""},
    new[]{"location","存储位置","box","Ctrl+4"},new[]{"history","库存流水","clock","Ctrl+5"},
    new[]{"data","数据管理","db","Ctrl+3"}
   };
   foreach(var item in defs){
    string id=item[0];bool active=id==page;
    var b=Btn(item[1],delegate{if(id=="bulk"){Bulk();}else if(id=="stock"){ClearLocationFilter();stockQuery="";stockScope="全部";ShowPage("stock");}else ShowPage(id);});
    b.Style=(Style)FindResource(active?"NavOn":"Nav");b.Content=GlyphLabel(item[2],compact?"":item[1],active?Accent:ink,13.5,active);
    b.MinHeight=compact?39:37;b.Margin=Gap(0,0,0,3);b.Padding=Gap(compact?0:10,3,compact?0:8,3);
    b.HorizontalContentAlignment=compact?HorizontalAlignment.Center:HorizontalAlignment.Left;
    b.ToolTip=item[1]+(item[3].Length==0?"":"  ·  "+item[3]);
    System.Windows.Automation.AutomationProperties.SetName(b,item[1]);
    nodes.Children.Add(b);
   }
   Dock(nav,nodes,System.Windows.Controls.Dock.Top);
   if(!shortWindow){
    var bottom=new StackPanel();
    var help=Btn("帮助与快捷键",ShowHelp);
    help.Style=(Style)FindResource("Nav");help.Content=GlyphLabel("help",compact?"":"帮助与快捷键",muted,12);
    help.ToolTip="帮助与快捷键";help.HorizontalContentAlignment=compact?HorizontalAlignment.Center:HorizontalAlignment.Left;
    help.Padding=Gap(compact?0:10,3,0,3);help.MinHeight=31;
    bottom.Children.Add(help);
    if(!compact){var note=Txt(demo?"演示环境  /  本地运行":"离线库存  /  本地运行",10,muted);note.Margin=Gap(10,7,0,4);bottom.Children.Add(note);}
    Dock(nav,bottom,System.Windows.Controls.Dock.Bottom);
   }
   nav.Children.Add(new Border());
   side.Child=nav;
  }
  void ShowHelp() {
   MessageBox.Show(this,"Ctrl+0  工作台\nCtrl+1  库存　Ctrl+2  BOM　Ctrl+3  数据管理\nCtrl+4  存储位置　Ctrl+5  领料流水\nCtrl+K  全局找料　Ctrl+F  当前库存搜索\nCtrl+N  新增器件　Enter  打开选中记录\n\n正式库和演示库独立，库存流水保留在本机。可在「数据管理」备份或恢复拾件快照。"+LicenseInfo.AboutText,"拾件 · 快捷键与关于",MessageBoxButton.OK,MessageBoxImage.Information);
  }
 }
}
