using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Inventory.Bom;

namespace Inventory {
 internal sealed partial class Desk {
  sealed class CatCount {
   public string Name;public int Count;public Brush Paint;
  }
  sealed class DonutVisual:FrameworkElement {
   internal List<CatCount> Categories;
   internal Brush Track;
   internal int Total;
   internal DonutVisual(){SnapsToDevicePixels=true;}
   static Point PointFor(Point c,double r,double deg){
    double a=deg*Math.PI/180;return new Point(c.X+r*Math.Cos(a),c.Y+r*Math.Sin(a));
   }
   protected override void OnRender(DrawingContext dc){
    base.OnRender(dc);
    double d=Math.Min(ActualWidth,ActualHeight),r=d*.39,w=Math.Min(18,d*.16);
    if(d<40)return;
    var c=new Point(ActualWidth/2,ActualHeight/2);
    dc.DrawEllipse(null,new Pen(Track,w),c,r,r);
    if(Total<=0)return;
    if(Categories.Count==1){dc.DrawEllipse(null,new Pen(Categories[0].Paint,w),c,r,r);return;}
    double angle=-90;
    foreach(var g in Categories) {
     double span=(double)g.Count*360/Total;
     double gap=Math.Min(3.3,span*.21);
     double a=angle+gap/2,end=angle+span-gap/2;
     var path=new StreamGeometry();using(var p=path.Open()){
      p.BeginFigure(PointFor(c,r,a),false,false);
      p.ArcTo(PointFor(c,r,end),new Size(r,r),0,end-a>180,SweepDirection.Clockwise,true,false);
     }
     path.Freeze();dc.DrawGeometry(null,new Pen(g.Paint,w),path);angle+=span;
    }
   }
  }
  List<PlanLine> demoPlanCache;
  UIElement CategoryPanel(List<Part> records){
   var parts=records.GroupBy(x=>x.CatalogId).Select(g=>g.First()).ToList();
   var panel=new DockPanel();
   Dock(panel,SectionTitle("库存分类统计",null,"分类环按在库记录数，不按件数。"),System.Windows.Controls.Dock.Top);
   Dock(panel,GraphRule(),System.Windows.Controls.Dock.Top);
   var ordered=parts.GroupBy(DisplayCat).OrderByDescending(x=>x.Count()).ThenBy(x=>x.Key,StringComparer.Ordinal).ToList();
   var groups=ordered.Take(5).Select(x=>new CatCount{Name=x.Key,Count=x.Count(),Paint=CatPaint(x.Key)}).ToList();
   if(ordered.Count>5)groups.Add(new CatCount{Name="其他",Count=ordered.Skip(5).Sum(x=>x.Count()),Paint=Graph("#9BA9C1","#7B87A1")});
   dashboardRingSum=groups.Sum(g=>g.Count);
   var grid=new Grid{Margin=Gap(8,5,9,5),VerticalAlignment=VerticalAlignment.Center};
   grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(122)});grid.ColumnDefinitions.Add(new ColumnDefinition());
   var donut=new DonutVisual{Categories=groups,Total=parts.Count,Track=line,Width=114,Height=114};
   var ring=new Grid{Width=116,Height=116,Children={donut},HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
   var central=new StackPanel{HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
   var num=OneLine(CountOf(parts.Count),parts.Count>9999?16:21,ink,true);num.HorizontalAlignment=HorizontalAlignment.Center;
   var unit=Txt("种",10.5,muted);unit.HorizontalAlignment=HorizontalAlignment.Center;
   central.Children.Add(num);central.Children.Add(unit);ring.Children.Add(central);
   System.Windows.Automation.AutomationProperties.SetName(ring,"分类环图，共 "+parts.Count+" 个库存记录");
   Column(grid,ring,0);
   var legend=new StackPanel{VerticalAlignment=VerticalAlignment.Center,Margin=Gap(7,0,0,0)};
   if(parts.Count==0)legend.Children.Add(Txt("添加器件后会出现分类占比。",12,muted));
   int[] shown=groups.Select(x=>parts.Count>0?(int)Math.Floor(100d*x.Count/parts.Count):0).ToArray();
   if(groups.Count>0) {
    int remainder=100-shown.Sum();
    foreach(var i in Enumerable.Range(0,groups.Count).OrderByDescending(i=>100d*groups[i].Count/parts.Count-shown[i]).Take(remainder).ToArray())shown[i]++;
   }
   for(int i=0;i<groups.Count;i++){
    var g=groups[i];var r=new DockPanel{MinHeight=16.5};
    var val=OneLine(CountOf(g.Count),11,ink,true);val.Width=33;val.TextAlignment=TextAlignment.Right;
    Dock(r,val,System.Windows.Controls.Dock.Right);
    var pct=OneLine(shown[i]+"%",10.5,muted);pct.Width=32;pct.TextAlignment=TextAlignment.Right;
    Dock(r,pct,System.Windows.Controls.Dock.Right);
    Dock(r,new Border{Background=g.Paint,Width=8,Height=8,CornerRadius=new CornerRadius(3),Margin=Gap(0,0,5,0),VerticalAlignment=VerticalAlignment.Center},System.Windows.Controls.Dock.Left);
    r.Children.Add(OneLine(g.Name,11,ink));
    legend.Children.Add(r);
   }
   Column(grid,legend,1);panel.Children.Add(grid);return Card(panel,new Thickness(0));
  }
  Border ResultPill(string label,int count,Brush paint,Brush fill){
   var s=new StackPanel{Margin=Gap(6,4,6,4)};
   s.Children.Add(OneLine(count.ToString(CultureInfo.CurrentCulture),16,paint,true));
   s.Children.Add(OneLine(label,10,paint));
   return new Border{Background=fill,CornerRadius=new CornerRadius(5),Child=s,Margin=Gap(0,0,5,0)};
  }
  UIElement BomDashboard(List<Part> parts,Action beforeOpen=null){
   var card=new DockPanel();
   Dock(card,SectionTitle("BOM 配料"),System.Windows.Controls.Dock.Top);
   Dock(card,GraphRule(),System.Windows.Controls.Dock.Top);
   var shell=new DockPanel{Margin=Gap(8,6,8,5)};
   bool sample=demo&&result==null&&bomPath.Length==0&&String.IsNullOrWhiteSpace(bomText);
   var plan=sample?(demoPlanCache??(demoPlanCache=BuildPlan(BomParser.ParseText(DemoBom),1,parts))):result;
   var button=GAction(plan==null?"导入 BOM":sample?"查看演示配料":"查看配料详情","arrow",delegate{
    if(beforeOpen!=null)beforeOpen();
    ShowPage("bom");
    if(sample&&bomPath.Length==0&&String.IsNullOrWhiteSpace(bomText)){bomInput.Text=DemoBom;Compute();}
   },1);
   button.MinHeight=32;button.Padding=Gap(7,3,7,3);button.Margin=Gap(0,7,0,0);
   button.Style=(Style)FindResource("Primary");
   button.Background=C("#F5AA42");button.BorderBrush=C("#F5AA42");
   button.Content=GlyphLabel("arrow",plan==null?"导入 BOM":sample?"查看演示配料":"查看配料详情",C("#121821"),12,true);
   dashboardBomAction=button;
   Dock(shell,button,System.Windows.Controls.Dock.Bottom);
   if(plan==null){
    var empty=new StackPanel{VerticalAlignment=VerticalAlignment.Center,Margin=Gap(4,0,4,0)};
    empty.Children.Add(OneLine("还没有对账结果",13,ink,true));
    empty.Children.Add(Txt("导入清单后，分开查看缺料和待人工核对。",11,muted));
    shell.Children.Add(empty);
   }else{
    var tally=plan.Where(l=>l.Status!="Skipped").ToList();
    int enough=tally.Count(x=>Matches(x,3)), missing=tally.Count(x=>Matches(x,1)), review=tally.Count(x=>Matches(x,2));
    var text=(sample?"示例 BOM · 7 行":String.IsNullOrWhiteSpace(bomPath)?"本次粘贴 BOM":System.IO.Path.GetFileName(bomPath));
    var intro=new DockPanel{Margin=Gap(0,0,0,4)};
    var symbol=new Border{Child=Mark("doc",Cyan,20),Background=HeaderFill,CornerRadius=new CornerRadius(4),Width=27,Height=30,Margin=Gap(0,0,7,0)};
    Dock(intro,symbol,System.Windows.Controls.Dock.Left);
    var label=new StackPanel();label.Children.Add(OneLine(text,11.8,ink,true));
    label.Children.Add(OneLine("装配 "+tally.Count+" 行  ·  需求 "+tally.Sum(x=>(long)x.Required)+" 件"+(consumed?"  ·  结果已领料":""),10.2,muted));intro.Children.Add(label);
    Dock(shell,intro,System.Windows.Controls.Dock.Top);
    var pills=Slots(1,1,1);
    Column(pills,ResultPill("库存足够",enough,Good,C("#DBEFE7")),0);
    Column(pills,ResultPill("明确缺料",missing,Danger,C("#FCEDEA")),1);
    Column(pills,ResultPill("待人工核对",review,Accent,C("#F7F2E8")),2);
    Dock(shell,pills,System.Windows.Controls.Dock.Top);
    var progress=new DockPanel{Margin=Gap(1,5,2,0)};
    var display=OneLine("库存足够 "+enough+"/"+tally.Count,9.5,muted);display.Margin=Gap(7,0,0,0);
    Dock(progress,display,System.Windows.Controls.Dock.Right);
    Grid track=Slots(Math.Max(.0001,enough),Math.Max(.0001,tally.Count-enough));
    track.Height=5;track.VerticalAlignment=VerticalAlignment.Center;
    var back=new Border{Background=line,CornerRadius=new CornerRadius(3)};Grid.SetColumnSpan(back,2);track.Children.Add(back);
    if(enough>0)Column(track,new Border{Background=Good,CornerRadius=new CornerRadius(3)},0);
    progress.Children.Add(track);Dock(shell,progress,System.Windows.Controls.Dock.Top);
    shell.Children.Add(new Border());
   }
   card.Children.Add(shell);return Card(card,new Thickness(0));
  }
  void ShowStatistics(){
   var d=Dialog("库存分类和准备情况",690,560);
   var parts=store.ListParts();
   var sections=new StackPanel{Margin=new Thickness(12)};
   var chart=CategoryPanel(parts);
   var bom=BomDashboard(parts,d.Close);
   ((FrameworkElement)chart).MinHeight=155;
   ((FrameworkElement)bom).MinHeight=158;
   ((FrameworkElement)bom).Margin=Gap(0,8,0,0);
   sections.Children.Add(chart);sections.Children.Add(bom);
   d.Content=new ScrollViewer{Content=sections,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};d.ShowDialog();
  }
  sealed class IssueView {
   public string Batch{get;set;}
   public string Name{get;set;}
   public string Stamp{get;set;}
   public string Amount{get;set;}
   public string Result{get;set;}
   public bool Undone{get;set;}
  }
  List<IssueView> ReadIssueFeed(int limit){
   const string sql=@"SELECT o.batch_id as batch, MAX(o.id) AS seq, MAX(o.ts) AS at, COUNT(*) AS lines,
                       -SUM(o.delta) AS units, MAX(o.undone) AS restored, MIN(p.name) AS name
                      FROM oplog o LEFT JOIN part p ON p.id=o.part_id
                      WHERE o.action='rewrite_deduct' AND o.batch_id IS NOT NULL AND o.delta<0
                      GROUP BY o.batch_id ORDER BY seq DESC LIMIT ?";
   return store.Query(sql,limit).Select(r=>{
    int rows=Convert.ToInt32(r["lines"]),restored=Convert.ToInt32(r["restored"]);
    string name=Convert.ToString(r["name"]),raw=Convert.ToString(r["at"]);
    DateTimeOffset stamp;
    if(DateTimeOffset.TryParse(raw,CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal,out stamp))raw=stamp.ToLocalTime().ToString("MM-dd HH:mm",CultureInfo.CurrentCulture);
    return new IssueView{Batch=Convert.ToString(r["batch"]),Name=(name.Length==0?"库存记录":name)+(rows>1?" 等 "+rows+" 项":""),
      Stamp=raw,Amount=CountOf(Convert.ToInt64(r["units"]))+" 件",Result=restored==0?"已领料":"已撤销",Undone=restored!=0};
   }).ToList();
  }
  UIElement RecentFeed(bool full){
   if(full){
    var data=ReadIssueFeed(300);
    var body=new DockPanel{Margin=Gap(0,1,0,0)};
    var foot=OneLine(data.Count==300?"仅显示最近 300 个领料批次。":"仅显示本应用中确认的领料批次；入库和编辑尚未写入流水。",11,muted);
    foot.Margin=Gap(10,7,8,7);Dock(body,foot,System.Windows.Controls.Dock.Bottom);
    if(data.Count==0)body.Children.Add(Txt("还没有领料记录。在 BOM 对账确认领料后会显示。",13,muted));
    else {
     var table=Table("批次时间|Stamp|.9*","物料|Name|1.65*","领料数量|Amount|.7*","状态|Result|.68*");
     table.ItemsSource=data;body.Children.Add(table);
    }
    return Card(body,new Thickness(0));
   }
   var latest=ReadIssueFeed(3);
   var panel=new DockPanel();
   var more=Btn("查看流水",delegate{ShowPage("history");});more.Padding=Gap(6,1,6,1);more.MinHeight=22;more.FontSize=10.5;more.Foreground=Cyan;
   Dock(panel,SectionTitle("最近领料",more),System.Windows.Controls.Dock.Top);
   Dock(panel,GraphRule(),System.Windows.Controls.Dock.Top);
   var log=new StackPanel{Margin=Gap(8,4,8,5)};
   if(latest.Count==0){var e=Txt("还没有领料记录。",11,muted);e.Margin=Gap(2,5,0,0);log.Children.Add(e);}
   foreach(var record in latest){
    var row=new DockPanel{MinHeight=27};
    var stamp=OneLine(record.Stamp,10.5,muted);stamp.Margin=Gap(5,0,0,0);Dock(row,stamp,System.Windows.Controls.Dock.Right);
    var badge=new Border{Child=Mark(record.Undone?"restore":"down",record.Undone?Accent:Cyan,14),
       Background=record.Undone?C("#F7F2E8"):C("#E1EEF5"),Width=19,Height=19,CornerRadius=new CornerRadius(7),Margin=Gap(1,0,5,0)};
    Dock(row,badge,System.Windows.Controls.Dock.Left);
    var description=record.Result+"  ·  "+record.Name+"  × "+record.Amount;
    row.Children.Add(OneLine(description,11.5,ink));log.Children.Add(row);
   }
   var state=OneLine("仅包含已经确认的领料批次",10,muted);state.Margin=Gap(10,4,8,5);
   Dock(panel,state,System.Windows.Controls.Dock.Bottom);
   panel.Children.Add(new ScrollViewer{Content=log,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
   return Card(panel,new Thickness(0));
  }
  void DrawHistoryPage(){
   var work=Work("操作历史","库存流水","记录入库、出库、退料、转移、盘点调整及归档。旧版没有记录过的操作不会补造。",
    GAction("打开 BOM","doc",delegate{ShowPage("bom");}));
   work.Children.Add(MovementFeed(true));
  }
  void SeedGraphiteFeed(){
   var data=store.ListParts();
   var first=data.First(x=>x.Value=="100nF");
   store.Deduct(new[]{new StockChange{PartId=first.Id,ExpectedRevision=first.Revision,ExpectedBalance=first.QtyExact.GetValueOrDefault(),Quantity=4}});
   var second=data.First(x=>x.Value=="10k");
   var batch=store.Deduct(new[]{new StockChange{PartId=second.Id,ExpectedRevision=second.Revision,ExpectedBalance=second.QtyExact.GetValueOrDefault(),Quantity=2}});
   store.Undo(batch);
  }
 }
}
