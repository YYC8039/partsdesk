using System;
using System.IO;
using Inventory;
class RecoveryTests {
 static void Assert(bool ok,string test){if(!ok)throw new Exception(test);}
 static void Reject(Action a,string test){try{a();}catch(InvalidOperationException){return;}catch(IOException){return;}catch(InvalidDataException){return;}throw new Exception("Unexpected success: "+test);}
 static void Make(string path,string name){using(var d=new InventoryStore(path)) d.Add(new Part{Name=name,QtyExact=3});}
 static string Name(string path){using(var d=new InventoryStore(path))return d.ListParts()[0].Name;}
 static void Main(){
  var root=Path.Combine(Path.GetTempPath(),"partsdesk-recovery-test-"+Guid.NewGuid().ToString("N"));
  Directory.CreateDirectory(root);
  try {
   string live=Path.Combine(root,"current.db"), source=Path.Combine(root,"archive.db"), backup=Path.Combine(root,"previous.db"), trash=Path.Combine(root,"trash.db");
   Make(live,"Before"); Make(source,"After"); File.WriteAllText(trash,"Not a database");
   InventoryStore.InspectBackup(source);
   using(var src=new InventoryStore(source))src.Execute("PRAGMA user_version=2");
   Reject(()=>InventoryStore.InspectBackup(source),"future schema inspect");
   Reject(()=>InventoryStore.RestoreBackup(source,live,backup),"future schema restore");
   Assert(Name(live)=="Before"&&!File.Exists(backup),"future schema modified destination or created rollback");
   source=Path.Combine(root,"archive-supported.db"); Make(source,"After");
   Reject(()=>InventoryStore.RestoreBackup(live,live,backup),"same file");
   Reject(()=>InventoryStore.RestoreBackup(trash,live,backup),"corrupt source");
   Reject(()=>InventoryStore.RestoreBackup(source,trash,backup),"corrupt destination");
   using(var src=new InventoryStore(source)){src.Execute("CREATE TRIGGER untrusted AFTER INSERT ON part BEGIN SELECT 1; END");}
   Reject(()=>InventoryStore.RestoreBackup(source,live,backup),"trigger");
   using(var src=new InventoryStore(source)){src.Execute("DROP TRIGGER untrusted");}
   File.WriteAllText(source+"-wal","");
   Reject(()=>InventoryStore.RestoreBackup(source,live,backup),"active journal");
   File.Delete(source+"-wal");
   File.WriteAllText(backup,"reserved");
   Reject(()=>InventoryStore.RestoreBackup(source,live,backup),"preserve existing rollback");
   Assert(File.ReadAllText(backup)=="reserved","rollback overwritten"); File.Delete(backup);
   Assert(Name(live)=="Before","failure mutated destination");
   InventoryStore.RestoreBackup(source,live,backup);
   Assert(Name(live)=="After"&&Name(backup)=="Before"&&Name(source)=="After","restore or preserved original failed");
   var post=Path.Combine(root,"restored.db");
   InventoryStore.RestoreBackup(backup,live,post);
   Assert(Name(live)=="Before"&&Name(post)=="After","rollback restores previous state");
   Console.WriteLine("PASS: validated restore, source preservation, rollback, invalid DB/schema/sidecar/path, no overwrite");
  } finally {Directory.Delete(root,true);}
 }
}
