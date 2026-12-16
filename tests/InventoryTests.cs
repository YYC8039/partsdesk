using System; using System.IO; using Inventory;
class Tests {
 static void Assert(bool b){if(!b)throw new Exception("Assertion failed");}
 static void Fail(Action a){try{a();}catch(InvalidOperationException){return;}throw new Exception("Expected failure");}
 static void Main(){var root=Path.Combine(Path.GetTempPath(),"inventory-test-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
 var path=Path.Combine(root,"parts.db");var copy=Path.Combine(root,"backup.db");var dest=Path.Combine(root,"restored.db");var rollback=Path.Combine(root,"restore-rollback.db");
 using(var s=new InventoryStore(path)){
 var a=s.Add(new Part{Name="\u96f6\u4ef6",QtyExact=25});
 var b=s.Add(new Part{Name="B",QtyExact=30});
 Assert(s.GetPart(a).Name=="\u96f6\u4ef6");
 var x=new StockChange{PartId=a,Quantity=2,ExpectedBalance=25};
 var y=new StockChange{PartId=b,Quantity=2,ExpectedBalance=29};
 Fail(delegate{s.Deduct(new[]{x,y});});Assert(s.GetPart(a).QtyExact==25);
 y.ExpectedBalance=30;
 var batch=s.Deduct(new[]{x,y});
 Assert(s.GetPart(a).QtyExact==23);s.Undo(batch);Assert(s.GetPart(a).QtyExact==25);Fail(delegate{s.Undo(batch);});
 x.ExpectedRevision=s.GetPart(a).Revision;
 batch=s.Deduct(new[]{x});var p=s.GetPart(a);p.QtyExact=100;s.Update(p);
 Fail(delegate{s.Undo(batch);});Assert(s.GetPart(a).QtyExact==100);
 s.Archive(b);Assert(s.ListParts().Count==1&&s.ListParts(true).Count==2);s.Restore(b);
 s.Execute("INSERT INTO alias(part_id,field,pattern) VALUES(?,?,?)",a,"name","test");
 s.Backup(copy);}
 using(var empty=new InventoryStore(dest)){Assert(empty.ListParts(true).Count==0);}
 InventoryStore.RestoreBackup(copy,dest,rollback);
 using(var empty=new InventoryStore(rollback)){Assert(empty.ListParts(true).Count==0);}
 using(var d=new InventoryStore(dest)){Assert(d.ListParts().Count==2);Assert(d.Query("SELECT * FROM alias").Count==1);Assert(d.Query("SELECT * FROM oplog WHERE action='rewrite_deduct'").Count==3);Assert(d.Query("SELECT * FROM oplog WHERE action IN ('archive','unarchive')").Count==2);}
 try{InventoryStore.RestoreBackup(copy,dest,rollback);throw new Exception("Restore replaced the rollback file");}catch(IOException){}
 Console.WriteLine("Inventory data tests passed: UTF8, CRUD/archive, batch atomicity, undo safety, backup/restore, alias/history preservation, no overwrite.");}
}
