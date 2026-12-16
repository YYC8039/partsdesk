using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace Inventory {
 internal enum AutomaticBackupState { Empty, UpToDate, Saved }

 // Only ordinary files in this profile's reserved directory are eligible for rotation.
 internal static class AutoBackup {
  internal const int Keep = 30;
  const string DirectoryName = "auto-backups";
  const string Marker = ".partsdesk-auto-v1";
  const string Prefix = "partsdesk-auto-";
  const string Stamp = "yyyy-MM-dd";

  internal static string Folder(string database) {
   return Path.Combine(Path.GetDirectoryName(Path.GetFullPath(database)),DirectoryName);
  }

  static bool RegularOrMissing(string file) {
   FileAttributes attr;
   try { attr=File.GetAttributes(file); }
   catch(FileNotFoundException) { return false; }
   if((attr&(FileAttributes.Directory|FileAttributes.ReparsePoint))!=0)
    throw new IOException("自动备份位置包含目录或链接。自动备份未修改现有文件。");
   return true;
  }

  static void Prepare(string folder) {
   Startup.EnsureRegularDirectory(folder);
   var marker=Path.Combine(folder,Marker);
   if(!RegularOrMissing(marker)){
    if(Directory.EnumerateFileSystemEntries(folder).Any())
     throw new IOException("自动备份目录已有其他文件。请保留它们并另选位置处理。");
    using(var file=new FileStream(marker,FileMode.CreateNew,FileAccess.Write,FileShare.Read))
    using(var writer=new StreamWriter(file,new UTF8Encoding(false)))writer.Write(Marker);
   }
   var info=new FileInfo(marker);
   if(info.Length!=Marker.Length || File.ReadAllText(marker,Encoding.UTF8)!=Marker)
    throw new IOException("自动备份目录标记无效。未改动现有备份。");
  }

  static DateTime? DateFromName(string file) {
   string name=Path.GetFileName(file);
   if(!name.StartsWith(Prefix,StringComparison.Ordinal)||!name.EndsWith(".db",StringComparison.Ordinal)||
      name.Length!=Prefix.Length+10+3)return null;
   DateTime day;
   return DateTime.TryParseExact(name.Substring(Prefix.Length,10),Stamp,CultureInfo.InvariantCulture,
    DateTimeStyles.None,out day)?day:(DateTime?)null;
  }

  internal static AutomaticBackupState Run(string database,DateTime date) {
   if(!String.Equals(Path.GetFileName(database),"parts.db",StringComparison.OrdinalIgnoreCase))
    throw new ArgumentException("自动备份仅适用于正式 parts.db。");
   string folder=Folder(database), key=date.ToString(Stamp,CultureInfo.InvariantCulture);
   Prepare(folder);
   string lockFile=Path.Combine(folder,".partsdesk-auto-lock");
   RegularOrMissing(lockFile);
   using(var mutex=new FileStream(lockFile,FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None)) {
    string final=Path.Combine(folder,Prefix+key+".db");
    if(RegularOrMissing(final)){
     InventoryStore.InspectBackup(final);
     Prune(folder,final);
     return AutomaticBackupState.UpToDate;
    }
    string stage=Path.Combine(folder,".pending-auto-"+Guid.NewGuid().ToString("N")+".db");
    try {
     if(!InventoryStore.CopyAutomaticSnapshot(database,stage))return AutomaticBackupState.Empty;
     InventoryStore.InspectBackup(stage);
     File.Move(stage,final); // Same-directory publication; never overwrite even on a race.
    }finally {
     try { if(File.Exists(stage))File.Delete(stage); }
     catch(IOException){} catch(UnauthorizedAccessException){}
    }
    Prune(folder,final);
    return AutomaticBackupState.Saved;
   }
  }

  static void Prune(string folder,string keepThis) {
   var files=Directory.EnumerateFiles(folder,Prefix+"*.db")
    .Where(file=>DateFromName(file)!=null).OrderByDescending(file=>Path.GetFileName(file),StringComparer.Ordinal).ToList();
   // A clock set backwards must not prune the snapshot just saved.
   foreach(var old in files.Skip(Keep)) {
    if(String.Equals(old,keepThis,StringComparison.OrdinalIgnoreCase))continue;
    if(!RegularOrMissing(old))continue;
    InventoryStore.InspectBackup(old); // Do not treat malformed/unrelated files as managed copies.
    File.Delete(old);
   }
  }
 }

 public sealed partial class InventoryStore {
  internal static bool CopyAutomaticSnapshot(string database,string path) {
   using(var src=new InventoryStore(database,1)) {
    src.Execute("PRAGMA query_only=ON");
    src.Execute("PRAGMA trusted_schema=OFF");
    var data=src.Query("SELECT EXISTS(SELECT 1 FROM part) OR EXISTS(SELECT 1 FROM oplog) AS present");
    if(Convert.ToInt64(data[0]["present"],CultureInfo.InvariantCulture)==0)return false;
    CopyNew(src,path);
   }
   return true;
  }
 }
}
