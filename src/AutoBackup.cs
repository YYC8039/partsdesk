using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace Inventory {
 internal enum AutomaticBackupState { Empty, UpToDate, Saved, PruneSkipped }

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

  static string Prepare(string folder) {
   Startup.EnsureRegularDirectory(folder);
   var marker=Path.Combine(folder,Marker);
   string signature=Marker+":";
   if(!RegularOrMissing(marker)){
    if(Directory.EnumerateFileSystemEntries(folder).Any(p=>!Startup.IsMarkerStaging(p,marker)&&
       !String.Equals(p,marker,StringComparison.OrdinalIgnoreCase)))
     throw new IOException("自动备份目录已有其他文件，未自动清理。");
    Startup.WriteMarker(marker,signature+Guid.NewGuid().ToString("N"));
   }
   if(new FileInfo(marker).Length!=signature.Length+32)
    throw new IOException("自动备份目录标记无效。未改动现有备份。");
   string value=File.ReadAllText(marker,Encoding.UTF8);
   Guid owner;
   if(value.Length!=signature.Length+32||!value.StartsWith(signature,StringComparison.Ordinal)||
      !Guid.TryParseExact(value.Substring(signature.Length),"N",out owner))
    throw new IOException("自动备份目录标记无效。未改动现有备份。");
   return "-"+owner.ToString("N")+".db";
  }

  static DateTime? DateFromName(string file,string tail) {
   string name=Path.GetFileName(file);
   if(!name.StartsWith(Prefix,StringComparison.Ordinal)||!name.EndsWith(tail,StringComparison.Ordinal)||
      name.Length!=Prefix.Length+10+tail.Length)return null;
   DateTime day;
   return DateTime.TryParseExact(name.Substring(Prefix.Length,10),Stamp,CultureInfo.InvariantCulture,
    DateTimeStyles.None,out day)?day:(DateTime?)null;
  }

  internal static AutomaticBackupState Run(string database,DateTime date) {
   if(!String.Equals(Path.GetFileName(database),"parts.db",StringComparison.OrdinalIgnoreCase))
    throw new ArgumentException("自动备份仅适用于正式 parts.db。");
   string folder=Folder(database), key=date.ToString(Stamp,CultureInfo.InvariantCulture);
   string tail=Prepare(folder);
   string lockFile=Path.Combine(folder,".partsdesk-auto-lock");
   RegularOrMissing(lockFile);
   using(var mutex=new FileStream(lockFile,FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None)) {
    string final=Path.Combine(folder,Prefix+key+tail);
    if(RegularOrMissing(final)){
     InventoryStore.InspectBackup(final);
     return Prune(folder,final,tail)?AutomaticBackupState.UpToDate:AutomaticBackupState.PruneSkipped;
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
    return Prune(folder,final,tail)?AutomaticBackupState.Saved:AutomaticBackupState.PruneSkipped;
   }
  }

  static bool Prune(string folder,string keepThis,string tail) {
   var files=Directory.EnumerateFiles(folder,Prefix+"*.db")
    .Where(file=>DateFromName(file,tail)!=null).OrderByDescending(file=>Path.GetFileName(file),StringComparer.Ordinal).ToList();
   bool complete=true;
   foreach(var old in files.Skip(Keep)) {
    if(String.Equals(old,keepThis,StringComparison.OrdinalIgnoreCase)){complete=false;continue;}
    try {
     if(!RegularOrMissing(old))continue;
     InventoryStore.InspectBackup(old);
     File.Delete(old);
    }catch(IOException){complete=false;}
     catch(UnauthorizedAccessException){complete=false;}
     catch(InvalidOperationException){complete=false;}
   }
   return complete;
  }
 }

 public sealed partial class InventoryStore {
  internal static void ConfirmSingleDatabaseLink(string path) {
   if(!File.Exists(path))return;
   using(var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
    RecoveryFileInfo info;
    if(!GetFileInformationByHandle(f.SafeFileHandle,out info)||info.Links!=1)
     throw new IOException("库存文件可能通过不同路径重复打开。请使用原始的独立文件，不用硬链接。");
   }
  }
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
