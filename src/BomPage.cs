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
  string bomText="", bomPath="", buildCount="1", spareCount="0";
  List<PlanLine> result;
  List<BomLine> bomCache;
  List<StockChange> release;
  bool consumed;
  TextBox bomInput;
  ComboBox resultFilter;
  DataGrid resultTable;
  TextBlock summary, resultDetail, resultEmpty;
  Expander importExpander;
  Button exportBuyButton, releaseButton, copyButton, undoButton, computeButton;
  static readonly string[] FilterLabels={"全部","需采购","待核对","库存够用","不装"};
  readonly HashSet<PlanLine> reviewedRows=new HashSet<PlanLine>();
  sealed class ResultRow {
    public PlanLine Line;
    public string Status {get{return IsBomStale(Line)?"待盘点":State(Line.Status);}}
    public string Name {get{return new[]{Line.Bom.Value,Line.Bom.Name,Line.Bom.Mpn,Line.Bom.Lcsc}.FirstOrDefault(s=>!string.IsNullOrWhiteSpace(s))??"未命名";}}
    public string Package {get{return Line.Bom.Package??"—";}}
    public string Reference {get{return Line.Bom.Reference??"—";}}
    public string Required {get{return Line.Bom.DoNotPlace?"—":Line.Required.ToString();}}
    public string Missing {get{return Line.Shortage.HasValue&&!IsBomStale(Line)?Line.Shortage.ToString():"—";}}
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
  void InvalidatePlan(){reviewedRows.Clear();result=null;release=null;if(resultTable!=null)RefreshResults();}
  void DrawBom() {
    var work=Work("02  /  BILL OF MATERIALS","BOM 备料","导入清单，核对库存，再处理明确缺料。检查不会扣减库存。");
    var inputPanel=new DockPanel();
    var commands=new WrapPanel{Margin=Gap(0,0,0,8)};
    var fileBtn=Btn("打开文件",ChooseBom);fileBtn.ToolTip="CSV、TSV、XLSX；也可把文件拖到输入框";
    columnMapButton=Btn("调整列",OpenCurrentMapping);
    var clear=Btn("清空",delegate{bomPath="";manuallyMappedText=false;bomCache=null;bomInput.IsReadOnly=false;bomInput.Clear();InvalidatePlan();Say("输入已清空");});
    computeButton=Btn("检查库存",Compute,true);
    var builds=new TextBox{Text=buildCount,Width=60,ToolTip="1–10000 块"};
    System.Windows.Automation.AutomationProperties.SetName(builds,"生产板数");
    builds.TextChanged+=delegate{buildCount=builds.Text;InvalidatePlan();};
    var spares=new TextBox{Text=spareCount,Width=53,ToolTip="每个装配 BOM 行额外准备的件数，不按板数累乘。"};
    System.Windows.Automation.AutomationProperties.SetName(spares,"每行额外备料");
    spares.TextChanged+=delegate{spareCount=spares.Text;InvalidatePlan();};
    foreach(FrameworkElement item in new FrameworkElement[]{fileBtn,columnMapButton,clear,Txt("板数",12,muted,true),builds,Txt("每行备料",11,muted,true),spares,computeButton}){
      item.Margin=Gap(0,0,8,4);commands.Children.Add(item);
    }
    Dock(inputPanel,commands,System.Windows.Controls.Dock.Top);
    bomInput=new TextBox{Text=bomPath==""?bomText:"已加载："+Path.GetFileName(bomPath)+"\n清空后可改为粘贴。",
      IsReadOnly=bomPath!="",AcceptsReturn=true,AcceptsTab=false,TextWrapping=TextWrapping.NoWrap,
      VerticalContentAlignment=VerticalAlignment.Top,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
      HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,Height=75,AllowDrop=true};
    System.Windows.Automation.AutomationProperties.SetName(bomInput,"带表头的 BOM 文本");
    bomInput.TextChanged+=delegate{if(bomPath==""){bomText=bomInput.Text;manuallyMappedText=false;bomCache=null;InvalidatePlan();}};
    bomInput.PreviewDragOver+=delegate(object sender,DragEventArgs e){if(e.Data.GetDataPresent(DataFormats.FileDrop)){e.Effects=DragDropEffects.Copy;e.Handled=true;}};
    bomInput.Drop+=delegate(object sender,DragEventArgs e){if(e.Data.GetDataPresent(DataFormats.FileDrop)){e.Handled=true;var a=(string[])e.Data.GetData(DataFormats.FileDrop);Guard(delegate{if(a.Length!=1)throw new FormatException("请每次只拖入一个 BOM 文件。");ReadBomSource(a[0]);});}};
    var entry=new Grid();entry.Children.Add(bomInput);
    var prompt=Txt("把带表头的 BOM 粘贴到这里，或将文件拖入。",12,muted);prompt.VerticalAlignment=VerticalAlignment.Top;
    prompt.Margin=Gap(11,9,0,0);prompt.IsHitTestVisible=false;entry.Children.Add(prompt);
    bomInput.TextChanged+=delegate{prompt.Visibility=bomInput.Text.Length==0?Visibility.Visible:Visibility.Collapsed;};
    prompt.Visibility=bomInput.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
    inputPanel.Children.Add(entry);
    importExpander=new Expander{Header="01  导入 BOM 与设置板数",IsExpanded=result==null,Content=inputPanel,Foreground=ink};inputPanel.Margin=Gap(0,8,0,0);
    var importCard=Card(importExpander,Gap(12,8,12,8));importCard.Margin=Gap(0,0,0,8);Dock(work,importCard,System.Windows.Controls.Dock.Top); if(compact){importCard.Padding=Gap(8,5,8,5);importCard.Margin=Gap(0,0,0,4);}

    var filters=new WrapPanel{Margin=Gap(0,0,0,4)};
    resultFilter=new ComboBox{ItemsSource=FilterLabels,SelectedIndex=0,Width=112,Margin=Gap(0,0,7,4)};
    System.Windows.Automation.AutomationProperties.SetName(resultFilter,"对账结果筛选");
    filters.Children.Add(resultFilter);
    foreach(var flag in new[]{1,2}){
      int index=flag;
      var b=Btn(flag==1?"只看缺料":"只看待核对",delegate{resultFilter.SelectedIndex=index;resultTable.Focus();});
      b.Margin=Gap(0,0,7,4);filters.Children.Add(b);
    }
    var review=Btn("查看选中项",delegate{var r=resultTable.SelectedItem as ResultRow;if(r!=null)OpenBomReview(r);});review.Margin=Gap(0,0,5,4);review.IsEnabled=false;filters.Children.Add(review);
    summary=Txt("",11,muted);summary.Margin=Gap(0,0,0,4);
    var resultHeader=new StackPanel();if(!compact)resultHeader.Children.Add(Txt("02  核对结果",13,ink,true));if(compact){summary.Margin=Gap(4,0,0,1);filters.Children.Add(summary);}resultHeader.Children.Add(filters);if(!compact)resultHeader.Children.Add(summary);
    Dock(work,resultHeader,System.Windows.Controls.Dock.Top);

    var actions=new WrapPanel{Margin=Gap(0,4,0,0)};
    copyButton=Btn("复制采购清单",CopyBuy);
    exportBuyButton=Btn("导出采购清单",ExportBuy);
    releaseButton=Btn("确认领料",Release,true);
    undoButton=Btn("撤销领料",UndoLast);
    foreach(var b in new[]{copyButton,exportBuyButton,releaseButton,undoButton}){b.Margin=Gap(0,0,7,2);actions.Children.Add(b);}
    var actionPanel=new StackPanel();if(!compact)actionPanel.Children.Add(Txt("03  采购与领料",13,ink,true));actionPanel.Children.Add(actions);
    var actionCard=Card(actionPanel,Gap(11,6,11,6));actionCard.Margin=Gap(0,compact?4:8,0,0);Dock(work,actionCard,System.Windows.Controls.Dock.Bottom);

    if(shortWindow){
      // At minimum height, editing the BOM and reviewing its result use the same space.
      Action syncPanels=delegate{
        resultHeader.Visibility=actionCard.Visibility=importExpander.IsExpanded?Visibility.Collapsed:Visibility.Visible;
      };
      importExpander.Expanded+=delegate{syncPanels();};
      importExpander.Collapsed+=delegate{syncPanels();};
      syncPanels();
    }
    resultTable=Table("结果|Status|1.0*|strong","物料|Name|1.6*","封装|Package|.66*","位号|Reference|.82*","需求|Required|48","缺口|Missing|48","仓位 / 候选|Locations|1.04*");
    System.Windows.Automation.AutomationProperties.SetName(resultTable,"BOM 检查结果");
    var layer=new Grid();layer.Children.Add(resultTable);
    resultEmpty=Txt("",13,muted);resultEmpty.TextAlignment=TextAlignment.Center;resultEmpty.HorizontalAlignment=HorizontalAlignment.Center;
    resultEmpty.IsHitTestVisible=false;layer.Children.Add(resultEmpty);
    resultDetail=Txt("",12,muted);resultDetail.VerticalAlignment=VerticalAlignment.Top;
    var scroll=new ScrollViewer{Content=resultDetail,MaxHeight=103,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
    var details=new Expander{Header="选中行的匹配依据、仓位与数量",Foreground=ink,Content=scroll,IsExpanded=false};
    if(compact)resultTable.RowHeight=32;
    resultTable.MouseDoubleClick+=delegate{var r=resultTable.SelectedItem as ResultRow;if(r!=null)Guard(delegate{OpenBomReview(r);});};
    resultTable.PreviewKeyDown+=delegate(object sender,System.Windows.Input.KeyEventArgs e){
      if(e.Key==System.Windows.Input.Key.Enter&&resultTable.SelectedItem is ResultRow){e.Handled=true;Guard(delegate{OpenBomReview((ResultRow)resultTable.SelectedItem);});}
    };
    resultTable.SelectionChanged+=delegate{review.IsEnabled=resultTable.SelectedItem!=null;ShowBomDetail();};
    var panel=new DockPanel();var detailCard=Card(details,Gap(10,4,10,4));
    detailCard.Margin=Gap(0,5,0,0);if(!compact)Dock(panel,detailCard,System.Windows.Controls.Dock.Bottom);
    panel.Children.Add(Card(layer,new Thickness(0)));work.Children.Add(panel);
    resultFilter.SelectionChanged+=delegate {RefreshResults();};
    RefreshResults();
  }
  void ShowBomDetail() {
    if(resultDetail==null)return;
    var row=resultTable.SelectedItem as ResultRow;
    if(row==null){resultDetail.Text="选中一行查看；按 Enter 打开核对窗口。";return;}
    var l=row.Line;
    var b=new StringBuilder();
    b.AppendLine(row.Status+"  ·  "+row.Name+"  ·  "+row.Package+"  ·  位号 "+row.Reference+"  ·  需求 "+row.Required);
    if(IsBomStale(l))b.AppendLine("有库存记录未确认或已超过 180 天，请重新盘点，不进入领料和采购清单。");
    if(l.Status=="Ambiguous")b.AppendLine("仅供人工核对。请核对封装、耐压等规格后再更新物料对应关系；本行不扣库存。");
    if(reviewedRows.Contains(l))b.AppendLine("本次已人工查看。此标记不匹配替代料，也不改变领料结果。");
    if(l.Candidates.Count==0)b.Append("没有可显示的候选库存。");
    foreach(var x in l.Candidates.Take(20)){
      string q=x.Mode=="Exact"?x.Quantity+" 件":x.Mode=="Approximate"?"约 "+x.Quantity+" 件":"数量未知";
      b.AppendLine((x.Location??"未填位置")+"  ·  "+(x.Name??"")+"  ·  "+(x.Package??"")+"  ·  "+q+
        (String.IsNullOrWhiteSpace(x.Spec)?"":"  ·  "+x.Spec));
    }
    resultDetail.Text=b.ToString().TrimEnd();
  }
  void ChooseBom(){
    var d=new OpenFileDialog{Filter="BOM 文件 (*.csv;*.tsv;*.xlsx;*.txt)|*.csv;*.tsv;*.xlsx;*.txt",CheckFileExists=true,Multiselect=false};
    if(d.ShowDialog(this)==true)ReadBomSource(d.FileName);
  }
  void ReadBomSource(string p) {
    try{LoadBom(p);}
    catch(FormatException){MapBom(p,"");}
  }
  void LoadBom(string p) {
    var next=BomParser.ParseFile(p);
    bomCache=next;manuallyMappedText=false;bomPath=p;bomText="";InvalidatePlan();bomInput.IsReadOnly=true;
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
    return new StockItem{Id=checked((int)p.Id),CatalogId=p.CatalogId,Name=p.Name,Value=string.IsNullOrWhiteSpace(p.Value)?p.ValueNorm:p.Value,Package=p.Package,
      Spec=(p.Spec??"")+(p.VoltageMax.HasValue?" "+p.VoltageMax.Value+"V":""),Mpn=(p.Category=="电阻"||p.Category=="电容")?null:(p.Value??p.Name),Lcsc=v.Success?v.Value:null,
      Quantity=(int)Math.Min(int.MaxValue,Math.Max(0L,p.QtyMode=="exact"?(p.QtyExact??0):p.QtyMode=="approx"?(p.QtyApprox??0):0)),
      Mode=p.QtyMode=="exact"&&p.QtyExact.HasValue?"Exact":p.QtyMode=="approx"&&p.QtyApprox.HasValue?"Approximate":"Existence",Location=Locate(p),
      LastConfirmed=DateTime.TryParse(p.LastConfirmedAt,CultureInfo.InvariantCulture,DateTimeStyles.None,out last)?(DateTime?)last:null,Aliases=partNumbers};
  }
  void Compute(){
    InvalidatePlan(); int builds;
    if(!int.TryParse(buildCount,out builds)||builds<1||builds>10000)throw new FormatException("板数请填写 1－10000 的整数。");
    int spare;
    if(!Int32.TryParse(spareCount,out spare)||spare<0||spare>10000)throw new FormatException("每行备料应为 0－10000 的整数。");
    var source=bomPath==""&&!manuallyMappedText?BomParser.ParseText(bomInput.Text):bomCache;
    if(source==null||source.Count==0)throw new FormatException("没有可对账的物料，检查 BOM 表头和内容。");
    var parts=store.ListParts();
    foreach(var row in source)row.ExtraQuantity=row.DoNotPlace?0:spare;
    result=BuildPlan(source,builds,parts);
    consumed=false;
    release=Allocate(result,parts);
    RefreshResults();if(importExpander!=null)importExpander.IsExpanded=false;Say("对账完成，库存未改动");
  }
  List<PlanLine> BuildPlan(List<BomLine> source,int builds,List<Part> parts) {
    var ids=store.Query("SELECT part_id,field,pattern FROM alias").ToLookup(x=>Convert.ToInt64(x["part_id"]));
    var stocks=parts.Select(p=>ConvertStock(p,ids[p.Id].Select(x=>{
      var field=Convert.ToString(x["field"]).Trim().ToUpperInvariant();
      var pattern=Convert.ToString(x["pattern"]).Trim();
      if((field=="MPN"||field=="LCSC")&&!string.IsNullOrWhiteSpace(pattern))return field+":"+pattern;
      if(Vendor.IsMatch(pattern)&&Vendor.Match(pattern).Value==pattern)return "LCSC:"+pattern;
      return "";
    }).Where(x=>x!=""))).ToList();
    return BomMatcher.Plan(source,stocks,builds);
  }
  List<StockChange> Allocate(List<PlanLine> plan,IEnumerable<Part> all) {
    var lookup=all.ToDictionary(p=>p.Id);
    return plan.Where(p=>p.Status=="ExactAvailable" && !IsBomStale(p) && p.Allocations.All(a=>!IsStale(lookup[a.StockId]))).SelectMany(p=>p.Allocations).GroupBy(x=>x.StockId).Where(g=>!IsStale(lookup[g.Key])).Select(g=>{
      var r=lookup[g.Key];
      return new StockChange{PartId=r.Id,ExpectedRevision=r.Revision,ExpectedBalance=r.QtyExact??0,Quantity=g.Sum(x=>(long)x.Quantity)};
    }).ToList();
  }
  static bool IsBomStale(PlanLine l) {
    return (l.Status=="ExactAvailable"||l.Status=="ExactShortage")&&l.Candidates.Any(c=>c.Mode=="Exact"&&(!c.LastConfirmed.HasValue||c.LastConfirmed.Value<DateTime.Now.AddDays(-180)));
  }
  bool Matches(PlanLine l,int filter){
    if(filter==1)return l.Shortage.GetValueOrDefault()>0&&!IsBomStale(l);
    if(filter==2)return l.Status=="Ambiguous"||l.Status=="ExistsOnly"||l.Status.StartsWith("Approximate",StringComparison.Ordinal)||IsBomStale(l);
    if(filter==3)return l.Status=="ExactAvailable"&&!IsBomStale(l);
    if(filter==4)return l.Status=="Skipped";
    return true;
  }
  void RefreshResults() {
    resultTable.ItemsSource=result==null?null:result.Where(r=>Matches(r,resultFilter.SelectedIndex)).Select(r=>new ResultRow{Line=r}).ToList();
    summary.Text=result==null?"等待预览":result.Count+" 行  ·  "+result.Count(r=>Matches(r,1))+" 需采购  ·  "+result.Count(r=>Matches(r,2))+" 待核对";
    copyButton.IsEnabled=result!=null&&result.Any(r=>Matches(r,1));
    exportBuyButton.IsEnabled=copyButton.IsEnabled;
    resultEmpty.Text=result==null?"先导入 BOM，再点击「检查库存」。":"此筛选没有结果。";
    bool noRows=result==null||!result.Any(r=>Matches(r,resultFilter.SelectedIndex));
    resultEmpty.Visibility=noRows?Visibility.Visible:Visibility.Collapsed;
    resultTable.Visibility=noRows?Visibility.Collapsed:Visibility.Visible;
    ShowBomDetail();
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
  void ExportBuy() {
    if(result==null)return;
    var rows=result.Where(r=>Matches(r,1)).Select(r=>new ResultRow{Line=r}).ToList();
    if(rows.Count==0)return;
    var d=new SaveFileDialog{Filter="CSV 文件 (*.csv)|*.csv|Excel 表格 (*.xlsx)|*.xlsx",FileName="采购清单",DefaultExt=".csv",AddExtension=true,OverwritePrompt=false};
    if(d.ShowDialog(this)!=true)return;
    WriteBuyCsv(d.FileName,rows);Say("采购清单已导出（只含明确缺口）");
  }
  void WriteBuyCsv(string path,List<ResultRow> rows) {
    var export=new List<string[]>{new[]{"物料","制造商料号","立创料号","封装","规格","位号","需求数量","明确缺口"}};
    foreach(var r in rows){var p=r.Line.Bom;export.Add(new[]{r.Name,p.Mpn,p.Lcsc,p.Package,p.Spec,p.Reference,r.Required,r.Missing});}
    WriteTabularNew(path,export);
  }
  void CopyBuy(){ Clipboard.SetText(BuyList());Say("确定的缺料项已复制；估算、待核对项不计入。"); }
  string ApplyRelease(){ if(consumed||release==null||release.Count==0)throw new InvalidOperationException("没有待确认的精确领料项。");
    lastBatch=store.Deduct(release);consumed=true;release=null;return lastBatch;
  }
  void Release(){
    if(release==null||release.Count==0)return;
    string preview=string.Join("\n",release.Take(10).Select(x=>{var p=store.GetPart(x.PartId);return p.Name+" · "+Locate(p)+"  −"+x.Quantity;}));
    if(release.Count>10)preview+="\n… 另有 "+(release.Count-10)+" 种";
    if(MessageBox.Show(this,"将扣减 "+release.Count+" 条已盘点的精确库存，共 "+release.Sum(x=>x.Quantity)+" 件。\n不足、估算、待核对项不会扣减。\n\n"+preview,"确认本次领料",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
    ApplyRelease();InvalidateForStockChange();RefreshResults();Say("领料已记录；已清除旧的对账结果，请重新检查。");
  }
  void UndoLast(){
    var batch=RecentBatch();if(batch==null)return;
    if(MessageBox.Show(this,"仅在关联库存未再改动时，恢复最近一次领料。","撤销领料",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
    store.Undo(batch);lastBatch=null;InvalidateForStockChange();RefreshResults();Say("库存已恢复，请重新对账。");
  }
 }
}
