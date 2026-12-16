using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Inventory {
public sealed partial class InventoryStore {
 [StructLayout(LayoutKind.Sequential)]
 struct RecoveryFileInfo {
  public uint Attributes, CreationLow, CreationHigh, AccessLow, AccessHigh, WriteLow, WriteHigh;
  public uint VolumeSerial, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
 }
 [DllImport("kernel32.dll", SetLastError=true)]
 [return:MarshalAs(UnmanagedType.Bool)]
 static extern bool GetFileInformationByHandle(SafeFileHandle handle, out RecoveryFileInfo info);

 static string RecoveryPath(string path) {
  if(String.IsNullOrWhiteSpace(path))throw new ArgumentException("恢复路径不能为空。");
  var full=Path.GetFullPath(path);
  if(full.StartsWith(@"\\",StringComparison.Ordinal)||full.IndexOf(':',2)>=0)
   throw new IOException("恢复只接受本机普通文件，不接受网络路径或备用数据流。");
  return full;
 }

 static void RecoveryCheckPath(string path, bool exists) {
  var dir=new DirectoryInfo(Path.GetDirectoryName(path));
  for(var p=dir;p!=null;p=p.Parent)
   if((p.Attributes&FileAttributes.ReparsePoint)!=0)
    throw new IOException("不支持指向其他位置的链接目录："+p.FullName);
  FileAttributes attrs;
  try {attrs=File.GetAttributes(path);}
  catch(FileNotFoundException) {
   if(exists)throw;
   return;
  }
  if(!exists)throw new IOException("恢复回退文件已存在，不会覆盖："+path);
  if((attrs&(FileAttributes.Directory|FileAttributes.ReparsePoint))!=0)
   throw new IOException("恢复只接受普通文件，不接受链接："+path);
  using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.None)) {
   RecoveryFileInfo info;
   if(!GetFileInformationByHandle(stream.SafeFileHandle,out info)||info.Links!=1)
    throw new IOException("无法核实文件状态，或文件有硬链接："+path);
  }
 }

 static void RecoveryNoSidecars(string path) {
  foreach(var suffix in new[]{"-wal","-shm","-journal"}) {
   try {File.GetAttributes(path+suffix);}
   catch(FileNotFoundException) {continue;}
   throw new IOException("检测到 SQLite 事务文件；请关闭库并完成检查点后重试："+path+suffix);
  }
 }

 static void RecoveryValidate(InventoryStore store) {
  store.Execute("PRAGMA query_only=ON");
  store.Execute("PRAGMA trusted_schema=OFF");
  var version=Convert.ToInt64(store.Query("PRAGMA user_version")[0]["user_version"]);
  if(version<0||version>1)throw new InvalidDataException("备份数据库版本不受支持："+version);
  var check=store.Query("PRAGMA integrity_check");
  if(check.Count!=1||!check[0].Values.Contains("ok"))
   throw new InvalidDataException("SQLite 完整性校验失败。");
  if(store.Query("SELECT name FROM sqlite_master WHERE type IN ('trigger','view') OR (type='table' AND upper(ltrim(sql)) LIKE 'CREATE VIRTUAL TABLE%')").Count!=0)
   throw new InvalidDataException("备份含不支持的触发器、视图或虚表。");
  foreach(var item in new[]{
    "part:id name category package value value_norm spec voltage_max qty_mode qty_exact qty_approx qty_note box slot last_confirmed_at note created_at updated_at archived revision",
    "alias:id part_id field pattern",
    "oplog:id ts batch_id action part_id delta payload undone"}) {
   var pair=item.Split(':');
   if(store.Query("SELECT name FROM sqlite_master WHERE type='table' AND name=?",pair[0]).Count!=1)
    throw new InvalidDataException("不是受支持的拾件备份：缺少 "+pair[0]+" 表。");
   var actual=store.Query("PRAGMA table_info("+pair[0]+")").Select(x=>(string)x["name"]).ToList();
   if(pair[1].Split(' ').Any(x=>!actual.Contains(x)))
    throw new InvalidDataException("不是受支持的拾件备份："+pair[0]+" 表不完整。");
  }
  if(store.Query("PRAGMA foreign_key_check").Count!=0)
   throw new InvalidDataException("备份存在已失效的数据引用。");
 }

 // The caller must close its own SQLite connection and own the application's process mutex.
 public static void InspectBackup(string source) {
  var path=RecoveryPath(source);
  RecoveryCheckPath(path,true);
  RecoveryNoSidecars(path);
  using(var store=new InventoryStore(path,1))RecoveryValidate(store);
 }

 public static void RestoreBackup(string source,string destination,string rollbackPath) {
  source=RecoveryPath(source);
  destination=RecoveryPath(destination);
  rollbackPath=RecoveryPath(rollbackPath);
  var eq=StringComparer.OrdinalIgnoreCase;
  if(eq.Equals(source,destination)||eq.Equals(source,rollbackPath)||eq.Equals(destination,rollbackPath))
   throw new IOException("备份、在用库和回退文件必须是三个不同的文件。");
  if(!eq.Equals(Path.GetDirectoryName(destination),Path.GetDirectoryName(rollbackPath)))
   throw new IOException("回退文件必须与在用库放在同一目录。");
  RecoveryCheckPath(rollbackPath,false);
  RecoveryNoSidecars(rollbackPath);
  InspectBackup(destination);
  RecoveryCheckPath(source,true);
  RecoveryNoSidecars(source);
  var stage=Path.Combine(Path.GetDirectoryName(destination),".restore-"+Guid.NewGuid().ToString("N")+".db");
  try {
   using(var input=new InventoryStore(source,1)) {
    RecoveryValidate(input);
    CopyNew(input,stage,false);
   }
   InspectBackup(stage);
   // Run the same schema initialization that the application uses, only on the private copy.
   using(var staged=new InventoryStore(stage))RecoveryValidate(staged);
   InspectBackup(stage);
   RecoveryNoSidecars(source);
   InspectBackup(destination);
   RecoveryCheckPath(rollbackPath,false);
   RecoveryNoSidecars(rollbackPath);
   // Same-directory replacement publishes the verified copy and saves the old bytes via one operation.
   File.Replace(stage,destination,rollbackPath);
  } finally {
   // Do not mask replacement failure or misreport a successful replacement as failed.
   try {if(File.Exists(stage))File.Delete(stage);} catch(IOException) {} catch(UnauthorizedAccessException) {}
  }
 }
}
}
