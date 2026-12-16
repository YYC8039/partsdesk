using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;

namespace Inventory {
 internal sealed partial class Desk {
  static string TestFingerprint(string path){
   using(var f=File.OpenRead(path))using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(f));
  }
  // Calls the same controls a regular app user uses. No private data is read:
  // the normal, non-demo profile for this run sits under the test output.
  internal void VerifyClean(string directory){
   Action<bool,string> check=(ok,what)=>{if(!ok)throw new InvalidOperationException("P0: "+what);};
   check(!demo&&page=="workbench"&&store.ListParts().Count==0&&Timeline(5).Count==0,"ordinary startup must be an empty inventory");
   check(Path.GetDirectoryName(database)==Path.Combine(directory,"isolated-inventory"),"test data isolation");
   Snapshot(Path.Combine(directory,"p0-empty-workbench.png"));
   var unmanaged=Path.Combine(directory,"未注册旧目录");
   Directory.CreateDirectory(unmanaged);
   var old=Path.Combine(unmanaged,"parts.db");
   File.WriteAllBytes(old,new byte[]{5,9,12,24,32});
   var older=TestFingerprint(old);
   bool refused=false;
   try{Startup.Open(new[]{"--data-dir",unmanaged});}catch(IOException){refused=true;}
   check(refused&&TestFingerprint(old)==older,"startup does not open a randomly selected existing old database");
   Exception fail=null;
   ShowPage("stock");
   editProbe=(d,name,value,category,package,spec,box,slot,qty,save)=>{try{
    name.Text="回归测试电阻";value.Text="10k";category.Text="电阻";package.Text="0603";spec.Text="1%";
    box.Text="实验室 / 元件柜A / 盒01";slot.Text="03";qty.Text="6";
    save.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    check(!d.IsVisible,"normal add action must close on success");
   }catch(Exception e){fail=e;if(d.IsVisible)d.Close();}};
   try{newStockButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));}finally{editProbe=null;}
   if(fail!=null)throw fail;
   var fresh=store.ListParts().Single();
   check(fresh.QtyExact==6&&fresh.CatalogId==fresh.Id,"real record persisted with its own catalog ID");
   var actions=new[]{0,1,2,3};var deltas=new[]{2,1,1,3};
   for(int i=0;i<actions.Length;i++){
    int mode=actions[i],delta=deltas[i];var current=store.GetPart(fresh.Id);var rev=current.Revision;
    movementProbe=(window,action,quantity,box,slot,apply)=>{try{
     action.SelectedIndex=mode;quantity.Text=delta.ToString();if(mode==3){box.Text="实验室 / 元件柜A / 盒02";slot.Text="07";}
     check(store.GetPart(fresh.Id).Revision==rev,"editing action never writes");
     apply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
     check(!window.IsVisible,"real movement action must close after commit");
    }catch(Exception ex){fail=ex;if(window.IsVisible)window.Close();}};
    try{check(stockMoveButton!=null&&stockMoveButton.IsEnabled,"exact-row movement entry");stockMoveButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));}
    finally{movementProbe=null;}
    if(fail!=null)throw fail;
   }
   var positions=store.ListParts();
   check(positions.Count==2&&positions.All(x=>x.CatalogId==fresh.CatalogId)&&positions.Sum(x=>x.QtyExact??0)==8,
      "receive, issue, return and transfer preserve the correct total and catalog linkage");
   var history=Timeline(10);
   check(history.Count==5&&history[0].Kind=="转移"&&history[0].Amount.StartsWith("3")&&
     history[0].Where.Contains("盒01")&&history[0].Where.Contains("盒02"),"true movement audit and historical locations");

   ShowPage("bom");bomInput.Text="参数样本;外形样本;工艺值;物料位号;要求\n10000Ω;0603;6;R1;1%";
   mapProbe=(modal,fields,save)=>{try{
    fields["Value"].SelectedIndex=1;fields["Package"].SelectedIndex=2;fields["Quantity"].SelectedIndex=3;
    fields["Reference"].SelectedIndex=4;fields["Spec"].SelectedIndex=5;
    save.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));check(!modal.IsVisible,"manual mapping applied");
   }catch(Exception ex){fail=ex;if(modal.IsVisible)modal.Close();}};
   try{columnMapButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));}finally{mapProbe=null;}
   if(fail!=null)throw fail;
   spareCount="1";
   computeButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   check(result!=null&&result.Count==1&&result[0].Required==7&&result[0].Allocations.Count==2&&
      result[0].Allocations.Sum(x=>x.Quantity)==7&&result[0].Bom.SourceRow==2,"mapped BOM, extra stock and same-part multi-box allocations");
   check(store.ListParts().Sum(p=>p.QtyExact??0)==8,"BOM check changes no quantities");
   Snapshot(Path.Combine(directory,"p0-mapped-bom.png"));

   var backup=Path.Combine(directory,"synthetic-可恢复备份.db");
   store.Backup(backup);var sourceDigest=TestFingerprint(backup);
   var snapshotAtStart=store.GetPart(fresh.Id);
   store.Receive(fresh.Id,snapshotAtStart.Revision,1);
   check(store.ListParts().Sum(p=>p.QtyExact??0)==9,"restore fixture has a newer edit to protect");
   var rollback=RestoreFromCopy(backup);
   check(store.ListParts().Sum(p=>p.QtyExact??0)==8&&TestFingerprint(backup)==sourceDigest,"restore keeps source byte-for-byte and recovers amounts");
   using(var previous=new InventoryStore(rollback))check(previous.ListParts().Sum(p=>p.QtyExact??0)==9,"atomic previous database can be reopened as rollback");
   check(result==null&&release==null,"restoring never retains stale BOM state");

   var xlsx=Path.Combine(directory,"synthetic-stock.xlsx");WriteTabularNew(xlsx,InventoryExportRows());
   var read=TabularFiles.ReadFile(xlsx);
   check(read.Count==3&&read[0].Cells.Length>=16&&read.Any(row=>row.Cells.Contains("回归测试电阻")),"Excel export reopens as text and includes actual inventory");
   var csv=Path.Combine(directory,"synthetic-stock.csv");WriteTabularNew(csv,InventoryExportRows());
   check(TabularFiles.ReadFile(csv).Count==3,"CSV export round trip of table fields");
   ShowPage("history");Snapshot(Path.Combine(directory,"p0-actual-movements.png"));
   ShowPage("workbench");Snapshot(Path.Combine(directory,"p0-workbench.png"));
   File.WriteAllText(Path.Combine(directory,"verification.txt"),
     "PASS: isolated non-demo startup; actual edit + receive/issue/return/transfer controls; category-linked balances; truthful ledger; manual mapped BOM + spare + two bins without writes; backup/atomic restore with rollback; CSV/XLSX export.");
  }
 }
}
