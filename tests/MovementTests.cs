using Inventory;
using System;
using System.IO;
using System.Linq;
class MovementTests {
 static void Assert(bool b){if(!b)throw new Exception("Assertion failed.");}
 static void Reject(Action a){try{a();}catch(InvalidOperationException){return;}throw new Exception("Expected rejection.");}
 static void Main(){
   var root=Path.Combine(Path.GetTempPath(),"movement-proof-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
   var a=Path.Combine(root,"parts.db");var legacy=Path.Combine(root,"legacy.db");var migrated=Path.Combine(root,"migrated.db");
   using(var s=new InventoryStore(a)){
     long id=s.Add(new Part{Name="Cap",Box="Lab/A",Slot="01",QtyExact=7});Assert(s.GetPart(id).CatalogId==id);
     s.Execute("INSERT INTO alias(part_id,field,pattern) VALUES(?,?,?)",id,"mpn","Cap100u"); var b=s.Transfer(id,0,"Lab/B","02",3);
     var other=s.ListParts().Single(p=>p.Id!=id);
     Assert(other.CatalogId==id&&other.QtyExact==3&&s.GetPart(id).QtyExact==4); Assert(s.Query("SELECT id FROM alias WHERE part_id=? AND field=? AND pattern=?",other.Id,"mpn","Cap100u").Count==1);
     Assert(s.Query("SELECT id FROM oplog WHERE batch_id=?",b).Count==2);
     var places=s.Query("SELECT payload FROM oplog WHERE batch_id=? ORDER BY id",b).Select(row=>InventoryStore.MovementLocation((string)row["payload"])).ToArray();
     Assert(places.SequenceEqual(new[]{"Lab/A / 01","Lab/B / 02"}));
     Assert(InventoryStore.MovementLocation("12")==null&&InventoryStore.MovementLocation("loc1:!:")==null);
     Reject(()=>s.Transfer(id,0,"Lab/C","03",1));
     Reject(()=>s.Transfer(id,1," lab/a ","01",1));
     var back=s.Transfer(other.Id,other.Revision,"Lab/A","01",1);
     Assert(s.GetPart(id).QtyExact==5&&s.ListParts().Count==2);
     s.Receive(id,2,4);s.Issue(id,3,2);s.Return(id,4,1);Assert(s.GetPart(id).QtyExact==8);
     Reject(()=>s.ReceiveBatch(new[]{new ReceiptChange{NewPart=new Part{Name="New",QtyExact=1}},new ReceiptChange{PartId=id,ExpectedRevision=4,Quantity=1}}));
     Assert(s.ListParts().Count==2);
     s.ReceiveBatch(new[]{new ReceiptChange{NewPart=new Part{Name="Estimated",QtyMode="approx",QtyApprox=10}}});
     var est=s.ListParts().Single(p=>p.Name=="Estimated");
     Reject(()=>s.Issue(est.Id,0,1));
     var undo=s.Deduct(new[]{new StockChange{PartId=id,ExpectedBalance=8,ExpectedRevision=5,Quantity=2}});
     Assert(InventoryStore.MovementLocation((string)s.Query("SELECT payload FROM oplog WHERE batch_id=?",undo)[0]["payload"])=="Lab/A / 01"); s.Undo(undo);Assert(s.GetPart(id).QtyExact==8);
     var p2=s.GetPart(id);p2.QtyExact=6;s.Update(p2);
     Assert(s.Query("SELECT id FROM oplog WHERE action='adjust' AND delta=-2").Count==1);
     var rename=s.GetPart(id);rename.Box="Changed";s.Update(rename);
     s.Archive(id);s.Restore(id);
     var entries=s.Query("SELECT action,payload,delta FROM oplog WHERE action IN ('relocate','archive','unarchive') ORDER BY id");
     Assert(entries.Count==3&&entries.All(row=>row["delta"]==null));
     Assert(InventoryStore.MovementLocation((string)entries[0]["payload"])=="Lab/A / 01 -> Changed / 01");
     Assert(InventoryStore.MovementLocation((string)entries[1]["payload"])=="Changed / 01");
     Assert(InventoryStore.MovementLocation((string)s.Query("SELECT payload FROM oplog WHERE batch_id=? ORDER BY id",b)[0]["payload"])=="Lab/A / 01");
     var edited=s.GetPart(other.Id);edited.Value="1m";Reject(()=>s.Update(edited)); Assert(s.GetPart(other.Id).Value==""); var noteOnly=s.GetPart(other.Id);noteOnly.Note="counted";s.Update(noteOnly);Assert(s.GetPart(other.Id).Note=="counted"); s.Execute("UPDATE part SET value=? WHERE id=?","1m",other.Id);
     var current=s.GetPart(id);Reject(()=>s.Transfer(id,current.Revision,"Lab/B","02",1));
     Assert(s.GetPart(id).QtyExact==6&&s.GetPart(other.Id).QtyExact==2);
          Assert(InventoryStore.MovementLocation((string)s.Query("SELECT payload FROM oplog WHERE batch_id=?",undo)[0]["payload"])=="Lab/A / 01");
     var oldBatch="legacy-synthetic";
     s.Execute("UPDATE part SET qty_exact=qty_exact-1,revision=revision+1 WHERE id=?",id);
     s.Execute("INSERT INTO oplog(ts,batch_id,action,part_id,delta,payload) VALUES(?,?,?,?,?,?)","legacy",oldBatch,"rewrite_deduct",id,-1,s.GetPart(id).Revision.ToString(System.Globalization.CultureInfo.InvariantCulture));
     s.Undo(oldBatch);Assert(s.GetPart(id).QtyExact==6);
     var limit=s.Add(new Part{Name="Lim",QtyExact=Int32.MaxValue});
     Reject(()=>s.Receive(limit,0,1));
     Assert(s.GetPart(limit).QtyExact==Int32.MaxValue);
     s.Execute("UPDATE part SET qty_exact=? WHERE id=?",((long)Int32.MaxValue)+5,limit);
     s.Issue(limit,0,1);
     Assert(s.GetPart(limit).QtyExact==((long)Int32.MaxValue)+4);
   }
   using(var old=new InventoryStore(legacy)){
     long id=old.Add(new Part{Name="old",QtyExact=3,Box="oldbox",Slot="oldslot"});
     old.Execute("INSERT INTO alias(part_id,field,pattern) VALUES(?,?,?)",id,"name","oldalias");
     old.Execute("DROP INDEX idx_part_catalog");
     old.Execute("ALTER TABLE part DROP COLUMN catalog_id");
     old.Execute("PRAGMA user_version=0");
   }
   var bytes=File.ReadAllBytes(legacy);
   InventoryStore.Migrate(legacy,migrated);
   Assert(bytes.SequenceEqual(File.ReadAllBytes(legacy)));
   using(var s=new InventoryStore(migrated)){
     var old=s.ListParts().Single();
     Assert(old.CatalogId==old.Id&&old.Box=="oldbox"&&old.QtyExact==3&&s.Query("SELECT * FROM alias").Count==1);
   }
   Console.WriteLine("Movement tests passed: stable catalog IDs, atomic transfer, stale and same-site rejection, receipt rollback, exact-only, legacy undo, migration with unchanged source.");
 }
}
