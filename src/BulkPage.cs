using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Inventory {
 internal sealed partial class Desk {
  sealed class Intake {
   public string Name{get;set;} public string Value{get;set;} public string Package{get;set;}
   public string Location{get;set;} public string Result{get;set;} public string Status{get;set;}
   public Part Part; public ReceiptChange Change;
  }
  Action<Window, TextBox, Button, Button, DataGrid> bulkProbe;
  List<Intake> ParseIntake(string input,bool exact){return PlanIntake(TabularFiles.Parse(input),exact);}
  List<Intake> PlanIntake(List<TabularRow> source,bool exact){
   var result=new List<Intake>();var all=store.ListParts(true);
   var batch=new HashSet<string>(StringComparer.OrdinalIgnoreCase);var planned=new List<Part>();var replenished=new HashSet<long>();
   var existing=new HashSet<string>(all.Select(BulkKey),StringComparer.OrdinalIgnoreCase);
   Func<string,string> norm=x=>new string((x??"").Where(c=>!Char.IsWhiteSpace(c)&&c!='_'&&c!='-').Select(Char.ToLowerInvariant).ToArray());
   var keys=new[]{"name","value","qty","package","box","slot","location","action","id","spec","category"};
   var aliases=new[]{new[]{"名称","元件名称","物料","name"},new[]{"value","型号","值","值或型号","参数"},new[]{"qty","quantity","数量","入库数量"},new[]{"package","footprint","封装"},new[]{"box","盒号"},new[]{"slot","格号"},new[]{"location","位置","库位"},new[]{"action","操作"},new[]{"id","库存id","记录id"},new[]{"spec","规格"},new[]{"category","分类"}};
   var cols=new Dictionary<string,int>();int skip=0;
   if(source.Count>0){
    for(int i=0;i<keys.Length;i++)for(int j=0;j<source[0].Cells.Length;j++)if(aliases[i].Contains(norm(source[0].At(j)))){
     if(cols.ContainsKey(keys[i]))throw new FormatException("第 "+source[0].Number+" 行：字段重复 "+source[0].At(j));
     cols[keys[i]]=j;
    }
    if(cols.ContainsKey("qty")){if(source[0].Error!=null)throw new FormatException(source[0].Error);skip=1;}
    else if(cols.Count>=2)throw new FormatException("未找到「数量」列。");
    else cols.Clear();
   }
   foreach(var x in source.Skip(skip)){
    var row=new Intake{Name=x.Number.ToString(),Status="格式错误",Result="",Value=""};result.Add(row);
    if(x.Error!=null){row.Result=x.Error;continue;}
    Func<string,string> get=k=>cols.ContainsKey(k)?x.At(cols[k]):"";
    var name=get("name");var value=cols.Count==0?x.At(0):get("value");
    var qtyText=cols.Count==0?x.At(1):get("qty");var loc=cols.Count==0?x.At(2):get("location");
    var pkg=cols.Count==0?x.At(3):get("package");
    var box=get("box");var slot=get("slot");
    if(loc.Length>0){var parts=loc.Split(new[]{':','：'},2);if(parts.Length==2){box=parts[0].Trim();slot=parts[1].Trim();}else slot=parts[0].Trim();}
    var spec=get("spec");var cat=get("category");var action=get("action");
    row.Value=value.Length>0?value:name;row.Package=pkg;row.Location=box.Length>0?box+":"+slot:slot;
    long qty;if(!Int64.TryParse(qtyText,out qty)||qty<=0||qty>Int32.MaxValue){row.Result="数量必须是 1 至 2147483647 的整数。";continue;}
    if(action=="补货"||String.Equals(action,"restock",StringComparison.OrdinalIgnoreCase)){
     long id;
     if(!Int64.TryParse(get("id"),out id)){row.Result="补货必须使用库存 ID。";continue;}
     var old=all.FirstOrDefault(p=>p.Id==id&&!p.Archived);
     if(old==null||old.QtyMode!="exact"||!old.QtyExact.HasValue){row.Status="需核对";row.Result="库存不存在、归档或不是精确数量。";continue;}
     if(old.QtyExact.Value>Int64.MaxValue-qty){row.Result="补货会超出数量上限。";continue;}
     if((row.Value.Length>0&&!Eq(row.Value,old.Value)&&!Eq(row.Value,old.Name))||(pkg.Length>0&&!Eq(pkg,old.Package))||
       (spec.Length>0&&!Eq(spec,old.Spec))||(box.Length>0&&!Eq(box,old.Box))||(slot.Length>0&&!Eq(slot,old.Slot))){
        row.Status="需核对";row.Result="ID 与提供的物料/规格/位置不符。";continue;
     }
     if(!replenished.Add(id)){row.Status="本批重复";row.Result="同一库存 ID 只可补货一次，请合并数量。";continue;}
     row.Value=old.Name;row.Package=old.Package;row.Location=Locate(old);row.Status="待补货";
     row.Result=old.QtyExact.Value+" + "+qty+" = "+(old.QtyExact.Value+qty);
     row.Change=new ReceiptChange{PartId=id,ExpectedRevision=old.Revision,Quantity=qty};continue;
    }
    if(action.Length>0&&action!="新增"&&!String.Equals(action,"new",StringComparison.OrdinalIgnoreCase)){row.Result="操作应为新增或补货。";continue;}
    if((cols.Count==0&&(x.Cells.Length<3||x.Cells.Length>4))||row.Value.Length==0||row.Location.Length==0){row.Result="需要物料名称/值、正整数数量与位置。";continue;}
    var pnew=new Part{Name=name.Length>0?name:value,Value=value,ValueNorm=value,Package=pkg,Box=box,Slot=slot,Spec=spec,Category=cat,
      QtyMode=exact?"exact":"approx",QtyExact=exact?(long?)qty:null,QtyApprox=exact?null:(long?)qty,
      LastConfirmedAt=exact?DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss",System.Globalization.CultureInfo.InvariantCulture):null};
    string kkey=BulkKey(pnew);
    if(existing.Contains(kkey)||all.Any(p=>BulkUnclear(p,pnew))){row.Status="库存冲突";row.Result="已有同位置记录或规格不足以区分；请补齐规格，或使用库存 ID 补货。";continue;}
    if(!batch.Add(kkey)||planned.Any(p=>BulkUnclear(p,pnew))){row.Status="本批重复";row.Result="同一记录请合并数量。";continue;}
    planned.Add(pnew);row.Status="可新增";row.Result=qty+(exact?" 件 · 精确":" 件 · 估算");row.Part=pnew;
    row.Change=new ReceiptChange{NewPart=pnew,Quantity=qty};
   }
   return result;
  }
  static bool BulkUnclear(Part a,Part b){
   return (String.IsNullOrWhiteSpace(a.Spec)||String.IsNullOrWhiteSpace(b.Spec))
     && Eq(String.IsNullOrWhiteSpace(a.Value)?a.Name:a.Value,String.IsNullOrWhiteSpace(b.Value)?b.Name:b.Value)
     && Eq(a.Package,b.Package);
  }
  static bool Eq(string a,string b){return String.Equals((a??"").Trim(),(b??"").Trim(),StringComparison.OrdinalIgnoreCase);}
  static string BulkKey(Part p){return String.Join("\u001F",new[]{String.IsNullOrWhiteSpace(p.Value)?p.Name:p.Value,p.Package,p.Spec,p.Box,p.Slot}.Select(x=>(x??"").Trim()));}


  static string BulkSignature(Intake r){
    return String.Join("|",r.Name,r.Status,r.Result,r.Value,r.Location,
      r.Change==null?"":r.Change.PartId+":"+r.Change.ExpectedRevision+":"+r.Change.Quantity);
  }
  void Bulk() {
    var d=Dialog("批量入库",870,650);
    var shell=new DockPanel{Margin=new Thickness(12)};
    var title=Txt("批量入库",22,ink,true);title.Margin=Gap(0,0,0,3);Dock(shell,title,System.Windows.Controls.Dock.Top);
    var intro=Txt("粘贴一行一件，或打开简式 CSV。先标出重复与错误，再新增通过的行。",12,muted);
    intro.Margin=Gap(0,0,0,8);Dock(shell,intro,System.Windows.Controls.Dock.Top);
    var top=new DockPanel();
    var source=new TextBox{AcceptsReturn=true,VerticalContentAlignment=VerticalAlignment.Top,Height=82,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
    System.Windows.Automation.AutomationProperties.SetName(source,"待入库文本");
    var label=Txt("来源：手工输入或粘贴",12,muted);label.Margin=Gap(5,0,0,0);
    List<TabularRow> opened=null;
    var file=Btn("打开 CSV / XLSX",delegate{
     var choose=new OpenFileDialog{CheckFileExists=true,Multiselect=false,Filter="库存表格 (*.csv;*.tsv;*.xlsx;*.txt)|*.csv;*.tsv;*.xlsx;*.txt"};
     if(choose.ShowDialog(d)!=true)return;
     var info=new FileInfo(choose.FileName);if(info.Length>3000000)throw new IOException("文件大于 3 MB，请先分批。");
     var parsed=TabularFiles.ReadFile(choose.FileName); source.Text="已读取 "+info.Name+"，共 "+parsed.Count+" 行。可改写此框来粘贴新输入。"; opened=parsed;
     label.Text="来源："+info.Name;
    });
    var exact=new CheckBox{Content="已实点，记精确数量",Foreground=ink,VerticalAlignment=VerticalAlignment.Center};
    var command=Row(file,exact,label);command.Margin=Gap(0,0,0,5);Dock(top,command,System.Windows.Controls.Dock.Top);
    var fmt=Txt("格式：值或型号, 数量, 盒号:格号, 封装    例：100nF, 50, A:2-2, 0603",11,muted);
    fmt.Margin=Gap(0,5,0,0);Dock(top,fmt,System.Windows.Controls.Dock.Bottom);
    top.Children.Add(source);var first=Card(top,Gap(8,7,8,7));first.Margin=Gap(0,0,0,7);Dock(shell,first,System.Windows.Controls.Dock.Top);
    var status=Txt("预览后才知道哪些会写入。",12,muted,true);status.Margin=Gap(0,2,0,6);Dock(shell,status,System.Windows.Controls.Dock.Top);
    var table=Table("行|Name|36","审核|Status|1*|strong","器件|Value|1.15*","封装|Package|.65*","位置|Location|.8*","说明|Result|1.85*");
    table.RowHeight=32;System.Windows.Automation.AutomationProperties.SetName(table,"批量入库预览");
    var viewport=new Grid();viewport.Children.Add(table);
    var empty=Txt("等待预览，不会自动写入。",13,muted);empty.HorizontalAlignment=HorizontalAlignment.Center;empty.IsHitTestVisible=false;viewport.Children.Add(empty);
    List<Intake> preview=null;bool submitted=false;
    Button apply=null;apply=Btn("确认新增",delegate{
      if(preview==null||submitted)return;
      int count=preview.Count(r=>r.Change!=null);
      if(count==0)return;
      try{
       var entries=preview.Where(r=>r.Change!=null).Select(r=>r.Change).ToList();
       var now=opened==null?ParseIntake(source.Text,exact.IsChecked==true):PlanIntake(opened,exact.IsChecked==true);
       if(!preview.Select(BulkSignature).SequenceEqual(now.Select(BulkSignature)))
          throw new InvalidOperationException("库存有变化，请重新预览。未写入任何记录。");
       store.ReceiveBatch(entries); InvalidateForStockChange();
       submitted=true;d.DialogResult=true;
      }catch(Exception ex){preview=null;apply.IsEnabled=false;status.Text=ex.Message;}
    },true);
    apply.IsEnabled=false;
    Action reset=delegate{preview=null;table.ItemsSource=null;apply.IsEnabled=false;apply.Content="确认新增";empty.Visibility=Visibility.Visible;status.Text="内容有改动，请重新预览。";};
    source.TextChanged+=delegate{opened=null;label.Text="来源：手工输入或粘贴";reset();};exact.Checked+=delegate{reset();};exact.Unchecked+=delegate{reset();};
    var pre=Btn("生成预览",delegate{
      preview=opened==null?ParseIntake(source.Text,exact.IsChecked==true):PlanIntake(opened,exact.IsChecked==true);table.ItemsSource=preview;
      int valid=preview.Count(x=>x.Change!=null), bad=preview.Count(x=>x.Status=="格式错误"), duplicates=preview.Count-valid-bad;
      status.Text=valid+" 条可新增    /    "+duplicates+" 条冲突或重复    /    "+bad+" 条格式错误";
      empty.Visibility=preview.Count==0?Visibility.Visible:Visibility.Collapsed;
      apply.IsEnabled=valid>0;apply.Content="确认新增 "+valid+" 条";Say("预览完成，库存未改动");
    },false);
    var cancel=Btn("关闭",delegate{d.Close();});cancel.IsCancel=true;
    var buttons=Row(pre,apply,cancel);buttons.Margin=Gap(0,6,0,0);Dock(shell,buttons,System.Windows.Controls.Dock.Bottom);
    shell.Children.Add(Card(viewport,new Thickness(0)));d.Content=shell;d.Loaded+=delegate{source.Focus();};
    if(bulkProbe!=null)d.ContentRendered+=delegate{d.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(delegate{bulkProbe(d,source,pre,apply,table);}));};
    if(d.ShowDialog()==true){ShowPage("stock");Say("已新增通过的记录；重复和错误未写入。");}
  }
 }
}
