using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using Inventory;
class SafetyInventoryTests {
 static void Assert(bool v,string label){if(!v)throw new Exception(label);}
 static void Rejected(Action action,string reason) {
  try {action();}catch(InvalidOperationException){return;}catch(ArgumentException){return;}catch(OverflowException){return;}
  throw new Exception("Expected rejection: "+reason);
 }
 static void Main(string[] args) {
  if(args.Length==3&&args[0]=="child"){
    using(var s=new InventoryStore(args[1])){
      s.Transaction(delegate{
        s.Execute("UPDATE part SET qty_exact=qty_exact-1,revision=revision+1 WHERE id=1");
        s.Execute("INSERT INTO oplog(ts,batch_id,action,part_id,delta) VALUES('synthetic','crash','issue',1,-1)");
        File.WriteAllText(args[2],"ready");
        Thread.Sleep(60000);
      });
    } return;
  }
  var home=Path.Combine(Path.GetTempPath(),"InventorySafety-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(home);
  var database=Path.Combine(home,"stock.db");var ready=Path.Combine(home,"ready.txt");
  long id, two;
  using(var s=new InventoryStore(database)){
   id=s.Add(new Part{Name="Alpha",QtyExact=10}); two=s.Add(new Part{Name="Beta",QtyExact=2});
   using(var other=new InventoryStore(database)){
    var stale=new StockChange{PartId=id,ExpectedBalance=10,ExpectedRevision=0,Quantity=1};
    string batch=s.Deduct(new[]{stale});
    Rejected(()=>other.Deduct(new[]{stale}),"double submission across handles");
    s.Undo(batch);
    Rejected(()=>other.Undo(batch),"double undo across handles");
   }
   var p=s.GetPart(id);
   Rejected(()=>s.Deduct(new[]{new StockChange{PartId=id,ExpectedBalance=10,ExpectedRevision=p.Revision,Quantity=1},new StockChange{PartId=two,ExpectedBalance=2,Quantity=3}}),"oversell last line");
   Assert(s.GetPart(id).QtyExact==10&&s.GetPart(id).Revision==p.Revision,"failed issue leaked first write");
   s.Execute("INSERT INTO oplog(ts,batch_id,action,part_id,delta,payload) VALUES('synthetic','broken','rewrite_deduct',?,?,?)",id,1,p.Revision.ToString());
   Rejected(()=>s.Undo("broken"),"incorrect delta sign");
   s.Execute("UPDATE part SET qty_exact=? WHERE id=?",long.MaxValue,id);
   s.Execute("INSERT INTO oplog(ts,batch_id,action,part_id,delta,payload) VALUES('synthetic','ovf','rewrite_deduct',?,?,?)",id,-1,p.Revision.ToString());
   Rejected(()=>s.Undo("ovf"),"overflowing legacy undo");
   Assert(s.GetPart(id).QtyExact==long.MaxValue,"undo left overflow mutation");
   Assert(s.Query("SELECT undone FROM oplog WHERE batch_id IN ('broken','ovf')").All(r=>(long)r["undone"]==0),"failed undo marked done");
   s.Execute("UPDATE part SET qty_exact=10,revision=? WHERE id=?",long.MaxValue,id);
   Rejected(()=>s.Issue(id,long.MaxValue,1),"revision overflow");
   Assert(s.GetPart(id).QtyExact==10&&s.GetPart(id).Revision==long.MaxValue,"revision overflow mutation");
   s.Execute("UPDATE part SET revision=2 WHERE id=?",id);
  }
  var exe=System.Reflection.Assembly.GetExecutingAssembly().Location;
  using(var child=Process.Start(new ProcessStartInfo(exe,"child \""+database+"\" \""+ready+"\""){UseShellExecute=false,CreateNoWindow=true})){
    try{
      var until=DateTime.UtcNow.AddSeconds(15);
      while(!File.Exists(ready)&&!child.HasExited&&DateTime.UtcNow<until)Thread.Sleep(30);
      Assert(File.Exists(ready)&&!child.HasExited,"child didn't reach in-flight transaction");
    }finally{if(!child.HasExited)child.Kill();child.WaitForExit();}
  }
  using(var s=new InventoryStore(database)){
    Assert(s.GetPart(id).QtyExact==10&&s.GetPart(id).Revision==2,"interrupted write survived reopen");
    Assert(s.Query("SELECT id FROM oplog WHERE batch_id='crash'").Count==0,"interrupted ledger entry survived reopen");
    Assert(s.Query("PRAGMA quick_check").Single().Values.Contains("ok"),"reopened database integrity error");
  }
  Console.WriteLine("PASS two SQLite connections, stale/duplicate issue and undo, multi-line atomicity, invalid historical delta, quantity/revision overflow, forced process termination before commit and clean restart.");
 }
}
