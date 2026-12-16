using System;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;

namespace Inventory {
public sealed class ReceiptChange {
 public Part NewPart;
 public long PartId, ExpectedRevision, Quantity;
}
public sealed partial class InventoryStore {
 void MovementSchema(){
   long version=(long)Query("PRAGMA user_version")[0]["user_version"];
   if(version>1)throw new InvalidOperationException("Unsupported database version.");
   if(!Query("PRAGMA table_info(part)").Any(r=>S(r,"name")=="catalog_id")){
     Execute("ALTER TABLE part ADD COLUMN catalog_id INTEGER REFERENCES part(id)");
     Execute("UPDATE part SET catalog_id=id");
   }
   Execute("CREATE INDEX IF NOT EXISTS idx_part_catalog ON part(catalog_id,box,slot)");
   if(version==0)Execute("PRAGMA user_version=1");
 }
 string Batch(){return Guid.NewGuid().ToString("N");}
 static string LocationSnapshot(string box,string slot){
   var utf8=System.Text.Encoding.UTF8;
   return "loc1:"+Convert.ToBase64String(utf8.GetBytes(box??""))+":"+Convert.ToBase64String(utf8.GetBytes(slot??""));
 }
 public static string MovementLocation(string payload){
   if(String.IsNullOrEmpty(payload))return null;
   int delimiter=payload.IndexOf('|');
   if(delimiter>=0){
     long revision;
     if(!long.TryParse(payload.Substring(0,delimiter),NumberStyles.None,CultureInfo.InvariantCulture,out revision))return null;
     payload=payload.Substring(delimiter+1);
   }
   var snapshots=payload.Split('>');
   if(snapshots.Length>2)return null;
   var output=new List<string>();var utf8=System.Text.Encoding.UTF8;
   try{foreach(string entry in snapshots){
     var bits=entry.Split(':');if(bits.Length!=3||bits[0]!="loc1")return null;
     var labels=bits.Skip(1).Select(s=>utf8.GetString(Convert.FromBase64String(s))).Where(s=>s.Length!=0).ToArray();
     output.Add(labels.Length==0?"(unassigned)":String.Join(" / ",labels));
   }}catch(FormatException){return null;}
   return String.Join(" -> ",output.ToArray());
 }
 void LogMovement(string batch,string action,long id,long? delta,string payload){
   Execute("INSERT INTO oplog(ts,batch_id,action,part_id,delta,payload) VALUES(?,?,?,?,?,?)",Now(),batch,action,id,delta,payload);
 }
 Part Exact(long id,long rev){
   var p=GetPart(id);
   if(p.Archived||p.Revision!=rev||p.QtyMode!="exact"||!p.QtyExact.HasValue||p.QtyExact.Value<0)
     throw new InvalidOperationException("Stock changed, is archived, or is not an exact count.");
   return p;
 }
 static void Positive(long qty){if(qty<=0)throw new ArgumentOutOfRangeException("qty","Quantity must be positive.");}
 void ApplyMovement(Part p,long delta,string batch,string action){
   long q=checked(p.QtyExact.Value+delta);
   if(q<0)throw new InvalidOperationException("Insufficient stock."); if(delta>0&&q>Int32.MaxValue)throw new InvalidOperationException("Stock exceeds the supported quantity.");
   Match(Execute("UPDATE part SET qty_exact=?,updated_at=?,revision=revision+1 WHERE id=? AND revision=? AND revision<9223372036854775807 AND archived=0 AND qty_mode='exact'",q,Now(),p.Id,p.Revision));
   LogMovement(batch,action,p.Id,delta,LocationSnapshot(p.Box,p.Slot));
 }
 string Move(long id,long rev,long qty,string action,bool debit){
   Positive(qty);string batch=Batch();
   Transaction(delegate{ApplyMovement(Exact(id,rev),debit?-qty:qty,batch,action);});
   return batch;
 }
 public string Receive(long id,long expectedRevision,long qty){return Move(id,expectedRevision,qty,"receive",false);}
 public string Issue(long id,long expectedRevision,long qty){return Move(id,expectedRevision,qty,"issue",true);}
 public string Return(long id,long expectedRevision,long qty){return Move(id,expectedRevision,qty,"return",false);}
 static string Site(string s){return (s??"").Trim();}
 static bool SameSite(string a,string b){return String.Equals(Site(a),Site(b),StringComparison.OrdinalIgnoreCase);}
 static bool CompatibleStock(Part source,Part target){
   return String.Equals(source.Name,target.Name,StringComparison.Ordinal)
       && String.Equals(source.Category,target.Category,StringComparison.Ordinal)
       && String.Equals(source.Package,target.Package,StringComparison.Ordinal)
       && String.Equals(source.Spec,target.Spec,StringComparison.Ordinal)
       && String.Equals(source.Value,target.Value,StringComparison.Ordinal)
       && String.Equals(source.ValueNorm,target.ValueNorm,StringComparison.Ordinal)
       && source.VoltageMax==target.VoltageMax;
 }
 public string Transfer(long id,long expectedRevision,string box,string slot,long qty){
   Positive(qty);box=Site(box);slot=Site(slot);
   if(box.Length==0&&slot.Length==0)throw new ArgumentException("Destination is required.");
   string batch=Batch();
   Transaction(delegate{
     var p=Exact(id,expectedRevision);
     if(SameSite(p.Box,box)&&SameSite(p.Slot,slot))throw new InvalidOperationException("Source and destination are the same.");
     var candidates=Query("SELECT * FROM part WHERE catalog_id=? AND archived=0",p.CatalogId).Select(Decode)
       .Where(x=>SameSite(x.Box,box)&&SameSite(x.Slot,slot)).ToList();
     if(candidates.Count>1)throw new InvalidOperationException("Destination has ambiguous stock.");
     if(candidates.Count==1){Exact(candidates[0].Id,candidates[0].Revision);if(!CompatibleStock(p,candidates[0]))throw new InvalidOperationException("Destination specifications differ; transfer cancelled.");}
     ApplyMovement(p,-qty,batch,"transfer_out");
     Part dst;
     if(candidates.Count==0){
       p.Box=box;p.Slot=slot;p.QtyExact=0;
       dst=GetPart(InsertPart(p,p.CatalogId)); Execute("INSERT INTO alias(part_id,field,pattern) SELECT ?,field,pattern FROM alias WHERE part_id=?",dst.Id,p.Id);
     }else dst=candidates[0];
     ApplyMovement(dst,qty,batch,"transfer_in");
   });
   return batch;
 }
 public string ReceiveBatch(IEnumerable<ReceiptChange> entries){
   if(entries==null)throw new ArgumentNullException("entries");
   var all=entries.ToList(); if(all.Count==0||all.Any(x=>x==null))throw new ArgumentException("Receipt batch is empty or invalid.");
   if(all.Where(x=>x.NewPart==null).GroupBy(x=>x.PartId).Any(g=>g.Count()>1))throw new ArgumentException("Combine duplicate receipts for an existing row.");
   string batch=Batch();
   Transaction(delegate{foreach(var x in all){
     if(x.NewPart==null){Positive(x.Quantity);ApplyMovement(Exact(x.PartId,x.ExpectedRevision),x.Quantity,batch,"receive");}
     else{
       if(x.PartId!=0||x.Quantity<0||x.Quantity>Int32.MaxValue)throw new ArgumentException("Invalid new receipt.");
       var p=x.NewPart;
       if(p.QtyMode=="exact" && p.QtyExact.HasValue && x.Quantity>0 && p.QtyExact.Value!=x.Quantity)
         throw new ArgumentException("New receipt count differs from exact quantity.");
       if(p.QtyMode=="exact"&&!p.QtyExact.HasValue&&x.Quantity>0){
         var vals=Values(p); vals[8]=x.Quantity;
         long id=InsertPartValues(vals,0);LogMovement(batch,"receive",id,x.Quantity,LocationSnapshot(p.Box,p.Slot));
       }else{long id=InsertPart(p);LogMovement(batch,"receive",id,p.QtyMode=="exact"?p.QtyExact:null,LocationSnapshot(p.Box,p.Slot));}
     }
   }});
   return batch;
 }
}
}
