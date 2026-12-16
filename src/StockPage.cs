using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;

namespace Inventory {
 internal sealed partial class Desk {
  long stockSelection;
  sealed class StockRow {
    public Part Item;
    public string Name { get { return Item.Name; } }
    public string Value { get { return Item.Value; } }
    public string Package { get { return Item.Package; } }
    public string Category { get { return Item.Category; } }
    public string Qty { get { return Quantity(Item); } }
    public string Location { get { return HasLocation(Item)?LocShort(LocKey(Item)):"未记位置"; } }
    public string Fresh { get { return Item.Archived?"已归档":IsStale(Item)?"待盘点":"已确认"; } }
  }
  static string Locate(Part p) { var s=((p.Box??"")+"  "+(p.Slot??"")).Trim(); return s==""?"未记位置":s; }
  static string Quantity(Part p) { return p.QtyMode=="approx"&&p.QtyApprox.HasValue?"约 "+p.QtyApprox.Value:p.QtyMode=="exact"&&p.QtyExact.HasValue?p.QtyExact.Value.ToString(CultureInfo.CurrentCulture):"数量未知"; }
  static bool IsStale(Part p) { DateTime d;return (p.QtyMode=="exact"&&!p.QtyExact.HasValue)||!DateTime.TryParse(p.LastConfirmedAt,CultureInfo.InvariantCulture,DateTimeStyles.None,out d)||d<DateTime.Now.AddDays(-180); }
  static bool IsLow(Part p){return !p.Archived && p.QtyMode=="exact" && p.QtyExact.HasValue && p.QtyExact.Value<=5;}
  void DrawInventory() {
    newStockButton=Btn("＋ 新增元器件",delegate {Edit(null);},true);
    stockMoveButton=null;
    var work=Work("库存工作台","库存与位置","按料号、值或盒位找料。只有已核对的精确库存可确认领用。",
      Row(Btn("批量入库",Bulk),newStockButton));
    if(stockLocation!=null) {
      var row=new DockPanel{Margin=Gap(0,0,0,7)};
      var reset=GAction("清除盒位筛选","close",delegate{ClearLocationFilter();ShowPage("stock");});
      Dock(row,reset,System.Windows.Controls.Dock.Right);row.Children.Add(Txt("仅查看  "+LocLabel(stockLocation),12,Cyan,true));
      Dock(work,Card(row,Gap(8,3,6,3)),System.Windows.Controls.Dock.Top);
    }
    var parts=store.ListParts(true);
    var active=parts.Where(p=>!p.Archived).ToList();
    if(!shortWindow)Dock(work,StatGrid(Stat("在库品种",active.Select(x=>x.CatalogId).Distinct().Count().ToString(),"同物料不同盒位只计一次"),
       Stat("有盒位",Locations(active).Count.ToString(),"不重复计算同一位置"),
       Stat("低库存",active.Count(IsLow).ToString(),"精确数量 ≤ 5",amber),
       Stat("待盘点",active.Count(IsStale).ToString(),"未确认或超过 180 天")),System.Windows.Controls.Dock.Top);
    var main=new Grid();main.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});if(!compact)main.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(254)});
    work.Children.Add(main);
    var list=new DockPanel();
    var controls=new DockPanel{Margin=Gap(10,8,10,8)};
    var scopes=new ComboBox{Width=126,Margin=Gap(8,0,0,0),ItemsSource=new[]{"全部","低库存","待盘点","已归档"},SelectedItem=stockScope};
    System.Windows.Automation.AutomationProperties.SetName(scopes,"库存筛选");Dock(controls,scopes,System.Windows.Controls.Dock.Right);
    searchBox=new TextBox{Text=stockQuery,ToolTip="Ctrl+F · 名称、值、封装、位置或备注"};
    System.Windows.Automation.AutomationProperties.SetName(searchBox,"搜索库存");
    var searchFrame=new Grid();searchFrame.Children.Add(searchBox);
    var prompt=Txt("搜索料号、值、封装或盒位  /  Ctrl+F",12,muted);prompt.Margin=Gap(11,0,0,0);prompt.IsHitTestVisible=false;searchFrame.Children.Add(prompt);
    controls.Children.Add(searchFrame);Dock(list,controls,System.Windows.Controls.Dock.Top);
    var count=Txt("",11,muted);count.Margin=Gap(10,5,7,5);var low=new DockPanel{Margin=Gap(0,0,0,1)};Dock(list,low,System.Windows.Controls.Dock.Bottom);
    stockViewTable=Table("元器件|Name|2.2*","值 / 型号|Value|1.2*","封装|Package|.85*","库存|Qty|.8*|strong","盒位|Location|1*","盘点|Fresh|.75*");
    var table=stockViewTable;
    var peek=Btn("详情",delegate{var s=table.SelectedItem as StockRow;if(s!=null)NarrowDetail(s.Item);});peek.MinHeight=29;peek.Margin=Gap(0,3,4,3);peek.Padding=Gap(9,2,9,2);
    var copy=Btn("复制位置",delegate{var s=table.SelectedItem as StockRow;if(s!=null){Clipboard.SetText(LocLabel(LocKey(s.Item)));Say("位置已复制："+s.Location);}});copy.MinHeight=29;copy.Margin=Gap(0,3,8,3);copy.Padding=Gap(9,2,9,2);
    Dock(low,copy,System.Windows.Controls.Dock.Right);if(compact)Dock(low,peek,System.Windows.Controls.Dock.Right);low.Children.Add(count);
    if(compact)table.RowHeight=32;
    var tableArea=new Grid();tableArea.Children.Add(table);
    var empty=new StackPanel{HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(14)};
    empty.Children.Add(Txt(parts.Count==0?"还没有元器件":"没有符合条件的记录",17,ink,true));
    var emptyText=Txt(parts.Count==0?"可以新增，也可复制旧版 SQLite 库。":"试试更短的关键字，或切回全部库存。",12,muted);emptyText.Margin=Gap(0,7,0,12);empty.Children.Add(emptyText);
    if(parts.Count==0) empty.Children.Add(Btn("从旧库迁移",delegate {ShowPage("data");},true));
    tableArea.Children.Add(empty);list.Children.Add(tableArea);
    main.Children.Add(Card(list,new Thickness(0)));
    var detail=new ContentControl();
    var df=Card(detail,Gap(14,15,14,15));df.Margin=Gap(13,0,0,0);
    if(!compact){Grid.SetColumn(df,1);main.Children.Add(df);}
    Action show=delegate { var r=table.SelectedItem as StockRow; if(r!=null)stockSelection=r.Item.Id; if(!compact)detail.Content=Detail(r==null?null:r.Item);peek.IsEnabled=r!=null;copy.IsEnabled=r!=null&&r.Location!="未记位置";};
    Action apply=delegate {
      stockQuery=searchBox.Text;
      stockScope=(string)scopes.SelectedItem??"全部";
      prompt.Visibility=stockQuery.Length==0?Visibility.Visible:Visibility.Collapsed;

      var filtered=parts.Where(p=>(stockScope=="已归档"?p.Archived:!p.Archived)
        && (stockScope!="低库存"||IsLow(p)) && (stockScope!="待盘点"||IsStale(p))
        && (stockLocation==null || LocKey(p).Equals(stockLocation))
        && FindMatches(p,stockQuery))
        .Select(p=>new StockRow{Item=p}).ToList();
      var previous=table.SelectedItem as StockRow;
      table.ItemsSource=filtered;empty.Visibility=filtered.Count==0?Visibility.Visible:Visibility.Collapsed;
      if(filtered.Count>0){table.SelectedItem=filtered.FirstOrDefault(r=>r.Item.Id==(previous==null?stockSelection:previous.Item.Id))??filtered[0];if(table.IsLoaded)table.ScrollIntoView(table.SelectedItem);}
      count.Text=filtered.Count+" 条  ·  Enter / 双击编辑";
      show();
    };
    searchBox.TextChanged+=delegate{apply();};scopes.SelectionChanged+=delegate{apply();};table.SelectionChanged+=delegate{show();};
    table.MouseDoubleClick+=delegate{var r=table.SelectedItem as StockRow;if(r!=null && !r.Item.Archived)Guard(delegate{Edit(r.Item);});};
    table.PreviewKeyDown+=delegate(object sender,KeyEventArgs e){var r=table.SelectedItem as StockRow;if(e.Key==Key.Enter && r!=null&&!r.Item.Archived){e.Handled=true;Guard(delegate{Edit(r.Item);});}};
    apply();
  }
  UIElement Detail(Part p) {
    var dock=new DockPanel();var body=new StackPanel();
    body.Children.Add(Txt("选中器件",11,leaf,true));
    if(p==null) { var n=Txt("尚未选择器件",17,ink,true);n.Margin=Gap(0,9,0,0);body.Children.Add(n); dock.Children.Add(body);return dock; }
    var name=Txt(p.Name,20,ink,true);name.Margin=Gap(0,8,0,4);body.Children.Add(name);
    body.Children.Add(Txt(string.Join("  ·  ",new[]{p.Value,p.Package,p.Category}.Where(x=>!string.IsNullOrWhiteSpace(x))),12,muted));
    var position=new StackPanel();position.Children.Add(Txt("取料位置",11,muted,true));position.Children.Add(Txt(Locate(p),21,leaf,true));
    body.Children.Add(new Border{Child=position,Background=C("#E8F3EC"),CornerRadius=new CornerRadius(7),Padding=new Thickness(10),Margin=Gap(0,14,0,11)});
    body.Children.Add(Txt("库存  "+Quantity(p),14,ink,true));
    body.Children.Add(Txt("库存记录 #"+p.Id,10,muted));
    var last=Txt("上次盘点："+(string.IsNullOrEmpty(p.LastConfirmedAt)?"尚未确认":p.LastConfirmedAt.Substring(0,Math.Min(10,p.LastConfirmedAt.Length))),11,muted);
    last.Margin=Gap(0,4,0,9);body.Children.Add(last);
    if(IsStale(p)&&!p.Archived)body.Children.Add(Txt("超过 180 天，取料前建议实点。",11,amber));
    foreach(var a in new[]{new[]{"规格",p.Spec},new[]{"备注",p.Note},new[]{"盘点备注",p.QtyNote}})if(!string.IsNullOrWhiteSpace(a[1])){
      var t=Txt(a[0]+"  "+a[1],12,muted);t.Margin=Gap(0,6,0,0);body.Children.Add(t);
    }
    var actions=new StackPanel();
    stockMoveButton=null;
    if(!p.Archived){
      stockMoveButton=GAction("登记库存变动","layers",delegate{StockMovement(p);},1);
      stockMoveButton.IsEnabled=p.QtyMode=="exact"&&p.QtyExact.HasValue;
      if(!stockMoveButton.IsEnabled)stockMoveButton.ToolTip="实点并录为精确库存后可登记变动";
      actions.Children.Add(stockMoveButton);
    }
    if(p.Archived) actions.Children.Add(Btn("恢复到库存",delegate{store.Restore(p.Id);InvalidateForStockChange();ShowPage("stock");Say("条目已恢复");},true));
    else {
      actions.Children.Add(Btn("编辑 / 盘点",delegate {Edit(p);},true));
      var confirm=Btn("确认盘点日期",delegate {if(MessageBox.Show(this,"确认刚刚实际核对过此条记录的数量？","确认盘点",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes){store.Confirm(p.Id);InvalidateForStockChange();ShowPage("stock");Say("盘点时间已更新");}});confirm.Margin=Gap(0,6,0,0);actions.Children.Add(confirm);
      var archive=Btn("归档，不删除",delegate{if(MessageBox.Show(this,"将这条记录移出当前库存？可从「已归档」恢复。","归档库存",MessageBoxButton.YesNo)==MessageBoxResult.Yes){store.Archive(p.Id);InvalidateForStockChange();ShowPage("stock");Say("条目已归档");}});archive.Margin=Gap(0,6,0,0);actions.Children.Add(archive);
    }
    Dock(dock,actions,System.Windows.Controls.Dock.Bottom);dock.Children.Add(new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});return dock;
  }
  Window Dialog(string name,double w,double h) {
    return new Window{Owner=this,Title=name,Width=Math.Min(w,SystemParameters.WorkArea.Width-20),Height=Math.Min(h,SystemParameters.WorkArea.Height-20),MinWidth=Math.Min(360,w),MinHeight=Math.Min(300,h),WindowStartupLocation=WindowStartupLocation.CenterOwner,
        ShowInTaskbar=false,Background=paper,FontFamily=new FontFamily(Family),FontSize=13,UseLayoutRounding=true};
  }
  TextBox Field(Panel parent,string name,string value) {
    var box=new TextBox{Text=value??"",Margin=Gap(0,0,0,12)};
    System.Windows.Automation.AutomationProperties.SetName(box,name);
    parent.Children.Add(Caption(name));parent.Children.Add(box);return box;
  }
  void Edit(Part p) {
    var d=Dialog(p==null?"新增元器件":"编辑元器件",625,755);
    var shell=new DockPanel{Margin=new Thickness(22)};
    var grid=new Grid();grid.ColumnDefinitions.Add(new ColumnDefinition());grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(15)});grid.ColumnDefinitions.Add(new ColumnDefinition());
    var left=new StackPanel();var right=new StackPanel();grid.Children.Add(left);Grid.SetColumn(right,2);grid.Children.Add(right);
    var name=Field(left,"名称 · 必填",p==null?"":p.Name);var value=Field(right,"值 / 型号",p==null?"":p.Value);
    var category=Field(left,"分类",p==null?"":p.Category);var package=Field(right,"封装",p==null?"":p.Package);
    var spec=Field(left,"规格 / 料号（选填）",p==null?"":p.Spec);var voltage=Field(right,"额定电压 V（选填，整数）",p==null?"":Convert.ToString(p.VoltageMax,CultureInfo.InvariantCulture));
    var box=Field(left,"盒号",p==null?"":p.Box);var slot=Field(right,"格号",p==null?"":p.Slot);
    var modes=new[]{"精确 · 可扣减","估算 · 不扣减","仅记有 · 数量未知"};
    var mode=new ComboBox{ItemsSource=modes,SelectedIndex=p==null||p.QtyMode=="exact"?0:p.QtyMode=="approx"?1:2,Margin=Gap(0,0,0,12)};
    left.Children.Add(Caption("数量口径"));left.Children.Add(mode);System.Windows.Automation.AutomationProperties.SetName(mode,"数量口径");
    var qty=Field(right,"数量",p==null?"0":Convert.ToString(p.QtyMode=="approx"?p.QtyApprox:p.QtyExact,CultureInfo.InvariantCulture));
    qty.IsEnabled=mode.SelectedIndex!=2;mode.SelectionChanged+=delegate{qty.IsEnabled=mode.SelectedIndex!=2;};
    var note=Field(left,"备注",p==null?"":p.Note);var qtyNote=Field(right,"盘点备注",p==null?"":p.QtyNote);
    var confirm=new CheckBox{Content="已当场核对数量，更新盘点日期",IsChecked=p==null,Margin=Gap(0,4,0,10),Foreground=muted};left.Children.Add(confirm);
    var status=Txt("",12,amber);var button=Btn("保存",delegate {
      try {
        long n=0, v=0;
        if(string.IsNullOrWhiteSpace(name.Text))throw new FormatException("填写元器件名称。");
        if(qty.IsEnabled && (!long.TryParse(qty.Text,out n)||n<0||n>int.MaxValue))throw new FormatException("数量必须为非负整数（最多 2,147,483,647）。");
        if(voltage.Text.Trim()!=""&&(!long.TryParse(voltage.Text,out v)||v<=0))throw new FormatException("额定电压可留空，或填写正整数。");
        var next=new Part{ Id=p==null?0:p.Id,CatalogId=p==null?0:p.CatalogId,Revision=p==null?0:p.Revision,Name=name.Text.Trim(),Value=value.Text.Trim(),
          ValueNorm=p!=null&&value.Text.Trim()==(p.Value??"")?p.ValueNorm:value.Text.Trim(),Category=category.Text.Trim(),Package=package.Text.Trim(),Spec=spec.Text.Trim(),
          VoltageMax=v==0?(long?)null:v,Box=box.Text.Trim(),Slot=slot.Text.Trim(),QtyMode=new[]{"exact","approx","presence"}[mode.SelectedIndex],
          QtyExact=mode.SelectedIndex==0?(long?)n:null,QtyApprox=mode.SelectedIndex==1?(long?)n:null,QtyNote=qtyNote.Text.Trim(),Note=note.Text.Trim(),
          LastConfirmedAt=confirm.IsChecked==true?DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss",CultureInfo.InvariantCulture):p==null?null:p.LastConfirmedAt};
        if (p==null) stockSelection=store.Add(next); else store.Update(next);
        InvalidateForStockChange();
        d.DialogResult=true;
      } catch(Exception ex) {status.Text=ex.Message;}
    },true);
    var cancel=Btn("取消",delegate{d.Close();});cancel.IsCancel=true;
    var bottom=new StackPanel();bottom.Children.Add(status);var actions=Row(button,cancel);actions.Margin=Gap(0,7,0,0);bottom.Children.Add(actions);Dock(shell,bottom,System.Windows.Controls.Dock.Bottom);
    shell.Children.Add(new ScrollViewer{Content=grid,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});d.Content=shell;
    d.Loaded+=delegate{name.Focus();};
    if(editProbe!=null)d.ContentRendered+=delegate{
      d.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle,new Action(delegate{editProbe(d,name,value,category,package,spec,box,slot,qty,button);}));
    };
    if(d.ShowDialog()==true){ShowPage("stock");Say("记录已保存");}
  }
  }
}
