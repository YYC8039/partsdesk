using System;
using System.IO;
using System.Text;
using System.Globalization;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
namespace Inventory {
public sealed class Part {
 public long Id,Revision,CatalogId;
 public string Name,Category,Package,Value,ValueNorm,Spec,QtyMode="exact",QtyNote,Box,Slot,LastConfirmedAt,Note,CreatedAt,UpdatedAt;
 public long? VoltageMax,QtyExact,QtyApprox;
 public bool Archived;
}
public sealed class StockChange {public long PartId,Quantity,ExpectedRevision,ExpectedBalance;}
public sealed partial class InventoryStore:IDisposable {
 const string Dll="winsqlite3.dll";
 IntPtr db;
 [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_open_v2(byte[] name,out IntPtr db,int flags,IntPtr vfs);
 [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_close(IntPtr db);
 [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] static extern IntPtr sqlite3_errmsg(IntPtr db);
 [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_busy_timeout(IntPtr db,int ms);
 [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_prepare_v2(IntPtr db,byte[] sql,int len,out IntPtr st,IntPtr tail);
 [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_step(IntPtr st);
 [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_finalize(IntPtr st);
 [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_changes(IntPtr db);
 [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_bind_parameter_count(IntPtr st);
 [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_bind_null(IntPtr st,int i);
 [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_bind_int64(IntPtr st,int i,long value);
 [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_bind_double(IntPtr st,int i,double value);
 [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_bind_text(IntPtr st,int i,byte[] value,int n,IntPtr destroy);
 [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_bind_blob(IntPtr st,int i,byte[] value,int n,IntPtr destroy);
 [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_column_count(IntPtr st);
 [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_column_type(IntPtr st,int i);
 [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] static extern IntPtr sqlite3_column_name(IntPtr st,int i);
 [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] static extern IntPtr sqlite3_column_text(IntPtr st,int i);
 [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] static extern IntPtr sqlite3_column_blob(IntPtr st,int i);
 [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_column_bytes(IntPtr st,int i);
 [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] static extern long sqlite3_column_int64(IntPtr st,int i);
 [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] static extern double sqlite3_column_double(IntPtr st,int i);
 [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] static extern IntPtr sqlite3_backup_init(IntPtr dst,byte[] dn,IntPtr src,byte[] sn);
 [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_backup_step(IntPtr backup,int pages);
 [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_backup_finish(IntPtr backup);
 static byte[] U(string s){return Encoding.UTF8.GetBytes(s+"\0");}
 static byte[] Bytes(IntPtr p,int n){var b=new byte[n];if(n>0)Marshal.Copy(p,b,0,n);return b;}
 static string Z(IntPtr p){int n=0;if(p==IntPtr.Zero)return "";while(Marshal.ReadByte(p,n)!=0)n++;return Encoding.UTF8.GetString(Bytes(p,n));}
 void Check(int rc){if(rc!=0)throw new InvalidOperationException("SQLite "+rc+": "+Z(sqlite3_errmsg(db)));}
 InventoryStore(string path,int flags){CheckOpen(path,flags);}
 void CheckOpen(string path,int flags){try{int rc=sqlite3_open_v2(U(Path.GetFullPath(path)),out db,flags,IntPtr.Zero);Check(rc);Check(sqlite3_busy_timeout(db,3000));}catch{Dispose();throw;}}
 public InventoryStore(string path):this(path,6){try{Execute("PRAGMA trusted_schema=OFF");Schema();}catch{Dispose();throw;}}
 public void Dispose(){if(db!=IntPtr.Zero){sqlite3_close(db);db=IntPtr.Zero;}}
 List<Dictionary<string,object>> Run(string sql,object[] args,bool rows){
 if(db==IntPtr.Zero)throw new ObjectDisposedException("InventoryStore");
 IntPtr s;Check(sqlite3_prepare_v2(db,U(sql),-1,out s,IntPtr.Zero));
 if(s==IntPtr.Zero)throw new ArgumentException("SQL required");
 try{
 if(sqlite3_bind_parameter_count(s)!=args.Length)throw new ArgumentException("SQL parameter count mismatch");
 for(int i=0;i<args.Length;i++){object a=args[i];int j=i+1,rc;
 if(a==null||a==DBNull.Value)rc=sqlite3_bind_null(s,j);
 else if(a is string){var b=U((string)a);rc=sqlite3_bind_text(s,j,b,b.Length-1,new IntPtr(-1));}
 else if(a is byte[]){var b=(byte[])a;rc=sqlite3_bind_blob(s,j,b.Length==0?new byte[1]:b,b.Length,new IntPtr(-1));}
 else if(a is double||a is float||a is decimal)rc=sqlite3_bind_double(s,j,Convert.ToDouble(a,CultureInfo.InvariantCulture));
 else rc=sqlite3_bind_int64(s,j,Convert.ToInt64(a,CultureInfo.InvariantCulture));
 Check(rc);}
 var result=new List<Dictionary<string,object>>();int step;
 while((step=sqlite3_step(s))==100){if(!rows)continue;var r=new Dictionary<string,object>(StringComparer.OrdinalIgnoreCase);
 for(int i=0;i<sqlite3_column_count(s);i++){object v=null;switch(sqlite3_column_type(s,i)){
 case 1:v=sqlite3_column_int64(s,i);break;
 case 2:v=sqlite3_column_double(s,i);break;
 case 3:var t=sqlite3_column_text(s,i);v=Encoding.UTF8.GetString(Bytes(t,sqlite3_column_bytes(s,i)));break;
 case 4:var p=sqlite3_column_blob(s,i);v=Bytes(p,sqlite3_column_bytes(s,i));break;
 } r[Z(sqlite3_column_name(s,i))]=v;}result.Add(r);}
 if(step!=101)Check(step);return result;
 }finally{sqlite3_finalize(s);}
 }
 public List<Dictionary<string,object>> Query(string sql,params object[] args){return Run(sql,args,true);}
 public int Execute(string sql,params object[] args){Run(sql,args,false);return sqlite3_changes(db);}
 public void Transaction(Action action){Execute("BEGIN IMMEDIATE");try{action();Execute("COMMIT");}catch{try{Execute("ROLLBACK");}catch{}throw;}}
 void CopyTo(InventoryStore dest){
 var n=U("main");var b=sqlite3_backup_init(dest.db,n,db,n);
 if(b==IntPtr.Zero)throw new InvalidOperationException(Z(sqlite3_errmsg(dest.db)));
 int res,fin;try{res=sqlite3_backup_step(b,-1);}finally{fin=sqlite3_backup_finish(b);}
 if(res!=101)dest.Check(res);dest.Check(fin);
 }
 static void CopyNew(InventoryStore src,string path,bool migrate){
 path=Path.GetFullPath(path);
 var temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
 try{using(var d=new InventoryStore(temp,6)){src.CopyTo(d);if(migrate){d.Execute("PRAGMA trusted_schema=OFF");if(d.Query("SELECT name FROM sqlite_master WHERE type IN ('trigger','view')").Count!=0)throw new InvalidDataException("Unexpected schema objects; the legacy file was not altered.");if(d.Query("SELECT name FROM sqlite_master WHERE type='table' AND name='part'").Count!=1)throw new InvalidDataException("Not a PartsBox database");d.Schema();if(d.Query("PRAGMA foreign_key_check").Count!=0)throw new InvalidDataException("A legacy alias points to a missing part.");d.Query("SELECT id,part_id,field,pattern FROM alias LIMIT 0");d.Query("SELECT id,ts,batch_id,action,part_id,delta,payload,undone FROM oplog LIMIT 0");}var q=d.Query("PRAGMA quick_check");if(q.Count!=1||!q[0].Values.Contains("ok"))throw new InvalidDataException("SQLite integrity check failed");}
 File.Move(temp,path);
 }finally{if(File.Exists(temp))File.Delete(temp);}
 }
 public void Backup(string path){CopyNew(this,path,false);}
 public static void Migrate(string source,string destination){if(File.Exists(destination))throw new IOException("Destination already exists; use a new path.");using(var src=new InventoryStore(source,1)){src.Execute("PRAGMA query_only=ON");src.Execute("PRAGMA trusted_schema=OFF");CopyNew(src,destination,true);}}
}
}
