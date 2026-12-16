using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace Inventory {
 internal sealed partial class Desk {
  Tuple<string,string> selectedDrawer;
  TreeView locationTree;
  Dictionary<Tuple<string,string>,Button> drawerButtons;
  static bool HasLocation(Part p){
   return !String.IsNullOrWhiteSpace(p.Box)||!String.IsNullOrWhiteSpace(p.Slot);
  }
  static Tuple<string,string> LocKey(Part p){return Tuple.Create((p.Box??"").Trim(),(p.Slot??"").Trim());}
  static string BoxLabel(string box){return box.Length==0?"未设盒号":box;}
  static string LocLabel(Tuple<string,string> key){
   if(key.Item1.Length==0)return key.Item2.Length==0?"未记位置":key.Item2;
   return key.Item2.Length==0?key.Item1:key.Item1+"-"+key.Item2;
  }
  static string LocShort(Tuple<string,string> key) {
   var split=key.Item1.Split(new[]{'/','／','\\'},StringSplitOptions.RemoveEmptyEntries);
   var tail=split.Length==0?key.Item1:split[split.Length-1].Trim();
   return LocLabel(Tuple.Create(tail,key.Item2));
  }
  static List<IGrouping<Tuple<string,string>,Part>> Locations(IEnumerable<Part> list){
   return list.Where(HasLocation).GroupBy(LocKey).OrderBy(g=>g.Key.Item1.Length==0?1:0).ThenBy(g=>g.Key.Item1,StringComparer.OrdinalIgnoreCase)
    .ThenBy(g=>g.Key.Item2,StringComparer.OrdinalIgnoreCase).ToList();
  }
  void OpenDrawerStock(Tuple<string,string> key){
   stockLocation=key;stockQuery="";stockScope="全部";stockSelection=0;
   ShowPage("stock");Say("当前盒位  "+LocLabel(key));
  }
  UIElement LocationPanel(List<Part> parts,List<IGrouping<Tuple<string,string>,Part>> all,bool full){
   if(selectedDrawer==null||!all.Any(g=>g.Key.Equals(selectedDrawer)))selectedDrawer=all.Select(g=>g.Key).FirstOrDefault();
   drawerButtons=new Dictionary<Tuple<string,string>,Button>();
   var grid=Slots(full?1.0:1.02,full?2.8:2.4);
   var nav=new DockPanel();
   var destination=full?null:IconAction("arrow","打开存储位置",delegate{ShowPage("location");});
   if(destination!=null){destination.Width=23;destination.MinHeight=22;}
   Dock(nav,SectionTitle("存储位置",destination),System.Windows.Controls.Dock.Top);
   Dock(nav,GraphRule(),System.Windows.Controls.Dock.Top);
   var detail=new ContentControl();
   var tree=new TreeView{Background=Panel,BorderThickness=new Thickness(0),Foreground=ink,Margin=Gap(5,4,4,3)};
   tree.Resources[SystemColors.HighlightBrushKey]=Graph("#46321E","#FCE8C4");
   tree.Resources[SystemColors.HighlightTextBrushKey]=Accent;
   tree.Resources[SystemColors.InactiveSelectionHighlightBrushKey]=Graph("#382B20","#FDF0D7");
   tree.Resources[SystemColors.InactiveSelectionHighlightTextBrushKey]=Accent;
   System.Windows.Automation.AutomationProperties.SetName(tree,"按真实盒号和格号排列的库存位置");
   locationTree=tree;
   var rootBox=new TreeViewItem{Header=GlyphLabel("box","本地库存",ink,11.5,true),IsExpanded=true};
   tree.Items.Add(rootBox);
   var nodeMap=new Dictionary<Tuple<string,string>,TreeViewItem>();
   var folderNodes=new Dictionary<string,TreeViewItem>(StringComparer.Ordinal);
   Action populate=null;
   Action<Tuple<string,string>> set=key=>{
    if(key==null)return;
    bool change=!key.Equals(selectedDrawer);
    selectedDrawer=key;
    TreeViewItem node;if(nodeMap.TryGetValue(key,out node)){
     var parent=node.Parent as TreeViewItem;
     for(var folder=parent;folder!=null;folder=folder.Parent as TreeViewItem)folder.IsExpanded=true;
     if(!node.IsSelected)node.IsSelected=true;
    }
    if(change||detail.Content==null)populate();
   };
   var boxes=all.GroupBy(g=>g.Key.Item1).ToList();
   foreach(var box in boxes){
    var first=box.First().Key;
    var path=BoxLabel(box.Key).Split(new[]{'/','／','\\'},StringSplitOptions.RemoveEmptyEntries).Select(x=>x.Trim()).Where(x=>x.Length>0).ToArray();
    if(path.Length==0)path=new[]{BoxLabel(box.Key)};
    TreeViewItem groupItem=rootBox;
    string prefix="";
    foreach(string segment in path) {
     prefix+=segment.Length+":"+segment;
     TreeViewItem node;
     if(!folderNodes.TryGetValue(prefix,out node)) {
       node=new TreeViewItem{Header=GlyphLabel("folder",segment,Accent,11.5,true)};
       folderNodes[prefix]=node;groupItem.Items.Add(node);
     }
     if(selectedDrawer!=null&&selectedDrawer.Item1==box.Key)node.IsExpanded=true;
     groupItem=node;
    }
    var destinationNode=groupItem;
    destinationNode.Selected+=delegate(object sender,RoutedEventArgs e){if(e.OriginalSource==destinationNode)set(first);};
    foreach(var slot in box){
     var key=slot.Key;var leaf=new TreeViewItem{Header=GlyphLabel("tag",key.Item2.Length==0?"无具体格号":key.Item2,ink,11),ToolTip=LocLabel(key)+" · "+slot.Count()+" 条库存"};
     leaf.Selected+=delegate(object sender,RoutedEventArgs e){if(e.OriginalSource==leaf)set(key);};nodeMap[key]=leaf;groupItem.Items.Add(leaf);
    }
   }
   var missing=parts.Count(p=>!HasLocation(p));
   if(missing>0)rootBox.Items.Add(new TreeViewItem{Header=Txt("未记位置  "+missing,11,muted),Focusable=false});
   nav.Children.Add(tree);
   var left=Card(nav,new Thickness(0));left.Margin=Gap(0,0,9,0);Column(grid,left,0);Column(grid,detail,1);
   populate=delegate{
    drawerButtons.Clear();
    if(selectedDrawer==null){
     var blank=new StackPanel{Margin=new Thickness(12),VerticalAlignment=VerticalAlignment.Center};
     blank.Children.Add(Txt("还没有盒位",16,ink,true));
     blank.Children.Add(Txt("给库存记录填写盒号或格号，它会自动出现在这里。",11,muted));
     var b=GAction("打开库存","stock",delegate{ClearLocationFilter();stockQuery="";stockScope="全部";ShowPage("stock");});
     b.HorizontalAlignment=HorizontalAlignment.Left;b.Margin=Gap(0,8,0,0);blank.Children.Add(b);detail.Content=Card(blank,new Thickness(0));return;
    }
    var key=selectedDrawer;
    var slots=all.Where(g=>g.Key.Item1==key.Item1).ToList();
    var records=slots.First(g=>g.Key.Equals(key)).ToList();
    var shell=new DockPanel();
    Dock(shell,SectionTitle("位置详情： "+BoxLabel(key.Item1)),System.Windows.Controls.Dock.Top);
    Dock(shell,GraphRule(),System.Windows.Controls.Dock.Top);
    var content=Slots(1.48,1);
    content.Margin=Gap(8,6,8,8);
    var casework=new DockPanel{Margin=Gap(0,0,8,0)};
    var frameTitle=OneLine(BoxLabel(key.Item1)+"   /   已记录 "+slots.Count+" 个盒位",9.5,muted,true);
    frameTitle.Margin=Gap(7,4,7,4);
    Dock(casework,frameTitle,System.Windows.Controls.Dock.Top);
    var schematic=Txt("盒格示意  ·  只标出已登记的位置",9.3,muted);
    schematic.Margin=Gap(7,4,5,5);Dock(casework,schematic,System.Windows.Controls.Dock.Bottom);
    int columns=full&&dashboardWide?4:3;
    var drawers=new UniformGrid{Columns=columns,VerticalAlignment=VerticalAlignment.Top,Margin=Gap(5,0,3,1)};
    foreach(var position in slots){
     var bin=position.Key;bool active=key.Equals(bin);
     var drawer=Btn(LocShort(bin),delegate{set(bin);});var tag=OneLine(LocShort(bin),11.5,active?Accent:ink,true);
     tag.HorizontalAlignment=HorizontalAlignment.Center;
     var slotStyle=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
     var tagface=new Border{Child=tag,Padding=Gap(6,2,6,2),CornerRadius=new CornerRadius(3),BorderThickness=new Thickness(1),BorderBrush=active?Graph("#987139","#E6B56D"):line,Background=active?Graph("#211A12","#FCF7EB"):Recess,HorizontalAlignment=HorizontalAlignment.Center};
     slotStyle.Children.Add(tagface);slotStyle.Children.Add(new Border{Width=24,Height=3,CornerRadius=new CornerRadius(2),
       Background=active?Accent:muted,Opacity=active?.9:.45,Margin=Gap(0,4,0,0),HorizontalAlignment=HorizontalAlignment.Center});
     drawer.Content=slotStyle;drawer.Background=CabinetPaint(active);
     drawer.BorderBrush=active?Accent:Graph("#38485B","#CED7E5");drawer.ToolTip=LocLabel(bin)+" · "+position.Count()+" 条库存";
     drawer.MinHeight=full?59:48;drawer.Padding=new Thickness(3);drawer.Margin=Gap(1,1,4,4);
     System.Windows.Automation.AutomationProperties.SetName(drawer,"选择盒位 "+LocLabel(bin));
     drawerButtons[bin]=drawer;drawers.Children.Add(drawer);
    }
    for(int pad=slots.Count;pad<columns*2;pad++){
     var decoration=new Border{Background=CabinetPaint(false),Opacity=.42,BorderBrush=line,BorderThickness=new Thickness(1),
       CornerRadius=new CornerRadius(5),Height=full?59:48,Margin=Gap(1,1,4,4),IsHitTestVisible=false};
     decoration.Child=new Border{Height=3,Width=24,CornerRadius=new CornerRadius(2),Background=muted,
       VerticalAlignment=VerticalAlignment.Bottom,HorizontalAlignment=HorizontalAlignment.Center,Margin=Gap(0,0,0,8),Opacity=.55};
     drawers.Children.Add(decoration);
    }
    casework.Children.Add(new ScrollViewer{Content=drawers,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
    Column(content,new Border{Child=casework,Background=Recess,BorderBrush=line,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(6)},0);
    var notes=new DockPanel{Margin=Gap(0,0,1,0),VerticalAlignment=full?VerticalAlignment.Top:VerticalAlignment.Stretch};
    var dest=GAction("查看盒位","arrow",delegate{OpenDrawerStock(key);});
    dashboardViewBox=dest;dest.MinHeight=27;dest.Padding=Gap(4,2,4,2);dest.Margin=Gap(0,4,0,0);
    Dock(notes,dest,System.Windows.Controls.Dock.Bottom);
    var info=new StackPanel();
    info.Children.Add(OneLine(LocShort(key),18,ink,true));
    var path=Txt(LocLabel(key),10,muted);path.ToolTip=LocLabel(key);info.Children.Add(path);
    var count=OneLine("库存 "+records.Select(x=>x.CatalogId).Distinct().Count()+" 种 · 精确 "+PieceCount(records)+" 件",10.7,muted);count.Margin=Gap(0,4,0,3);info.Children.Add(count);
    var start=OneLine("主要存放",9.6,Cyan,true);start.Margin=Gap(0,6,0,0);info.Children.Add(start);
    var specimen=records.Take(full?6:3).ToArray();
    foreach(var p in specimen){
     var t=OneLine(p.Name,10.3,ink);t.Margin=Gap(0,4,0,0);info.Children.Add(t);
    }
    if(records.Count>specimen.Length){var more=OneLine("另有 "+(records.Count-specimen.Length)+" 条库存",10,muted);more.Margin=Gap(0,4,0,0);info.Children.Add(more);}
    notes.Children.Add(new ScrollViewer{Content=info,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});Column(content,notes,1);
    shell.Children.Add(content);detail.Content=Card(shell,new Thickness(0));
   };
   if(selectedDrawer!=null)set(selectedDrawer);else populate();
   return grid;
  }
  Brush CabinetPaint(bool active) {
   Color top=((SolidColorBrush)(active?Graph("#604622","#F8E3BA"):Graph("#303B4B","#F4F6FA"))).Color;
   Color bottom=((SolidColorBrush)(active?Graph("#3A2A1C","#EBC988"):Graph("#202936","#E3E9F2"))).Color;
   return new LinearGradientBrush(top,bottom,new Point(0,0),new Point(0,1));
  }
  void DrawLocationPage(){
   var active=store.ListParts();var all=Locations(active);
   var work=Work("仓位导航","存储位置","点击左侧盒号或示意格，可查看对应库存。示意图使用真实盒号和格号，不代表实体容量。",
    GAction("查找元件","search",OpenFinder));
   work.Children.Add(LocationPanel(active,all,true));
  }
 }
}
