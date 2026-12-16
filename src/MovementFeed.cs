using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Inventory {
 internal sealed partial class Desk {
  sealed class TimelineItem {
   public string Batch{get;set;} public string Kind{get;set;} public string Stamp{get;set;}
   public string Summary{get;set;} public string Where{get;set;} public string Amount{get;set;}
   public string State{get;set;} public string RawAction{get;set;}
  }
  static string EventKind(string action){
   switch(action) {
    case "receive":return "入库";case "issue":return "出库";case "rewrite_deduct":return "BOM 领料";
    case "return":return "退料";case "adjust":return "调整";case "transfer_out":case "transfer_in":return "转移";
    case "relocate":return "位置调整";case "archive":return "归档";case "unarchive":return "恢复归档";
    default:return "其他";
   }
  }
  List<TimelineItem> Timeline(int limit) {
   const string supported="'receive','issue','rewrite_deduct','return','adjust','transfer_out','transfer_in','relocate','archive','unarchive'";
   string sql=@"SELECT o.id,o.batch_id,o.ts,o.action,o.delta,o.payload,o.undone,COALESCE(p.name,'') name
      FROM oplog o LEFT JOIN part p ON p.id=o.part_id WHERE o.action IN ("+supported+@") AND o.batch_id IN (
        SELECT batch_id FROM oplog WHERE action IN ("+supported+@") AND batch_id IS NOT NULL GROUP BY batch_id ORDER BY MAX(id) DESC LIMIT ?
      ) ORDER BY o.id DESC";
   var entries=store.Query(sql,limit);
   return entries.GroupBy(x=>Convert.ToString(x["batch_id"])).Select(rows=>{
    var first=rows.First();
    string action=Convert.ToString(first["action"]), raw=Convert.ToString(first["ts"]);
    DateTimeOffset parsed;if(DateTimeOffset.TryParse(raw,CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal,out parsed))
      raw=parsed.ToLocalTime().ToString("MM-dd HH:mm",CultureInfo.CurrentCulture);
    bool transfer=action=="transfer_in"||action=="transfer_out";
    var quantities=rows.Where(x=>!transfer||Convert.ToString(x["action"])=="transfer_in").Select(x=>x["delta"]).ToList();
    decimal sum=quantities.Where(x=>x!=null).Sum(x=>Convert.ToDecimal(x,CultureInfo.InvariantCulture));
    var amount=quantities.Any(x=>x==null)?(quantities.Any(x=>x!=null)?"口径混合":"—"):
      (transfer?sum.ToString("N0",CultureInfo.CurrentCulture):sum.ToString("+#,##0;-#,##0;0",CultureInfo.CurrentCulture))+" 件";
    var names=rows.Select(x=>Convert.ToString(x["name"])).Where(x=>!String.IsNullOrWhiteSpace(x)).Distinct().ToList();
    string name=names.Count==0?"库存记录":names[0]+(names.Count>1?" 等 "+names.Count+" 项":"");
    var places=rows.Reverse().Select(x=>InventoryStore.MovementLocation(Convert.ToString(x["payload"]))).Where(x=>x!=null).Distinct().ToList();
    string place=places.Count==0?"—":String.Join(transfer?" → ":" / ",places.Take(3)).Replace("(unassigned)","未记位置");
    return new TimelineItem{Batch=rows.Key,Kind=EventKind(action),Stamp=raw,Summary=name,Where=place,Amount=amount,
      RawAction=action,State=rows.All(x=>Convert.ToInt64(x["undone"])!=0)?"已撤销":"已登记"};
   }).ToList();
  }
  UIElement MovementFeed(bool full) {
   var panel=new DockPanel();
   if(full){
    var rows=Timeline(300);
    var bar=new DockPanel{Margin=Gap(9,5,9,5)};
    var filter=new ComboBox{ItemsSource=(new[]{"全部操作"}).Concat(rows.Select(x=>x.Kind).Distinct()).ToList(),SelectedIndex=0,Width=132,MinHeight=28};
    System.Windows.Automation.AutomationProperties.SetName(filter,"按库存变动类型筛选");
    Dock(bar,filter,System.Windows.Controls.Dock.Right);
    bar.Children.Add(OneLine("库存操作记录  /  最近 "+rows.Count+" 批",12,muted));
    Dock(panel,bar,System.Windows.Controls.Dock.Top);
    var table=Table("时间|Stamp|.9*","操作|Kind|.73*","物料|Summary|1.5*","当时位置|Where|1.3*","变化|Amount|.81*","状态|State|.7*");
    table.RowHeight=33;table.ItemsSource=rows;
    filter.SelectionChanged+=delegate{table.ItemsSource=filter.SelectedIndex==0?rows:rows.Where(x=>x.Kind==(string)filter.SelectedItem).ToList();};
    var info=OneLine("位置为发生时的记录；旧版没有保存位置时显示「—」。数量口径混合时不合计。",10.5,muted);
    info.Margin=Gap(9,4,7,5);Dock(panel,info,System.Windows.Controls.Dock.Bottom);
    if(rows.Count==0){var empty=Txt("新增、入库、领料或转移后，这里会记录真实的库存变化。",13,muted);empty.HorizontalAlignment=HorizontalAlignment.Center;panel.Children.Add(empty);}
    else panel.Children.Add(table);
    return Card(panel,new Thickness(0));
   }
   var more=Btn("查看流水",delegate{ShowPage("history");});more.MinHeight=23;more.Padding=Gap(6,1,6,1);more.Foreground=Cyan;more.FontSize=10.5;
   Dock(panel,SectionTitle("最近操作",more),System.Windows.Controls.Dock.Top);
   Dock(panel,GraphRule(),System.Windows.Controls.Dock.Top);
   var list=new StackPanel{Margin=Gap(9,4,8,5)};
   foreach(var record in Timeline(3)){
    var lineRow=new DockPanel{MinHeight=26};
    var stamp=OneLine(record.Stamp,10,muted);stamp.Margin=Gap(5,0,0,0);
    Dock(lineRow,stamp,System.Windows.Controls.Dock.Right);
    string key=record.State=="已撤销"?"restore":record.Kind=="入库"||record.Kind=="退料"?"in":record.Kind=="转移"?"arrow":"down";
    var badge=new Border{Child=Mark(key,record.State=="已撤销"?Accent:record.Kind=="入库"?Good:Cyan,15),Background=HeaderFill,
      Width=20,Height=20,CornerRadius=new CornerRadius(6),Margin=Gap(0,0,6,0)};
    Dock(lineRow,badge,System.Windows.Controls.Dock.Left);
    var label=OneLine(record.Kind+"  ·  "+record.Summary+"  "+record.Amount+(record.State=="已撤销"?"  已撤销":""),11.2,ink);
    label.ToolTip=record.Kind+" · "+record.Summary+" · "+record.Amount+" · "+record.Where;
    lineRow.Children.Add(label);list.Children.Add(lineRow);
   }
   if(list.Children.Count==0)list.Children.Add(Txt("暂无库存流水。",11,muted));
   panel.Children.Add(new ScrollViewer{Content=list,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
   return Card(panel,new Thickness(0));
  }
 }
}
