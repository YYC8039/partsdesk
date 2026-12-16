using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace Inventory {
 internal sealed partial class Desk {
  void DrawData() {
    var work=Work("03  /  DATA & BACKUP","数据与备份","库存保存在这台电脑。旧库只读复制，备份和导出均由你选择保存位置。");
    var body=new StackPanel();
    var g=new Grid();g.ColumnDefinitions.Add(new ColumnDefinition());g.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(13)});g.ColumnDefinitions.Add(new ColumnDefinition());
    var a=DataCard("01  /  MIGRATE","复制旧库","选择旧版 data 目录里的 parts.db。保留器件、位置、别名和操作历史，不覆盖一个已有记录的新版数据库。","选择旧库…",ImportOld,true);
    var b=DataCard("02  /  SNAPSHOT","创建备份","保存 SQLite 完整副本。用于换电脑或回到备份时间点。","保存备份…",Backup,false);
    var c=DataCard("03  /  EXPORT","导出库存 CSV","用于 Excel 浏览和筛选。CSV 不含完整历史，不能代替数据库备份。","导出 CSV…",Export,false);
    var e=DataCard("04  /  STORAGE","本地数据库","新版与旧版独立保存。公开上传源码前，不要把任何数据库、截图原件或备份一起上传。","复制数据路径",delegate{PathCopy(database);},false);
    g.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});g.RowDefinitions.Add(new RowDefinition{Height=new GridLength(13)});g.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
    g.Children.Add(a);Grid.SetColumn(b,2);g.Children.Add(b);Grid.SetRow(c,2);g.Children.Add(c);Grid.SetColumn(e,2);Grid.SetRow(e,2);g.Children.Add(e);
    body.Children.Add(g);
    var reminder=Txt("说明：旧版扣减历史会保留；「撤销最近领料」只处理在拾件中产生且仍可撤销的批次。",12,muted);reminder.Margin=Gap(0,14,0,0);body.Children.Add(reminder);
    work.Children.Add(new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
  }
  Border DataCard(string index,string name,string desc,string action,Action run,bool primary) {
    var content=new StackPanel();
    content.Children.Add(Txt(index,11,leaf,true));var title=Txt(name,20,ink,true);title.Margin=Gap(0,6,0,4);content.Children.Add(title);
    var para=Txt(desc,13,muted);para.MinHeight=45;content.Children.Add(para);
    var button=Btn(action,run,primary);button.HorizontalAlignment=HorizontalAlignment.Left;button.Margin=Gap(0,10,0,0);content.Children.Add(button);
    return Card(content,Gap(16,14,16,13));
  }
  void ImportOld() {
    if(demo)throw new InvalidOperationException("演示环境不允许导入真实数据。请运行主程序。");
    var d=new OpenFileDialog{Filter="SQLite 数据库 (*.db;*.sqlite;*.sqlite3)|*.db;*.sqlite;*.sqlite3|所有文件 (*.*)|*.*",CheckFileExists=true,Multiselect=false};
    if(d.ShowDialog(this)!=true)return;
    if(MessageBox.Show(this,"只读复制旧 SQLite 库到新版。旧库保持原样。继续？","迁移旧库",MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes)return;
    CopyLegacy(d.FileName);
    stockScope="全部";stockQuery="";ShowPage("stock");Say("迁移完成，旧库未改动");
  }
  internal void CopyLegacy(string source) {
    if(string.Equals(Path.GetFullPath(source),Path.GetFullPath(database),StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("不能把新版数据库迁移到自己。");
    if(store.ListParts(true).Count!=0||store.Query("SELECT id FROM oplog LIMIT 1").Count!=0||store.Query("SELECT id FROM alias LIMIT 1").Count!=0)
      throw new InvalidOperationException("新版已经有记录，不会覆盖。请先备份，并保留两个版本的原始文件。");
    string stage=Path.Combine(Path.GetDirectoryName(database),"migration-"+Guid.NewGuid().ToString("N")+".db");
    string pre=Path.Combine(Path.GetDirectoryName(database),"empty-before-migration-"+Guid.NewGuid().ToString("N")+".db");
    try{
      InventoryStore.Migrate(source,stage);
      store.Dispose();
      try{File.Replace(stage,database,pre); }
      finally{store=new InventoryStore(database);}
    } finally {if(File.Exists(stage))File.Delete(stage);}
  }
  bool IsActiveFile(string path){return string.Equals(Path.GetFullPath(path),Path.GetFullPath(database),StringComparison.OrdinalIgnoreCase);}
  void Backup() {
    var d=new SaveFileDialog{FileName="partsdesk-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".db",Filter="SQLite 完整副本 (*.db)|*.db",AddExtension=true,OverwritePrompt=true};
    if(d.ShowDialog(this)!=true)return;
    if(File.Exists(d.FileName)||IsActiveFile(d.FileName))throw new IOException("请选择一个新文件名，不覆盖已有数据库。");
    store.Backup(d.FileName);Say("完整备份已保存");
  }
  string Csv(string v) {v=v??"";var dangerous=v.TrimStart();if(dangerous.Length>0&&"=+-@".IndexOf(dangerous[0])>=0)v="'"+v;return "\""+v.Replace("\"","\"\"")+"\"";}
  void Export() {
    var d=new SaveFileDialog{FileName="partsdesk-"+DateTime.Now.ToString("yyyyMMdd")+".csv",Filter="CSV (*.csv)|*.csv",AddExtension=true,OverwritePrompt=true};
    if(d.ShowDialog(this)!=true)return;
    if(IsActiveFile(d.FileName)||!string.Equals(Path.GetExtension(d.FileName),".csv",StringComparison.OrdinalIgnoreCase))throw new IOException("只能导出 .csv，不覆盖数据库。");
    using(var w=new StreamWriter(d.FileName,false,new UTF8Encoding(true))){
      w.WriteLine("ID,名称,值,分类,封装,规格,额定电压,数量口径,精确库存,估算库存,盒号,格号,上次盘点,数量备注,备注,状态");
      foreach(var p in store.ListParts(true))w.WriteLine(string.Join(",",new[]{p.Id.ToString(),p.Name,p.Value,p.Category,p.Package,p.Spec,
        p.VoltageMax.ToString(),p.QtyMode,p.QtyExact.ToString(),p.QtyApprox.ToString(),p.Box,p.Slot,p.LastConfirmedAt,p.QtyNote,p.Note,p.Archived?"已归档":"在库"}.Select(Csv)));
    }
    Say("CSV 已导出");
  }
  void Seed() {
    string stamp=DateTime.Now.AddDays(-5).ToString("yyyy-MM-dd HH:mm:ss",CultureInfo.InvariantCulture);
    string stale=DateTime.Now.AddDays(-214).ToString("yyyy-MM-dd HH:mm:ss",CultureInfo.InvariantCulture);
    string[][] samples={
      new[]{"100nF 去耦电容","100nF","0603","电容","A","02","exact","120","X7R 25V"},
      new[]{"10µF 陶瓷电容","10uF","0805","电容","A","05","exact","14","X5R 25V"},
      new[]{"10k 上拉电阻","10k","0603","电阻","B","03","exact","84",""},
      new[]{"4.7k 电阻","4.7k","0603","电阻","B","06","approx","70","1%"},
      new[]{"100Ω 限流电阻","100Ω","0805","电阻","B","10","exact","4",""},
      new[]{"SS34 肖特基二极管","SS34","SMA","二极管","C","04","exact","3",""},
      new[]{"STM32G431RBT6","STM32G431RBT6","LQFP-64","控制器","D","02","presence","0",""},
      new[]{"AO3400A NMOS","AO3400A","SOT-23","MOSFET","E","05","exact","18",""},
      new[]{"USB Type-C 母座","TYPE-C","16P","连接器","F","08","exact","9",""},
      new[]{"绿色 LED","LED-GREEN","0603","LED","G","01","approx","29",""},
      new[]{"2.54mm 排针","HEADER-2.54","1x6","连接器","","","presence","0",""},
      new[]{"22µH 屏蔽电感","22uH","CD54","电感","C","12","exact","21",""},
      new[]{"1µF 陶瓷电容","1uF","0603","电容","A","07","exact","0",""}
    };
    foreach(var r in samples){int qty=int.Parse(r[7]);store.Add(new Part{Name=r[0],Value=r[1],ValueNorm=r[1],Package=r[2],Category=r[3],Box=r[4],Slot=r[5],QtyMode=r[6],
      QtyExact=r[6]=="exact"?(long?)qty:null,QtyApprox=r[6]=="approx"?(long?)qty:null,Spec=r[8],Note="",LastConfirmedAt=r[1]=="22uH"?stale:stamp});}
  }
  const string DemoBom="Value,Package,Qty,Designator,Spec,MPN\n100nF,0603,4,\"C1,C2,C3,C4\",X7R 25V,\n10uF,0805,2,\"C7,C8\",X5R 25V,\n4.7k,0603,6,\"R1,R2,R3,R4,R5,R6\",1%,\nSS34,SMA,5,\"D1,D2,D3,D4,D5\",,SS34\nAO3400A,SOT-23,2,\"Q1,Q2\",,AO3400A\n47nF,0603,3,\"C9,C10,C11\",,\nSTM32G431RBT6,LQFP-64,1,U1,,STM32G431RBT6";
  void Snapshot(string path) {SnapshotElement(root,path);}
  void SnapshotElement(FrameworkElement visualSource,string path) {
    UpdateLayout();
    visualSource.UpdateLayout();
    var size=new Size(visualSource.ActualWidth,visualSource.ActualHeight);
    var bmp=new RenderTargetBitmap((int)Math.Ceiling(size.Width),(int)Math.Ceiling(size.Height),96,96,PixelFormats.Pbgra32);
    var visual=new DrawingVisual();using(var dc=visual.RenderOpen()){dc.DrawRectangle(paper,null,new Rect(size));dc.DrawRectangle(new VisualBrush(visualSource),null,new Rect(size));}
    bmp.Render(visual);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bmp));
    using(var f=File.Create(path))encoder.Save(f);
  }
  internal void Verify(string directory) {
    Action<bool,string> test=(ok,name)=>{if(!ok)throw new InvalidOperationException("Check failed: "+name);};
    test(store.ListParts().Count==13,"synthetic startup count");
    test(Dark&&page=="workbench","default dark workbench entry");
    ShowPage("workbench");UpdateLayout();
    test(dashboardTable.Items.Count==13&&dashboardBulkAction.IsVisible,"workbench inventory and intake entry");
    if(dashboardContainsRail)test(dashboardRingSum==13&&dashboardBomAction.IsVisible&&dashboardContainsLocation,"data-backed category ring, BOM and locations");
    Snapshot(Path.Combine(directory,"graphite-workbench.png"));
    dashboardFilter.SelectedIndex=dashboardFilter.Items.IndexOf("电阻");
    test(dashboardTable.Items.Count==3&&dashboardTable.Items.Cast<DeskPart>().All(r=>r.Cat=="电阻"),"dashboard category filters actual rows");
    dashboardFilter.SelectedIndex=0;
    var feed=ReadIssueFeed(4);
    test(feed.Count==2&&feed[0].Undone&&!feed[1].Undone&&feed[1].Amount.StartsWith("4"),"activity includes only recorded deduction batches and authentic undo state");
    ShowPage("location");UpdateLayout();
    test(locationTree.Items.Count>0&&drawerButtons.Keys.Any(k=>k.Item1=="A"&&k.Item2=="05"),"location tree and drawers reflect actual box and slot");
    var targetDrawer=drawerButtons.Keys.Single(k=>k.Item1=="A"&&k.Item2=="05");
    drawerButtons[targetDrawer].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    test(selectedDrawer.Equals(targetDrawer),"drawer selection navigates location details");
    Snapshot(Path.Combine(directory,"graphite-location.png"));
    dashboardViewBox.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    test(page=="stock"&&stockViewTable.Items.Count==1&&((StockRow)stockViewTable.Items[0]).Item.Value=="10uF","location action filters exact pair");
    ClearLocationFilter();
    if(dashboardWide){
      ShowPage("workbench");dashboardBomAction.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
      test(page=="bom"&&result!=null&&result.Count==7,"workbench BOM CTA opens real preview workflow");
      bomInput.Clear();InvalidatePlan();bomText="";
    }
    ShowPage("stock");searchBox.Text="SS34";test(stockQuery=="SS34","inventory search entry");searchBox.Clear();stockSelection=0;ShowPage("stock");
    Snapshot(Path.Combine(directory,"inventory.png"));
    ShowPage("bom");UpdateLayout();
    test(importExpander.IsExpanded&&computeButton.IsVisible&&bomInput.ActualHeight>=50,"BOM input visible on initial load");
    Snapshot(Path.Combine(directory,"bom-import.png"));
    bomInput.Text=DemoBom;
    computeButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    test(result!=null&&result.Count==7,"real BOM button entry");
    test(result.Any(x=>x.Status=="ExactAvailable")&&result.Any(x=>x.Status=="ExactShortage")&&result.Any(x=>x.Status=="ApproximateEnough")&&result.Any(x=>x.Status=="NotFound")&&result.Any(x=>x.Status=="ExistsOnly"),"five distinct results: "+string.Join(",",result.Select(r=>r.Status)));
    test(BuyList().Contains("SS34")&&BuyList().Contains("47nF"),"shopping shortfall");
    UpdateLayout();
    test(resultTable.ActualHeight>=95&&copyButton.IsVisible&&releaseButton.IsVisible,"BOM result rows and actions remain visible");
    Snapshot(Path.Combine(directory,"bom.png"));
    var export=Path.Combine(directory,"synthetic-procurement.csv");
    WriteBuyCsv(export,result.Where(r=>Matches(r,1)).Select(r=>new ResultRow{Line=r}).ToList());
    var exported=File.ReadAllText(export);
    test(exported.Contains("SS34")&&exported.Contains("47nF")&&!exported.Contains("STM32G431"),"real purchase CSV serializer and definite shortage only");
    var found=resultTable.Items.Cast<ResultRow>().First(r=>r.Line.Status=="ExistsOnly");
    resultTable.SelectedItem=found;Exception reviewError=null;
    reviewProbe=(d,ack,choices)=>{try{
      var candidateLabel=choices.SelectionBoxItem as string;
      test(candidateLabel!=null&&candidateLabel.Contains("STM32G431RBT6")&&candidateLabel.Contains("02"),"candidate selector displays identity and bin");
      test(ack.IsEnabled,"manual review entry"); SnapshotElement((FrameworkElement)d.Content,Path.Combine(directory,"bom-review.png"));
      ack.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }catch(Exception e){reviewError=e;d.Close();}};
    try{OpenBomReview(found);}finally{reviewProbe=null;}
    if(reviewError!=null)throw reviewError;
    test(reviewedRows.Contains(found.Line)&&store.ListParts().Count==13,"manual review stays isolated and does not deduct");
    var chosen=release.Select(x=>new{Id=x.PartId,Before=x.ExpectedBalance,Qty=x.Quantity}).ToList();
    var handle=new System.Windows.Interop.WindowInteropHelper(this).Handle;
    int feedBefore=ReadIssueFeed(20).Count;
    NativeConfirmationProbe.EnterChoosesNo(handle,"确认本次领料",delegate{releaseButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));});
    test(!consumed&&ReadIssueFeed(20).Count==feedBefore&&chosen.All(x=>store.GetPart(x.Id).QtyExact==x.Before),"actual default Enter never deducts stock");
    string batch=ApplyRelease();test(chosen.All(x=>store.GetPart(x.Id).QtyExact==x.Before-x.Qty),"transactional issue");
    lastBatch=batch;RefreshResults();
    NativeConfirmationProbe.EnterChoosesNo(handle,"撤销领料",delegate{undoButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));});
    test(chosen.All(x=>store.GetPart(x.Id).QtyExact==x.Before-x.Qty),"actual default Enter never undoes stock");
    store.Undo(batch);lastBatch=null;test(chosen.All(x=>store.GetPart(x.Id).QtyExact==x.Before),"transactional undo");
    var intake=ParseIntake("2.2k,4,A:18,0603\n100nF,9,A:8,0603\ninvalid",true);
    test(intake.Count==3&&intake.Count(r=>r.Part!=null)==1,"bulk preview, skip duplicate, report bad input");
    var backup=Path.Combine(directory,"synthetic-backup.db");store.Backup(backup);test(File.Exists(backup),"backup");
    var target=Path.Combine(directory,"synthetic-migrated.db");InventoryStore.Migrate(backup,target);
    using(var migrated=new InventoryStore(target))test(migrated.ListParts().Count==13,"storage migration");
    ShowPage("data");Snapshot(Path.Combine(directory,"data.png"));
    Exception finderError=null;
    finderProbe=(dialog,query,grid,open)=>{try{
      query.Text="not-a-real-stock-code";
      test(!open.IsEnabled&&grid.Items.Count==0,"global finder empty state");
      query.Text="SS34 SMA";
      test(open.IsEnabled&&grid.Items.Count==1&&((StockRow)grid.SelectedItem).Location.Contains("04"),"global finder model, package and bin");
      SnapshotElement((FrameworkElement)dialog.Content,Path.Combine(directory,"finder.png"));
      open.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }catch(Exception e){finderError=e;if(dialog.IsVisible)dialog.Close();}};
    try{OpenFinder();}finally{finderProbe=null;}
    if(finderError!=null)throw finderError;
    test(page=="stock"&&store.GetPart(stockSelection).Value=="SS34","global finder selects matching item");
    stockQuery="";stockSelection=0;
    ShowPage("stock");Snapshot(Path.Combine(directory,"dark-inventory.png"));ToggleTheme();UpdateLayout();Snapshot(Path.Combine(directory,"light-inventory.png"));ToggleTheme();
    var device=PresentationSource.FromVisual(this).CompositionTarget.TransformToDevice;File.WriteAllText(Path.Combine(directory,"viewport.txt"),"Actual native DPI: "+Math.Round(device.M11*96)+", "+Math.Round(device.M22*96)+"; logical window: "+ActualWidth+"x"+ActualHeight+"; compact="+compact+"; system work area "+SystemParameters.WorkArea.Width+"x"+SystemParameters.WorkArea.Height);
    ShowPage("stock");Exception bulkError=null;
    var seedBefore=store.ListParts().Count;int rounds=0;
    bulkProbe=(d,input,preview,apply,grid)=>{try{
      rounds++;input.Text=@"8.2k,4,A:18,0603
8.2k,9,A:23,0603
100nF,7,A:17,0603
fault";
      preview.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
      var states=grid.Items.Cast<Intake>().Select(r=>r.Status).ToArray();
      test(states.SequenceEqual(new[]{"可新增","本批重复","库存冲突","格式错误"})&&apply.IsEnabled,"actual bulk preview action");
      test(store.ListParts().Count==seedBefore,"preview writes nothing");
      if(rounds==1){SnapshotElement((FrameworkElement)d.Content,Path.Combine(directory,"bulk.png"));d.Close();}
      else {apply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));if(d.IsVisible)throw new InvalidOperationException("Bulk confirmation did not close.");}
    }catch(Exception e){bulkError=e;if(d.IsVisible)d.Close();}};
    try{ShowPage("workbench");dashboardBulkAction.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));test(store.ListParts().Count==seedBefore,"cancel writes nothing");dashboardBulkAction.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));}
    finally{bulkProbe=null;}
    if(bulkError!=null)throw bulkError;
    test(store.ListParts().Count==seedBefore+1&&store.ListParts().Count(r=>r.Value=="8.2k")==1,"actual bulk confirmation adds only accepted row");
    File.WriteAllText(Path.Combine(directory,"verification.txt"),"PASS: default graphite workbench, authentic category and issue history, interactive exact location drill-down, data bootstrap, stock search, global finder empty and open, 5 BOM states, visible candidate identity and review, purchase CSV serialization, default Enter is No for real issue/undo dialogs, exact-only transaction, actual bulk preview/cancel/commit, backup, migration, light/dark and modal WPF captures.");
  }
 }
}
