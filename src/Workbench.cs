using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;

namespace Inventory {
 internal sealed partial class Desk {
  string dashboardCategory="";
  DataGrid dashboardTable,stockViewTable;
  Button dashboardBomAction,dashboardBulkAction,dashboardViewBox;
  ComboBox dashboardFilter;
  int dashboardRingSum;
  bool dashboardContainsRail, dashboardContainsLocation;
  Tuple<string,string> stockLocation;
  void ClearLocationFilter(){stockLocation=null;}
  static string CountOf(long value){return value.ToString("N0",CultureInfo.CurrentCulture);}
  static string DisplayCat(Part part){
   string c=(part.Category??"").Trim();
   if(c.Length==0)return "未分类";
   if(c=="控制器"||c=="芯片"||string.Equals(c,"IC",StringComparison.OrdinalIgnoreCase))return "IC / 芯片";
   if(c.IndexOf("mos",StringComparison.OrdinalIgnoreCase)>=0)return "MOS / 三极管";
   return c;
  }
  static decimal ExactPieces(IEnumerable<Part> source) {
   return source.Where(x=>x.QtyMode=="exact").Sum(x=>(decimal)Math.Max(x.QtyExact??0,0));
  }
  static string PieceCount(IEnumerable<Part> source){return ExactPieces(source).ToString("N0",CultureInfo.CurrentCulture);}
  TextBlock OneLine(string value,double size,Brush tone,bool strong=false) {
   var t=Txt(value,size,tone,strong);t.TextWrapping=TextWrapping.NoWrap;t.TextTrimming=TextTrimming.CharacterEllipsis;t.ToolTip=value;return t;
  }
  Border GraphRule() {return new Border{Background=line,Height=1,SnapsToDevicePixels=true};}
  UIElement SectionTitle(string title,UIElement right=null,string hint=null) {
   var bar=new DockPanel{Margin=Gap(10,7,10,6),MinHeight=20};
   if(right!=null)Dock(bar,right,System.Windows.Controls.Dock.Right);
   var text=OneLine(title,15,ink,true);text.Margin=Gap(0,0,8,0);bar.Children.Add(text);
   if(hint!=null)text.ToolTip=hint;
   return bar;
  }
  Grid Slots(params double[] widths) {
   var g=new Grid();
   foreach(var w in widths)g.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(w,GridUnitType.Star)});
   return g;
  }
  static void Column(Grid g,UIElement element,int index){Grid.SetColumn(element,index);g.Children.Add(element);}
  static void LineOf(Grid g,UIElement element,int index){Grid.SetRow(element,index);g.Children.Add(element);}
  void DrawWorkbench(){
   var parts=store.ListParts();
   var located=Locations(parts);
   int kinds=parts.Select(x=>x.CatalogId).Distinct().Count();
   var work=new DockPanel{Margin=Gap(PageInset,shortWindow?6:12,PageInset,shortWindow?5:9)};
   canvas.Children.Add(work);
   dashboardContainsRail=dashboardWide;dashboardContainsLocation=dashboardWide;
   dashboardRingSum=0;dashboardViewBox=null;
   var top=new DockPanel{Margin=Gap(0,0,0,shortWindow?6:10)};
   dashboardBulkAction=GAction("快速入库","plus",Bulk,1);
   var goBom=GAction(compact?"BOM":"导入 BOM","in",delegate{ShowPage("bom");},2);
   var find=GAction("查找元件","search",OpenFinder);
   var sideStats=GAction("统计","layers",delegate{ShowStatistics();});
   var actions=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
   foreach(var b in (dashboardWide?new[]{dashboardBulkAction,goBom,find}:new[]{dashboardBulkAction,goBom,sideStats})){
    b.Margin=Gap(7,0,0,0);actions.Children.Add(b);
   }
   Dock(top,actions,System.Windows.Controls.Dock.Right);
   var title=new StackPanel();
   title.Children.Add(OneLine("库存工作台",shortWindow?21:24,ink,true));
   if(!shortWindow) {
    var intro=OneLine("在库 "+CountOf(kinds)+" 种   ·   精确库存 "+PieceCount(parts)+" 件"+(demo?"   ·   演示数据":""),12,muted,true);
    intro.Margin=Gap(0,3,0,0);title.Children.Add(intro);
   }
   top.Children.Add(title);
   Dock(work,top,System.Windows.Controls.Dock.Top);
   if(!shortWindow) {
    var stat=Slots(1.02,1.09,1.0,1,1);
    var tiles=new[]{
     Metric("元器件种类",CountOf(kinds),"同物料跨盒不重复","box",Cyan),
     Metric("精确库存",PieceCount(parts),"不含估算","layers",Good),
     Metric("盒位预警",CountOf(parts.Count(IsLow)),"逐盒精确数量 ≤ 5","warn",Accent),
     Metric("已记录盒位",CountOf(located.Count),"已使用","tag",Accent),
     Metric("待盘点",CountOf(parts.Count(IsStale)),"未确认或过期","clock",Cyan)
    };
    for(int i=0;i<tiles.Length;i++){tiles[i].Margin=Gap(0,0,i==tiles.Length-1?0:10,0);Column(stat,tiles[i],i);}
    stat.Margin=Gap(0,0,0,11);Dock(work,stat,System.Windows.Controls.Dock.Top);
   }
   var stock=DashboardStock(parts);
   if(!dashboardWide){work.Children.Add(stock);return;}
   var body=Slots(2.02,1);work.Children.Add(body);
   var main=new Grid{Margin=Gap(0,0,12,0)};
   main.RowDefinitions.Add(new RowDefinition{Height=new GridLength(1.24,GridUnitType.Star)});
   main.RowDefinitions.Add(new RowDefinition{Height=new GridLength(10)});
   main.RowDefinitions.Add(new RowDefinition{Height=new GridLength(1,GridUnitType.Star)});
   LineOf(main,stock,0);LineOf(main,LocationPanel(parts,located,false),2);
   Column(body,main,0);
   var rail=new Grid();rail.RowDefinitions.Add(new RowDefinition{Height=new GridLength(1.06,GridUnitType.Star)});
   rail.RowDefinitions.Add(new RowDefinition{Height=new GridLength(9)});
   rail.RowDefinitions.Add(new RowDefinition{Height=new GridLength(1,GridUnitType.Star)});
   rail.RowDefinitions.Add(new RowDefinition{Height=new GridLength(9)});
   rail.RowDefinitions.Add(new RowDefinition{Height=new GridLength(.89,GridUnitType.Star)});
   LineOf(rail,CategoryPanel(parts),0);LineOf(rail,BomDashboard(parts),2);LineOf(rail,MovementFeed(false),4);Column(body,rail,1);
  }
  Border Metric(string name,string num,string hint,string icon,Brush accent) {
   var content=new DockPanel{Margin=Gap(10,7,8,7),MinHeight=53};
   var iconBox=new Border{Child=Mark(icon,accent,26),Background=Recess,CornerRadius=new CornerRadius(7),Width=37,Height=39,
      VerticalAlignment=VerticalAlignment.Center,Margin=Gap(1,0,8,0)};
   Dock(content,iconBox,System.Windows.Controls.Dock.Left);
   var s=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
   s.Children.Add(OneLine(name,11.5,muted,true));
   var digits=OneLine(num,shortWindow?18:23,ink,true);digits.Margin=Gap(0,2,0,0);digits.ToolTip=num+" · "+hint;s.Children.Add(digits);
   if(!compact)s.Children.Add(OneLine(hint,9.5,muted));
   content.Children.Add(s);
   return Card(content,new Thickness(0));
  }
  Brush CatPaint(string name){
   if(name=="电阻")return C("#408DF1");if(name=="电容")return C("#63BAEA");if(name=="IC / 芯片")return C("#5BD898");
   if(name=="二极管"||name=="LED")return C("#78C89C");if(name=="MOS / 三极管")return C("#EAC16B");
   if(name=="连接器")return C("#A78BF5");if(name=="电感")return C("#EA9D5A");
   return Graph("#A2AEC4","#7B879D");
  }
  sealed class DeskPart {
   public Part Item;
   public string Name{get{return Item.Name;}}
   public string SpecLine{get{return string.Join("  ",new[]{Item.Value,Item.Spec,Item.VoltageMax.HasValue?Item.VoltageMax.Value+"V":""}.Where(x=>!String.IsNullOrWhiteSpace(x)));}}
   public string Pkg{get{return String.IsNullOrWhiteSpace(Item.Package)?"—":Item.Package;}}
   public string Qty{get{return Quantity(Item);}}
   public string Cat{get{return DisplayCat(Item);}}
   public string Spot{get{return HasLocation(Item)?LocShort(LocKey(Item)):"—";}}
   public string FullSpot{get{return HasLocation(Item)?LocLabel(LocKey(Item)):"未记位置";}}
   public string Condition{get{return IsStale(Item)?"待盘点":IsLow(Item)?"低库存":Item.QtyMode=="exact"?"—":Item.QtyMode=="approx"?"估算":"仅记有";}}
   public string QtySignal{get{return Item.QtyMode=="exact"?(Item.QtyExact.GetValueOrDefault()==0?"empty":IsLow(Item)?"low":"exact"):"uncertain";}}
  }
  sealed class GraphValue : IValueConverter {
   readonly Func<string,Brush> toBrush;
   public GraphValue(Func<string,Brush> f){toBrush=f;}
   public object Convert(object value,Type target,object par,CultureInfo culture){return toBrush(value as string??"");}
   public object ConvertBack(object value,Type target,object par,CultureInfo culture){throw new NotSupportedException();}
  }
  FrameworkElementFactory CellText(string key,Brush color,bool bold=false){
   var f=new FrameworkElementFactory(typeof(TextBlock));
   f.SetBinding(TextBlock.TextProperty,new Binding(key));f.SetBinding(TextBlock.ToolTipProperty,new Binding(key));
   f.SetValue(TextBlock.TextTrimmingProperty,TextTrimming.CharacterEllipsis);
   f.SetValue(TextBlock.ForegroundProperty,color);
   f.SetValue(TextBlock.VerticalAlignmentProperty,VerticalAlignment.Center);
   if(bold)f.SetValue(TextBlock.FontWeightProperty,FontWeights.SemiBold);
   return f;
  }
  static void CellVisual(DataGrid grid,int col,FrameworkElementFactory root,string sort){
   var old=grid.Columns[col];
   var key=old.Header;
   var next=new DataGridTemplateColumn{Header=key,CellTemplate=new DataTemplate{VisualTree=root},Width=old.Width,MinWidth=old.MinWidth,SortMemberPath=sort};
   grid.Columns.RemoveAt(col);grid.Columns.Insert(col,next);
  }
  UIElement DashboardStock(List<Part> parts){
   var layout=new DockPanel();
   var header=new DockPanel{Margin=Gap(10,5,8,5),MinHeight=29};
   var categories=parts.GroupBy(DisplayCat).OrderByDescending(g=>g.Count()).ThenBy(g=>g.Key,StringComparer.Ordinal).Select(g=>g.Key).ToList();
   if(!categories.Contains(dashboardCategory))dashboardCategory="";
   var quick=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
   var other=IconAction("arrow","打开元器件库存",delegate{ClearLocationFilter();stockQuery="";stockScope="全部";ShowPage("stock");});
   other.Width=25;Dock(header,other,System.Windows.Controls.Dock.Right);
   dashboardFilter=new ComboBox{ItemsSource=(new[]{"全部分类"}).Concat(categories).ToList(),
      SelectedIndex=dashboardCategory.Length==0?0:categories.IndexOf(dashboardCategory)+1,Width=102,MinHeight=27,
      Margin=Gap(3,0,5,0),ToolTip="按库存分类筛选"};
   System.Windows.Automation.AutomationProperties.SetName(dashboardFilter,"工作台库存分类");
   Dock(header,dashboardFilter,System.Windows.Controls.Dock.Right);
   var names=new List<string>{""};
   foreach(string c in new[]{"电阻","电容","IC / 芯片","连接器","电感"})if(categories.Contains(c))names.Add(c);
   var quickButtons=new Dictionary<string,Button>();
   foreach(string c in names.Take(dashboardWide?5:compact?3:4)){
    string category=c;var b=Btn(category==""?"全部":category=="IC / 芯片"?"IC":category,delegate{
      dashboardFilter.SelectedIndex=category.Length==0?0:categories.IndexOf(category)+1;
    });
    b.MinHeight=26;b.Padding=Gap(7,2,7,2);b.Margin=Gap(4,0,0,0);b.FontSize=11.2;quickButtons[category]=b;quick.Children.Add(b);
   }
   Dock(header,quick,System.Windows.Controls.Dock.Right);
   header.Children.Add(OneLine("元器件库存",15,ink,true));Dock(layout,header,System.Windows.Controls.Dock.Top);
   var table=Table("元件名称|Name|1.62*","规格 / 型号|SpecLine|1.48*","封装|Pkg|.65*","库存|Qty|.56*","状态|Condition|.64*","盒位|Spot|.82*");
   dashboardTable=table;table.RowHeight=shortWindow?29:31;table.ColumnHeaderHeight=28;
   table.HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled;table.CanUserResizeColumns=false;
   System.Windows.Automation.AutomationProperties.SetName(table,"工作台库存表");
   var nameRow=new FrameworkElementFactory(typeof(DockPanel));
   var symbol=new FrameworkElementFactory(typeof(Border));
   symbol.SetValue(DockPanel.DockProperty,System.Windows.Controls.Dock.Left);
   symbol.SetValue(Border.CornerRadiusProperty,new CornerRadius(2));
   symbol.SetValue(Border.BorderThicknessProperty,new Thickness(1.2));
   symbol.SetValue(Border.WidthProperty,12d);symbol.SetValue(Border.HeightProperty,8d);
   symbol.SetValue(Border.MarginProperty,new Thickness(1,0,7,0));
   symbol.SetValue(Border.VerticalAlignmentProperty,VerticalAlignment.Center);
   symbol.SetBinding(Border.BorderBrushProperty,new Binding("Cat"){Converter=new GraphValue(CatPaint)});
   symbol.SetValue(Border.BackgroundProperty,Recess);
   nameRow.AppendChild(symbol);nameRow.AppendChild(CellText("Name",ink));
   CellVisual(table,0,nameRow,"Name");
   var qty=CellText("Qty",ink,true);qty.SetBinding(TextBlock.ForegroundProperty,new Binding("QtySignal"){Converter=new GraphValue(x=>x=="exact"?Good:x=="low"?Accent:x=="empty"?Danger:muted)});
   CellVisual(table,3,qty,"Qty");
   var cond=CellText("Condition",muted);cond.SetBinding(TextBlock.ForegroundProperty,new Binding("Condition"){Converter=new GraphValue(x=> x=="低库存"||x=="待盘点"?Accent:muted)});CellVisual(table,4,cond,"Condition");
   var slot=new FrameworkElementFactory(typeof(Border));
   slot.SetValue(Border.PaddingProperty,new Thickness(5,2,5,2));slot.SetValue(Border.CornerRadiusProperty,new CornerRadius(4));
   slot.SetValue(Border.BackgroundProperty,HeaderFill);slot.SetValue(Border.HorizontalAlignmentProperty,HorizontalAlignment.Left);
   var tagText=CellText("Spot",ink);tagText.SetBinding(TextBlock.ToolTipProperty,new Binding("FullSpot"));slot.AppendChild(tagText);CellVisual(table,5,slot,"Spot");
   var overlay=new Grid{Children={table}};
   var empty=Txt("这个分类下没有库存记录",12,muted);empty.HorizontalAlignment=HorizontalAlignment.Center;empty.VerticalAlignment=VerticalAlignment.Center;
   empty.IsHitTestVisible=false;overlay.Children.Add(empty);
   var status=new DockPanel{Margin=Gap(10,2,8,3),MinHeight=25};
   var more=Btn("查看选中项",delegate{OpenDeskPart(table);});
   more.MinHeight=22;more.Padding=Gap(6,1,6,1);more.FontSize=11;
   Dock(status,more,System.Windows.Controls.Dock.Right);
   var count=OneLine("",10.5,muted);status.Children.Add(count);Dock(layout,status,System.Windows.Controls.Dock.Bottom);
   Action apply=delegate{
    dashboardCategory=dashboardFilter.SelectedIndex>0?(string)dashboardFilter.SelectedItem:"";
    var rows=parts.Where(p=>dashboardCategory.Length==0||DisplayCat(p)==dashboardCategory).Select(p=>new DeskPart{Item=p}).ToList();
    table.ItemsSource=rows;table.SelectedIndex=rows.Count>0?0:-1;
    table.Visibility=rows.Count>0?Visibility.Visible:Visibility.Collapsed;empty.Visibility=rows.Count>0?Visibility.Collapsed:Visibility.Visible;
    count.Text=rows.Count+" 条库存  /  Enter 或双击查看";more.IsEnabled=rows.Count>0;
    foreach(var kv in quickButtons){
      var hot=dashboardCategory==kv.Key;kv.Value.Foreground=hot?Accent:muted;kv.Value.Background=hot?Graph("#3B2B1B","#FFF2DC"):Brushes.Transparent;
      kv.Value.BorderBrush=hot?Graph("#75502B","#D8AF6A"):Brushes.Transparent;
    }
   };
   dashboardFilter.SelectionChanged+=delegate{apply();};apply();
   table.MouseDoubleClick+=delegate{Guard(delegate{OpenDeskPart(table);});};
   table.PreviewKeyDown+=delegate(object _,KeyEventArgs e){if(e.Key==Key.Enter&&table.SelectedItem is DeskPart){e.Handled=true;Guard(delegate{OpenDeskPart(table);});}};
   var menu=new ContextMenu();
   var inspect=new MenuItem{Header="查看库存记录"};inspect.Click+=delegate{Guard(delegate{OpenDeskPart(table);});};
   var spotCopy=new MenuItem{Header="复制选中盒位"};spotCopy.Click+=delegate{Guard(delegate{var p=table.SelectedItem as DeskPart;if(p!=null&&HasLocation(p.Item)){Clipboard.SetText(p.FullSpot);Say("已复制 "+p.FullSpot);}});};
   menu.Items.Add(inspect);menu.Items.Add(spotCopy);table.ContextMenu=menu;
   layout.Children.Add(overlay);return Card(layout,new Thickness(0));
  }
  void OpenDeskPart(DataGrid table){
   var row=table.SelectedItem as DeskPart;if(row==null)return;
   ClearLocationFilter();stockQuery=row.Item.Name;stockScope="全部";stockSelection=row.Item.Id;ShowPage("stock");Say("已定位 "+row.Name);
  }
 }
}
