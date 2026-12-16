using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using Inventory.Bom;

namespace Inventory {
 internal sealed partial class Desk {
  string bomText="", bomPath="", buildCount="1";
  List<PlanLine> result;
  List<BomLine> bomCache;
  List<StockChange> release;
  bool consumed;
  TextBox bomInput;
  ComboBox resultFilter;
  DataGrid resultTable;
  TextBlock summary;
  Button releaseButton, copyButton, undoButton, computeButton;
  static readonly string[] FilterLabels={"全部","需采购","待核对","库存够用","不装"};
  sealed class ResultRow {
    public PlanLine Line;
    public string Status {get{return State(Line.Status);}}
    public string Name {get{return new[]{Line.Bom.Value,Line.Bom.Name,Line.Bom.Mpn,Line.Bom.Lcsc}.FirstOrDefault(s=>!string.IsNullOrWhiteSpace(s))??"未命名";}}
    public string Package {get{return Line.Bom.Package??"—";}}
    public string Reference {get{return Line.Bom.Reference??"—";}}
    public string Required {get{return Line.Bom.DoNotPlace?"—":Line.Required.ToString();}}
    public string Missing {get{return Line.Shortage.HasValue?Line.Shortage.ToString():"—";}}
    public string Locations {get{return string.Join(" / ",Line.Locations.Take(5));}}
  }
  static string State(string key) {
    switch(key){
      case "ExactAvailable":return "库存够";
      case "ExactShortage":return "缺料";
      case "ApproximateEnough":return "估算够";
      case "ApproximateInsufficient":return "估算不足";
      case "ExistsOnly":return "数量未知";
      case "Ambiguous":return "待核对";
      case "NotFound":return "没有匹配";
      case "Skipped":return "不装";
      default:return key;
    }
  }
  void InvalidatePlan(){result=null;release=null;if(resultTable!=null)RefreshResults();}
  void DrawBom() {
    var work=Work("02  /  BILL OF MATERIALS","BOM 对账","贴上嘉立创 BOM，或打开 CSV、TSV、XLSX。先看缺料，再决定是否领料。");
    var inputPanel=new DockPanel();
    var commands=new DockPanel{Margin=Gap(0,0,0,9)};
    var fileBtn=Btn("打开 BOM 文件",ChooseBom);fileBtn.ToolTip="也可以把文件拖到输入区";
    var clear=Btn("清空",delegate{bomPath="";bomCache=null;bomInput.Clear();bomInput.IsReadOnly=false;InvalidatePlan();Say("输入已清空");});
    Dock(commands,Row(fileBtn,clear),System.Windows.Controls.Dock.Left);
    computeButton=Btn("开始对账",Compute,true);
    var builds=new TextBox{Text=buildCount,Width=64,ToolTip="拼装多少块板（1–10000）"};
    System.Windows.Automation.AutomationProperties.SetName(builds,"板数");
    builds.TextChanged+=delegate{buildCount=builds.Text;InvalidatePlan();};
    var right=Row(Txt("板数",12,muted,true),builds,computeButton);
    Dock(commands,right,System.Windows.Controls.Dock.Right);commands.Children.Add(new Border());
    Dock(inputPanel,commands,System.Windows.Controls.Dock.Top);
    bomInput=new TextBox{Text=bomPath==""?bomText:"已加载文件："+Path.GetFileName(bomPath)+"\n来源表格不会修改。清空后可改为粘贴。",IsReadOnly=bomPath!="",
      AcceptsReturn=true,AcceptsTab=false,TextWrapping=TextWrapping.NoWrap,VerticalContentAlignment=VerticalAlignment.Top,
      VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,Height=108,AllowDrop=true};
    System.Windows.Automation.AutomationProperties.SetName(bomInput,"BOM 输入");
    bomInput.TextChanged+=delegate{if(bomPath==""){bomText=bomInput.Text;InvalidatePlan();}};
    bomInput.PreviewDragOver+=delegate(object sender,DragEventArgs e){if(e.Data.GetDataPresent(DataFormats.FileDrop)){e.Effects=DragDropEffects.Copy;e.Handled=true;}};
    bomInput.Drop+=delegate(object sender,DragEventArgs e){if(e.Data.GetDataPresent(DataFormats.FileDrop)){e.Handled=true;var a=(string[])e.Data.GetData(DataFormats.FileDrop);Guard(delegate{if(a.Length!=1)throw new FormatException("一次只打开一个 BOM 文件。");LoadBom(a[0]);});}};
    var entry=new Grid();entry.Children.Add(bomInput);var prompt=Txt("把带表头的 BOM 粘到这里，或把 BOM 文件拖进来。",12,muted);prompt.VerticalAlignment=VerticalAlignment.Top;prompt.Margin=new Thickness(11,9,0,0);prompt.IsHitTestVisible=false;entry.Children.Add(prompt);
    bomInput.TextChanged+=delegate{prompt.Visibility=bomInput.Text.Length==0?Visibility.Visible:Visibility.Collapsed;};
    prompt.Visibility=bomInput.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
    inputPanel.Children.Add(entry);
    var inputCard=Card(inputPanel,Gap(12,11,12,12));inputCard.Margin=Gap(0,0,0,13);Dock(work,inputCard,System.Windows.Controls.Dock.Top);
    var actions=new DockPanel{Margin=Gap(0,0,0,9)};
    resultFilter=new ComboBox{ItemsSource=FilterLabels,SelectedIndex=0,Width=115};
    System.Windows.Automation.AutomationProperties.SetName(resultFilter,"对账结果筛选");
    Dock(actions,resultFilter,System.Windows.Controls.Dock.Left);
    undoButton=Btn("撤销最近领料",UndoLast);
    copyButton=Btn("复制缺料单",CopyBuy);
    releaseButton=Btn("确认领料",Release,true);
    Dock(actions,Row(undoButton,copyButton,releaseButton),System.Windows.Controls.Dock.Right);
    summary=Txt("",12,muted);summary.Margin=Gap(10,0,2,0);actions.Children.Add(summary);
    Dock(work,actions,System.Windows.Controls.Dock.Top);
    resultTable=Table("结果|Status|.92*|strong","物料|Name|1.6*","封装|Package|.80*","位号|Reference|1.05*","需求|Required|66","缺口|Missing|66","仓位 / 候选|Locations|1.25*");
    var layer=new Grid();layer.Children.Add(resultTable);
    var empty=Txt("还没有对账结果。\n对账只预览，不会改库存。",15,muted);empty.TextAlignment=TextAlignment.Center;empty.HorizontalAlignment=HorizontalAlignment.Center;empty.IsHitTestVisible=false;layer.Children.Add(empty);
    work.Children.Add(Card(layer,new Thickness(0)));
    resultFilter.SelectionChanged+=delegate {RefreshResults();empty.Visibility=result==null?Visibility.Visible:Visibility.Collapsed;};
    computeButton.Click+=delegate{empty.Visibility=result==null?Visibility.Visible:Visibility.Collapsed;};
    bomInput.TextChanged+=delegate{empty.Visibility=result==null?Visibility.Visible:Visibility.Collapsed;};
    resultTable.SelectionChanged+=delegate {empty.Visibility=result==null?Visibility.Visible:Visibility.Collapsed;};
    RefreshResults();empty.Visibility=result==null?Visibility.Visible:Visibility.Collapsed;
  }
  void ChooseBom(){
    var d=new OpenFileDialog{Filter="BOM 文件 (*.csv;*.tsv;*.xlsx;*.txt)|*.csv;*.tsv;*.xlsx;*.txt",CheckFileExists=true,Multiselect=false};
    if(d.ShowDialog(this)==true)LoadBom(d.FileName);
  }
  void LoadBom(string p) {
    var next=BomParser.ParseFile(p);
    bomCache=next;bomPath=p;bomText="";InvalidatePlan();bomInput.IsReadOnly=true;
    bomInput.Text="已加载文件："+Path.GetFileName(p)+"\n共 "+next.Count+" 行。清空后可改为粘贴。";
    Say("BOM 已读取，点击「开始对账」");
  }
  static readonly Regex Vendor=new Regex(@"(?<![a-zA-Z0-9])C[0-9]{3,10}(?![a-zA-Z0-9])",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
  StockItem ConvertStock(Part p,IEnumerable<string> aliases) {
    DateTime last;var v=Vendor.Match((p.Spec??"")+" "+(p.Name??"")+" "+(p.Value??""));
    var partNumbers=aliases.ToList();
    if(!string.IsNullOrWhiteSpace(p.VoltageMax.ToString())){
      if(string.IsNullOrWhiteSpace(p.Spec)) { /* conservatively retain voltage as exact spec below */ }
    }
    return new StockItem{Id=checked((int)p.Id),Name=p.Name,Value=string.IsNullOrWhiteSpace(p.Value)?p.ValueNorm:p.Value,Package=p.Package,
      Spec=(p.Spec??"")+(p.VoltageMax.HasValue?" "+p.VoltageMax.Value+"V":""),Mpn=(p.Category=="电阻"||p.Category=="电容")?null:(p.Value??p.Name),Lcsc=v.Success?v.Value:null,
      Quantity=(int)Math.Min(int.MaxValue,Math.Max(0L,p.QtyMode=="exact"?(p.QtyExact??0):p.QtyMode=="approx"?(p.QtyApprox??0):0)),
      Mode=p.QtyMode=="exact"?"Exact":p.QtyMode=="approx"?"Approximate":"Existence",Location=Locate(p),
      LastConfirmed=DateTime.TryParse(p.LastConfirmedAt,CultureInfo.InvariantCulture,DateTimeStyles.None,out last)?(DateTime?)last:null,Aliases=partNumbers};
  }
  void Compute(){
    InvalidatePlan(); int builds;
    if(!int.TryParse(buildCount,out builds)||builds<1||builds>10000)throw new FormatException("板数请填写 1－10000 的整数。");
    var source=bomPath==""?BomParser.ParseText(bomInput.Text):bomCache;
    if(source==null||source.Count==0)throw new FormatException("没有可对账的物料，检查 BOM 表头和内容。");
    var parts=store.ListParts();
    var ids=store.Query("SELECT part_id,field,pattern FROM alias").ToLookup(x=>Convert.ToInt64(x["part_id"]));
    var stocks=parts.Select(p=>ConvertStock(p,ids[p.Id].Select(x=>{
      var field=Convert.ToString(x["field"]).Trim().ToUpperInvariant();
      var pattern=Convert.ToString(x["pattern"]).Trim();
      if((field=="MPN"||field=="LCSC")&&!string.IsNullOrWhiteSpace(pattern))return field+":"+pattern;
      if(Vendor.IsMatch(pattern)&&Vendor.Match(pattern).Value==pattern)return "LCSC:"+pattern;
      return "";
    }).Where(x=>x!=""))).ToList();
    result=BomMatcher.Plan(source,stocks,builds);
    consumed=false;
    release=Allocate(result,parts);
    RefreshResults();Say("对账完成，库存未改动");
  }
  List<StockChange> Allocate(List<PlanLine> plan,IEnumerable<Part> all) {
    var lookup=all.ToDictionary(p=>p.Id);
    return plan.Where(p=>p.Status=="ExactAvailable" && p.Allocations.All(a=>!IsStale(lookup[a.StockId]))).SelectMany(p=>p.Allocations).GroupBy(x=>x.StockId).Where(g=>!IsStale(lookup[g.Key])).Select(g=>{
      var r=lookup[g.Key];
      return new StockChange{PartId=r.Id,ExpectedRevision=r.Revision,ExpectedBalance=r.QtyExact??0,Quantity=g.Sum(x=>(long)x.Quantity)};
    }).ToList();
  }
  bool Matches(PlanLine l,int filter){
    if(filter==1)return l.Shortage.GetValueOrDefault()>0;
    if(filter==2)return l.Status=="Ambiguous"||l.Status=="ExistsOnly"||l.Status.StartsWith("Approximate",StringComparison.Ordinal)||l.Candidates.Any(c=>!c.LastConfirmed.HasValue||c.LastConfirmed.Value<DateTime.Now.AddDays(-180));
    if(filter==3)return l.Status=="ExactAvailable";
    if(filter==4)return l.Status=="Skipped";
    return true;
  }
  void RefreshResults() {
    resultTable.ItemsSource=result==null?null:result.Where(r=>Matches(r,resultFilter.SelectedIndex)).Select(r=>new ResultRow{Line=r}).ToList();
    summary.Text=result==null?"等待预览":result.Count+" 行  ·  "+result.Count(r=>Matches(r,1))+" 需采购  ·  "+result.Count(r=>Matches(r,2))+" 待核对";
    copyButton.IsEnabled=result!=null&&result.Any(r=>Matches(r,1));
    releaseButton.IsEnabled=!consumed&&release!=null&&release.Count>0;
    undoButton.IsEnabled=RecentBatch()!=null;
  }
  string RecentBatch(){
    if(lastBatch!=null)return lastBatch;
    var rows=store.Query("SELECT batch_id FROM oplog WHERE action='rewrite_deduct' AND undone=0 ORDER BY id DESC LIMIT 1");
    return rows.Count==0?null:Convert.ToString(rows[0]["batch_id"]);
  }
  string BuyList() {
    var lines=result.Where(r=>Matches(r,1)).Select(r=>new ResultRow{Line=r});
    return string.Join(Environment.NewLine,lines.Select(r=>string.Join("  ",r.Name,r.Package,r.Line.Bom.Lcsc??"","缺 "+r.Missing,r.Reference)));
  }
  void CopyBuy(){ Clipboard.SetText(BuyList());Say("确定的缺料项已复制；估算、待核对项不计入。"); }
  string ApplyRelease(){ if(consumed||release==null||release.Count==0)throw new InvalidOperationException("没有待确认的精确领料项。");
    lastBatch=store.Deduct(release);consumed=true;release=null;return lastBatch;
  }
  void Release(){
    if(release==null||release.Count==0)return;
    string preview=string.Join("\n",release.Take(10).Select(x=>{var p=store.GetPart(x.PartId);return p.Name+" · "+Locate(p)+"  −"+x.Quantity;}));
    if(release.Count>10)preview+="\n… 另有 "+(release.Count-10)+" 种";
    if(MessageBox.Show(this,"将扣减 "+release.Count+" 条已盘点的精确库存，共 "+release.Sum(x=>x.Quantity)+" 件。\n不足、估算、待核对项不会扣减。\n\n"+preview,"确认本次领料",MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes)return;
    ApplyRelease();RefreshResults();Say("本次领料已记录；可撤销最近一批。");
  }
  void UndoLast(){
    var batch=RecentBatch();if(batch==null)return;
    if(MessageBox.Show(this,"仅在关联库存未再改动时，恢复最近一次领料。","撤销领料",MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes)return;
    store.Undo(batch);lastBatch=null;InvalidatePlan();Say("库存已恢复，请重新对账。");
  }
 }
}


