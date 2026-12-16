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
  sealed class StockRow {
    public Part Item;
    public string Name { get { return Item.Name; } }
    public string Value { get { return Item.Value; } }
    public string Package { get { return Item.Package; } }
    public string Category { get { return Item.Category; } }
    public string Qty { get { return Quantity(Item); } }
    public string Location { get { return Locate(Item); } }
    public string Fresh { get { return Item.Archived?"已归档":IsStale(Item)?"待盘点":"已确认"; } }
  }
  static string Locate(Part p) { var s=((p.Box??"")+"  "+(p.Slot??"")).Trim(); return s==""?"未记位置":s; }
  static string Quantity(Part p) { return p.QtyMode=="approx"?"约 "+(p.QtyApprox??0L):p.QtyMode=="presence"?"仅记有":(p.QtyExact??0L).ToString(CultureInfo.CurrentCulture); }
  static bool IsStale(Part p) { DateTime d;return !DateTime.TryParse(p.LastConfirmedAt,CultureInfo.InvariantCulture,DateTimeStyles.None,out d)||d<DateTime.Now.AddDays(-180); }
  static bool IsLow(Part p){return !p.Archived && p.QtyMode=="exact" && (p.QtyExact??0L)<=5;}
  void DrawInventory() {
    var work=Work("01  /  INVENTORY","元器件库存","先搜器件，再看数量和盒位。只有「精确」库存会在领料时扣减。",
      Row(Btn("批量入库",Bulk),Btn("＋ 新增元器件",delegate {Edit(null);},true)));
    var parts=store.ListParts(true);
    var active=parts.Where(p=>!p.Archived).ToList();
    Dock(work,StatGrid(Stat("在库品种",active.Count.ToString(),"按料号或规格记录"),
       Stat("有盒位",active.Count(p=>Locate(p)!="未记位置").ToString(),"拿料不用翻整柜"),
       Stat("低库存",active.Count(IsLow).ToString(),"精确数量 ≤ 5",amber),
       Stat("待盘点",active.Count(IsStale).ToString(),"未确认或超过 180 天")),System.Windows.Controls.Dock.Top);
    var main=new Grid();main.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});main.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(244)});
    work.Children.Add(main);
    var list=new DockPanel();
    var controls=new DockPanel{Margin=Gap(12,11,12,11)};
    var scopes=new ComboBox{Width=126,Margin=Gap(8,0,0,0),ItemsSource=new[]{"全部","低库存","待盘点","已归档"},SelectedItem=stockScope};
    System.Windows.Automation.AutomationProperties.SetName(scopes,"库存筛选");Dock(controls,scopes,System.Windows.Controls.Dock.Right);
    searchBox=new TextBox{Text=stockQuery,ToolTip="Ctrl+F · 名称、值、封装、位置或备注"}; 
    System.Windows.Automation.AutomationProperties.SetName(searchBox,"搜索库存");
    var searchFrame=new Grid();searchFrame.Children.Add(searchBox);
    var prompt=Txt("搜索料号、值、封装或盒位  /  Ctrl+F",12,muted);prompt.Margin=Gap(11,0,0,0);prompt.IsHitTestVisible=false;searchFrame.Children.Add(prompt);
    controls.Children.Add(searchFrame);Dock(list,controls,System.Windows.Controls.Dock.Top);
    var count=Txt("",12,muted);count.Margin=Gap(13,9,10,8);Dock(list,count,System.Windows.Controls.Dock.Bottom);
    var table=Table("元器件|Name|2.2*","值 / 型号|Value|1.2*","封装|Package|.85*","库存|Qty|.8*|strong","盒位|Location|1*","盘点|Fresh|.75*");
    var tableArea=new Grid();tableArea.Children.Add(table);
    var empty=new StackPanel{HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(14)};
    empty.Children.Add(Txt(parts.Count==0?"还没有元器件":"没有符合条件的记录",17,ink,true));
    var emptyText=Txt(parts.Count==0?"可以新增，也可复制旧版 SQLite 库。":"试试更短的关键字，或切回全部库存。",12,muted);emptyText.Margin=Gap(0,7,0,12);empty.Children.Add(emptyText);
    if(parts.Count==0) empty.Children.Add(Btn("从旧库迁移",delegate {ShowPage("data");},true));
    tableArea.Children.Add(empty);list.Children.Add(tableArea);
    main.Children.Add(Card(list,new Thickness(0)));
    var detail=new ContentControl();
    var df=Card(detail,Gap(14,15,14,15));df.Margin=Gap(13,0,0,0);
    Grid.SetColumn(df,1);main.Children.Add(df);
    Action show=delegate { var r=table.SelectedItem as StockRow; detail.Content=Detail(r==null?null:r.Item);};
    Action apply=delegate {
      stockQuery=searchBox.Text;
      stockScope=(string)scopes.SelectedItem??"全部";
      prompt.Visibility=stockQuery.Length==0?Visibility.Visible:Visibility.Collapsed;
      string[] terms=stockQuery.Split((char[])null,StringSplitOptions.RemoveEmptyEntries);
      var filtered=parts.Where(p=>(stockScope=="已归档"?p.Archived:!p.Archived)
        && (stockScope!="低库存"||IsLow(p)) && (stockScope!="待盘点"||IsStale(p))
        && terms.All(t=>string.Join(" ",p.Name,p.Value,p.ValueNorm,p.Package,p.Spec,p.Category,p.Box,p.Slot,p.Note).IndexOf(t,StringComparison.OrdinalIgnoreCase)>=0))
        .Select(p=>new StockRow{Item=p}).ToList();
      var previous=table.SelectedItem as StockRow;
      table.ItemsSource=filtered;empty.Visibility=filtered.Count==0?Visibility.Visible:Visibility.Collapsed;
      if(filtered.Count>0) table.SelectedItem=previous==null?filtered[0]:filtered.FirstOrDefault(r=>r.Item.Id==previous.Item.Id)??filtered[0];
      count.Text=filtered.Count+" 条记录  /  双击条目可编辑";
      show();
    };
    searchBox.TextChanged+=delegate{apply();};scopes.SelectionChanged+=delegate{apply();};table.SelectionChanged+=delegate{show();};
    table.MouseDoubleClick+=delegate{var r=table.SelectedItem as StockRow;if(r!=null && !r.Item.Archived)Guard(delegate{Edit(r.Item);});};
    table.PreviewKeyDown+=delegate(object sender,KeyEventArgs e){var r=table.SelectedItem as StockRow;if(e.Key==Key.Enter && r!=null&&!r.Item.Archived){e.Handled=true;Guard(delegate{Edit(r.Item);});}};
    apply();
  }
  UIElement Detail(Part p) {
    var dock=new DockPanel();var body=new StackPanel();
    body.Children.Add(Txt("器件详情",11,leaf,true));
    if(p==null) { var n=Txt("尚未选择器件",17,ink,true);n.Margin=Gap(0,9,0,0);body.Children.Add(n); dock.Children.Add(body);return dock; }
    var name=Txt(p.Name,22,ink,true);name.Margin=Gap(0,8,0,4);body.Children.Add(name);
    body.Children.Add(Txt(string.Join("  ·  ",new[]{p.Value,p.Package,p.Category}.Where(x=>!string.IsNullOrWhiteSpace(x))),12,muted));
    var position=new StackPanel();position.Children.Add(Txt("取料位置",11,muted,true));position.Children.Add(Txt(Locate(p),21,leaf,true));
    body.Children.Add(new Border{Child=position,Background=C("#E8F3EC"),CornerRadius=new CornerRadius(7),Padding=new Thickness(10),Margin=Gap(0,14,0,11)});
    body.Children.Add(Txt("库存  "+Quantity(p),14,ink,true));
    var last=Txt("上次盘点："+(string.IsNullOrEmpty(p.LastConfirmedAt)?"尚未确认":p.LastConfirmedAt.Substring(0,Math.Min(10,p.LastConfirmedAt.Length))),11,muted);
    last.Margin=Gap(0,4,0,9);body.Children.Add(last);
    if(IsStale(p)&&!p.Archived)body.Children.Add(Txt("超过 180 天，取料前建议实点。",11,amber));
    foreach(var a in new[]{new[]{"规格",p.Spec},new[]{"备注",p.Note},new[]{"盘点备注",p.QtyNote}})if(!string.IsNullOrWhiteSpace(a[1])){
      var t=Txt(a[0]+"  "+a[1],12,muted);t.Margin=Gap(0,6,0,0);body.Children.Add(t);
    }
    var actions=new StackPanel();
    if(p.Archived) actions.Children.Add(Btn("恢复到库存",delegate{store.Restore(p.Id);ShowPage("stock");Say("条目已恢复");},true));
    else {
      actions.Children.Add(Btn("编辑 / 调整数目",delegate {Edit(p);},true));
      var confirm=Btn("确认盘点日期",delegate {if(MessageBox.Show(this,"确认刚刚实际核对过此条记录的数量？","确认盘点",MessageBoxButton.YesNo)==MessageBoxResult.Yes){store.Confirm(p.Id);ShowPage("stock");Say("盘点时间已更新");}});confirm.Margin=Gap(0,6,0,0);actions.Children.Add(confirm);
      var archive=Btn("归档，不删除",delegate{if(MessageBox.Show(this,"将这条记录移出当前库存？可从「已归档」恢复。","归档库存",MessageBoxButton.YesNo)==MessageBoxResult.Yes){store.Archive(p.Id);ShowPage("stock");Say("条目已归档");}});archive.Margin=Gap(0,6,0,0);actions.Children.Add(archive);
    }
    Dock(dock,actions,System.Windows.Controls.Dock.Bottom);dock.Children.Add(new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});return dock;
  }
  Window Dialog(string name,double w,double h) {
    return new Window{Owner=this,Title=name,Width=w,Height=h,MinWidth=Math.Min(440,w),MinHeight=Math.Min(380,h),WindowStartupLocation=WindowStartupLocation.CenterOwner,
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
        var next=new Part{ Id=p==null?0:p.Id,Revision=p==null?0:p.Revision,Name=name.Text.Trim(),Value=value.Text.Trim(),
          ValueNorm=p!=null&&value.Text.Trim()==(p.Value??"")?p.ValueNorm:value.Text.Trim(),Category=category.Text.Trim(),Package=package.Text.Trim(),Spec=spec.Text.Trim(),
          VoltageMax=v==0?(long?)null:v,Box=box.Text.Trim(),Slot=slot.Text.Trim(),QtyMode=new[]{"exact","approx","presence"}[mode.SelectedIndex],
          QtyExact=mode.SelectedIndex==0?(long?)n:null,QtyApprox=mode.SelectedIndex==1?(long?)n:null,QtyNote=qtyNote.Text.Trim(),Note=note.Text.Trim(),
          LastConfirmedAt=confirm.IsChecked==true?DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss",CultureInfo.InvariantCulture):p==null?null:p.LastConfirmedAt};
        if (p==null) store.Add(next); else store.Update(next);
        d.DialogResult=true;
      } catch(Exception ex) {status.Text=ex.Message;}
    },true);button.IsDefault=true;
    var cancel=Btn("取消",delegate{d.Close();});cancel.IsCancel=true;
    var bottom=new StackPanel();bottom.Children.Add(status);var actions=Row(button,cancel);actions.Margin=Gap(0,7,0,0);bottom.Children.Add(actions);Dock(shell,bottom,System.Windows.Controls.Dock.Bottom);
    shell.Children.Add(new ScrollViewer{Content=grid,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});d.Content=shell;
    d.Loaded+=delegate{name.Focus();};
    if(d.ShowDialog()==true){ShowPage("stock");Say("记录已保存");}
  }
  sealed class Intake {
    public string Name{get;set;}public string Value{get;set;}public string Package{get;set;}public string Location{get;set;}public string Result{get;set;}
    public Part Part;
  }
  List<Intake> ParseIntake(string input,bool exact) {
    var output = new List<Intake>();
    var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    foreach(var p in store.ListParts(true)) used.Add((string.IsNullOrWhiteSpace(p.Value)?p.Name:p.Value).Trim()+"|"+(p.Package??"").Trim());
    var lines=input.Replace("\r","").Split('\n');
    for(int i=0;i<lines.Length;i++){
      if(string.IsNullOrWhiteSpace(lines[i]))continue;
      var split=lines[i].Split(new[]{',','，','\t'},StringSplitOptions.None).Select(x=>x.Trim()).ToArray();
      var row=new Intake{ Name=(i+1).ToString(),Value=split[0],Package=split.Length>3?split[3]:"",Location=split.Length>2?split[2]:"" };
      long qty;
      if(split.Length<3||split.Length>4||row.Value==""||row.Location==""||!long.TryParse(split[1],out qty)||qty<0||qty>int.MaxValue){
         row.Result="格式错误，未导入";output.Add(row);continue;
      }
      if(!used.Add(row.Value+"|"+row.Package))row.Result="库存或本批已有，跳过";
      else {
        row.Result="新增 "+qty+(exact?" · 精确":" · 估算");
        string[] boxSlot=row.Location.Split(new[]{':'},2);
        row.Part=new Part{Name=row.Value,Value=row.Value,ValueNorm=row.Value,Package=row.Package,Box=boxSlot.Length==2?boxSlot[0].Trim():"",Slot=boxSlot[boxSlot.Length-1].Trim(),
          QtyMode=exact?"exact":"approx",QtyExact=exact?(long?)qty:null,QtyApprox=exact?null:(long?)qty,LastConfirmedAt=DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss",CultureInfo.InvariantCulture)};
      }
      output.Add(row);
    }
    return output;
  }
  void Bulk() {
    var d=Dialog("批量入库 · 先预览再保存",835,645);
    var shell=new DockPanel{Margin=new Thickness(22)};
    var text=Txt("一行一条：值或型号, 数量, 盒号:格号, 封装（可省）",14,ink,true);
    text.Margin=Gap(0,0,0,5);Dock(shell,text,System.Windows.Controls.Dock.Top);
    var source=new TextBox{AcceptsReturn=true,VerticalContentAlignment=VerticalAlignment.Top,Height=125,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
    System.Windows.Automation.AutomationProperties.SetName(source,"待入库文本");
    Dock(shell,source,System.Windows.Controls.Dock.Top);
    var hint=Txt("例如：100nF, 50, A:2-2, 0805   ·   已有或冲突条目不会被自动改写。",12,muted);hint.Margin=Gap(0,6,0,9);Dock(shell,hint,System.Windows.Controls.Dock.Top);
    var exact=new CheckBox{Content="精确数量（不勾选则按估算）",Margin=Gap(0,2,0,8),Foreground=ink};
    Dock(shell,exact,System.Windows.Controls.Dock.Top);
    var table=Table("行|Name|45","值 / 型号|Value|1.2*","封装|Package|.65*","位置|Location|.75*","预览|Result|1.4*");
    List<Intake> preview=null;
    var apply=Btn("确认入库",delegate {
      if(preview==null)return;

        var fresh=ParseIntake(source.Text,exact.IsChecked==true);
        if(fresh.Count!=preview.Count || !fresh.Select(a=>a.Result).SequenceEqual(preview.Select(a=>a.Result)))throw new InvalidOperationException("库存有变化，请重新预览。");
        var rows=fresh.Where(a=>a.Part!=null).Select(a=>a.Part).ToList();store.AddMany(rows);
      d.DialogResult=rows.Count>0;
    },true);apply.IsEnabled=false;
    source.TextChanged+=delegate{preview=null;table.ItemsSource=null;apply.IsEnabled=false;};
    exact.Checked+=delegate{preview=null;table.ItemsSource=null;apply.IsEnabled=false;};exact.Unchecked+=delegate{preview=null;table.ItemsSource=null;apply.IsEnabled=false;};
    var previewBtn=Btn("预览",delegate {preview=ParseIntake(source.Text,exact.IsChecked==true);table.ItemsSource=preview;apply.IsEnabled=preview.Any(a=>a.Part!=null);});
    var actions=Row(previewBtn,apply,Btn("取消",delegate{d.Close();}));actions.Margin=Gap(0,12,0,0);Dock(shell,actions,System.Windows.Controls.Dock.Bottom);
    shell.Children.Add(Card(table,new Thickness(0)));d.Content=shell;
    if(d.ShowDialog()==true){ShowPage("stock");Say("批量入库已保存");}
  }
 }
}


