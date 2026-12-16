using System; using System.Linq; using System.Collections.Generic; using System.Globalization;
namespace Inventory {
public sealed partial class InventoryStore {
 void Schema(){
 Execute("PRAGMA foreign_keys=ON");
 Transaction(delegate{
 Execute("CREATE TABLE IF NOT EXISTS part (id INTEGER PRIMARY KEY AUTOINCREMENT,name TEXT NOT NULL,category TEXT DEFAULT '',package TEXT DEFAULT '',value TEXT DEFAULT '',value_norm TEXT DEFAULT '',spec TEXT DEFAULT '',voltage_max INTEGER,qty_mode TEXT NOT NULL DEFAULT 'exact',qty_exact INTEGER,qty_approx INTEGER,qty_note TEXT,box TEXT DEFAULT '',slot TEXT DEFAULT '',last_confirmed_at TEXT,note TEXT DEFAULT '',created_at TEXT NOT NULL,updated_at TEXT NOT NULL)");
 var cs=Query("PRAGMA table_info(part)").Select(r=>(string)r["name"]).ToList();
 foreach(string n in "name category package value value_norm spec voltage_max qty_mode qty_exact qty_approx qty_note box slot last_confirmed_at note id created_at updated_at".Split(' '))if(!cs.Contains(n))throw new InvalidOperationException("Unsupported inventory schema: "+n);
 if(!cs.Contains("archived"))Execute("ALTER TABLE part ADD COLUMN archived INTEGER NOT NULL DEFAULT 0");
 if(!cs.Contains("revision"))Execute("ALTER TABLE part ADD COLUMN revision INTEGER NOT NULL DEFAULT 0");
 Execute("CREATE TABLE IF NOT EXISTS alias(id INTEGER PRIMARY KEY AUTOINCREMENT,part_id INTEGER NOT NULL REFERENCES part(id) ON DELETE CASCADE,field TEXT NOT NULL,pattern TEXT NOT NULL)");
 Execute("CREATE TABLE IF NOT EXISTS oplog(id INTEGER PRIMARY KEY AUTOINCREMENT,ts TEXT NOT NULL,batch_id TEXT,action TEXT NOT NULL,part_id INTEGER,delta INTEGER,payload TEXT,undone INTEGER NOT NULL DEFAULT 0)");
 Execute("CREATE INDEX IF NOT EXISTS idx_alias_part ON alias(part_id)");
 Execute("CREATE INDEX IF NOT EXISTS idx_alias_pattern ON alias(pattern)");
 Execute("CREATE INDEX IF NOT EXISTS idx_oplog_batch ON oplog(batch_id)"); MovementSchema();
 });
 }
 static string Now(){return DateTime.UtcNow.ToString("o",CultureInfo.InvariantCulture);}
 static string S(Dictionary<string,object> r,string k){return Convert.ToString(r[k],CultureInfo.InvariantCulture);}
 static long? N(Dictionary<string,object> r,string k){return r[k]==null?(long?)null:ExactInteger(r[k],k);}
 static long ExactInteger(object v,string field){
  if(!(v is long))throw new InvalidOperationException("Stored value is not a SQLite integer: "+field);
  return (long)v;
 }
 static Part Decode(Dictionary<string,object> r){return new Part{
 Id=N(r,"id").Value,CatalogId=N(r,"catalog_id")??N(r,"id").Value,Revision=N(r,"revision").Value,Archived=N(r,"archived")!=0,CreatedAt=S(r,"created_at"),UpdatedAt=S(r,"updated_at"),
 Name=S(r,"name"),Category=S(r,"category"),Package=S(r,"package"),Value=S(r,"value"),ValueNorm=S(r,"value_norm"),Spec=S(r,"spec"),VoltageMax=N(r,"voltage_max"),QtyMode=S(r,"qty_mode"),QtyExact=N(r,"qty_exact"),QtyApprox=N(r,"qty_approx"),QtyNote=S(r,"qty_note"),Box=S(r,"box"),Slot=S(r,"slot"),LastConfirmedAt=S(r,"last_confirmed_at"),Note=S(r,"note")
 };}
 public List<Part> ListParts(bool includeArchived=false){return Query("SELECT * FROM part WHERE archived=0 OR ?=1 ORDER BY name,id",includeArchived).Select(Decode).ToList();}
 public Part GetPart(long id){var r=Query("SELECT * FROM part WHERE id=?",id);if(r.Count!=1)throw new InvalidOperationException("Part not found.");return Decode(r[0]);}
 static object[] Values(Part p){if(p==null||String.IsNullOrWhiteSpace(p.Name))throw new ArgumentException("Part name required");
 if(p.QtyMode!="exact"&&p.QtyMode!="approx"&&p.QtyMode!="presence")throw new ArgumentException("Invalid stock mode: "+p.QtyMode);
 if(p.QtyExact<0||p.QtyApprox<0||p.VoltageMax<0)throw new ArgumentException("Negative values not allowed");
 return new object[]{p.Name??"",p.Category??"",p.Package??"",p.Value??"",p.ValueNorm??"",p.Spec??"",p.VoltageMax,p.QtyMode??"",p.QtyExact,p.QtyApprox,p.QtyNote??"",p.Box??"",p.Slot??"",p.LastConfirmedAt??"",p.Note??""};}
 void Match(int n){if(n!=1)throw new InvalidOperationException("Stock changed or part is unavailable. Refresh and review again.");}
 long InsertPart(Part p,long catalog=0){var vals=Values(p);if(p.QtyExact>Int32.MaxValue||p.QtyApprox>Int32.MaxValue)throw new ArgumentException("Stock exceeds the supported quantity.");return InsertPartValues(vals,catalog);}
 long InsertPartValues(object[] vals,long catalog){var ts=Now();Execute("INSERT INTO part(name,category,package,value,value_norm,spec,voltage_max,qty_mode,qty_exact,qty_approx,qty_note,box,slot,last_confirmed_at,note,created_at,updated_at) VALUES(?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?)",vals.Concat(new object[]{ts,ts}).ToArray());
 long id=(long)Query("SELECT last_insert_rowid() AS id")[0]["id"]; Execute("UPDATE part SET catalog_id=? WHERE id=?",catalog==0?id:catalog,id);return id;}
 public long Add(Part p){long newId=0;Transaction(delegate{newId=InsertPart(p);LogMovement(Batch(),"receive",newId,p.QtyMode=="exact"?p.QtyExact:null,LocationSnapshot(p.Box,p.Slot));});return newId;}
 public void AddMany(IEnumerable<Part> parts){Transaction(delegate{string batch=Batch();foreach(var p in parts){long id=InsertPart(p);LogMovement(batch,"receive",id,p.QtyMode=="exact"?p.QtyExact:null,LocationSnapshot(p.Box,p.Slot));}});}
 public void Update(Part p){Transaction(delegate{var old=GetPart(p.Id);if(!CompatibleStock(old,p)&&Query("SELECT id FROM part WHERE catalog_id=? AND id<>? AND archived=0 LIMIT 1",old.CatalogId,old.Id).Count!=0)throw new InvalidOperationException("This part is stocked in multiple locations; create a different catalog item to change its identity.");if((p.QtyExact>Int32.MaxValue && (!old.QtyExact.HasValue || p.QtyExact.Value>old.QtyExact.Value)) || (p.QtyApprox>Int32.MaxValue && (!old.QtyApprox.HasValue || p.QtyApprox.Value>old.QtyApprox.Value)))throw new ArgumentException("Stock exceeds the supported quantity.");string batch=Batch();Match(Execute("UPDATE part SET name=?,category=?,package=?,value=?,value_norm=?,spec=?,voltage_max=?,qty_mode=?,qty_exact=?,qty_approx=?,qty_note=?,box=?,slot=?,last_confirmed_at=?,note=?,updated_at=?,revision=revision+1 WHERE id=? AND revision=? AND revision<9223372036854775807 AND archived=0",Values(p).Concat(new object[]{Now(),p.Id,p.Revision}).ToArray())); if(old.QtyExact!=p.QtyExact||old.QtyMode!=p.QtyMode||old.QtyApprox!=p.QtyApprox)LogMovement(batch,"adjust",p.Id,old.QtyMode=="exact"&&p.QtyMode=="exact"&&old.QtyExact.HasValue&&p.QtyExact.HasValue?(long?)checked(p.QtyExact.Value-old.QtyExact.Value):null,LocationSnapshot(p.Box,p.Slot)); if(!SameSite(old.Box,p.Box)||!SameSite(old.Slot,p.Slot))LogMovement(batch,"relocate",p.Id,null,LocationSnapshot(old.Box,old.Slot)+">"+LocationSnapshot(p.Box,p.Slot));});}
 public void Archive(long id){SetArchive(id,true);} public void Restore(long id){SetArchive(id,false);}
 void SetArchive(long id,bool value){Transaction(delegate{var p=GetPart(id);Match(Execute("UPDATE part SET archived=?,updated_at=?,revision=revision+1 WHERE id=? AND archived<>? AND revision<9223372036854775807",value,Now(),id,value));LogMovement(Batch(),value?"archive":"unarchive",id,null,LocationSnapshot(p.Box,p.Slot));});}
 public void Confirm(long id){var ts=Now();Match(Execute("UPDATE part SET last_confirmed_at=?,updated_at=?,revision=revision+1 WHERE id=? AND archived=0 AND revision<9223372036854775807",ts,ts,id));}
 public string Deduct(IEnumerable<StockChange> changes){
 var req=changes.ToList();if(req.Count==0||req.Any(x=>x==null||x.Quantity<=0)||req.Select(x=>x.PartId).Distinct().Count()!=req.Count)throw new ArgumentException("Expected one positive adjustment per part.");
 string batch=Guid.NewGuid().ToString("N"),ts=Now();Transaction(delegate{foreach(var x in req){
 var p=GetPart(x.PartId);
 var column=p.QtyMode=="exact"?"qty_exact":null;
 var bal=p.QtyExact;
 if(p.Archived||column==null||p.Revision!=x.ExpectedRevision||bal!=x.ExpectedBalance||x.Quantity>x.ExpectedBalance)throw new InvalidOperationException("Unavailable, stale, or insufficient stock for "+p.Name);
 Match(Execute("UPDATE part SET "+column+"="+column+"-?,updated_at=?,revision=revision+1 WHERE id=? AND revision=? AND revision<9223372036854775807 AND archived=0",x.Quantity,ts,p.Id,p.Revision));
 Execute("INSERT INTO oplog(ts,batch_id,action,part_id,delta,payload) VALUES(?,?,?,?,?,?)",ts,batch,"rewrite_deduct",p.Id,-x.Quantity,(p.Revision+1).ToString(CultureInfo.InvariantCulture)+"|"+LocationSnapshot(p.Box,p.Slot));
 }});return batch;
 }
 public void Undo(string batchId){Transaction(delegate{
 var rows=Query("SELECT part_id,delta,payload FROM oplog WHERE batch_id=? AND action='rewrite_deduct' AND undone=0",batchId);
 if(rows.Count==0)throw new InvalidOperationException("No undoable batch.");
 var ts=Now();foreach(var row in rows){var p=GetPart(N(row,"part_id").Value);
 long rev=long.Parse(S(row,"payload").Split('|')[0],NumberStyles.None,CultureInfo.InvariantCulture);
 if(p.Archived||p.Revision!=rev||p.QtyMode!="exact"||!p.QtyExact.HasValue||p.QtyExact.Value<0)throw new InvalidOperationException("Newer stock changes prevent undo for "+p.Name);
 var delta=N(row,"delta"); if(!delta.HasValue||delta.Value>=0)throw new InvalidOperationException("Invalid issue history; undo cancelled."); long restored=checked(p.QtyExact.Value-delta.Value);
 Match(Execute("UPDATE part SET qty_exact=?,updated_at=?,revision=revision+1 WHERE id=? AND revision=? AND revision<9223372036854775807 AND archived=0",restored,ts,p.Id,rev));}
 Execute("UPDATE oplog SET undone=1 WHERE batch_id=? AND action='rewrite_deduct' AND undone=0",batchId);
 });}
}
}
