using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace Inventory {
 internal sealed class Startup {
  const string ProfileFile=".partsdesk-workbench-profile";
  const string Signature="PartsDesk.Workbench.1";
  const string PortableFile="PartsDesk.portable";
  const string PortableSignature="PartsDesk.Portable.1";
  public string Database,Proof;
  public bool Demo,VerifyDemo,VerifyClean;

  internal static bool VerificationRequest(string[] args) {
   return args.Length>0&&(args[0]=="--verify"||args[0]=="--verify-clean");
  }
  internal static Startup Open(string[] args) {
   bool verify=(args.Length==2||args.Length==4)&&args[0]=="--verify";
   bool clean=args.Length==2&&args[0]=="--verify-clean";
   bool demo=args.Length==1&&args[0]=="--demo";
   bool location=args.Length==2&&args[0]=="--data-dir";
   if(args.Length!=0&&!verify&&!clean&&!demo&&!location)
    throw new ArgumentException("用法：PartsDesk.exe [--demo | --data-dir 本机空目录]");
   var s=new Startup{Demo=demo||verify,VerifyDemo=verify,VerifyClean=clean};
   if(verify||clean){
    s.Proof=Path.GetFullPath(args[1]);
    EnsureRegularDirectory(s.Proof);
    if(Directory.EnumerateFileSystemEntries(s.Proof).Any())throw new InvalidOperationException("测试目录必须为空；不会把合成测试写进已有目录。");
   }
   string home=location?Path.GetFullPath(args[1]):clean?Path.Combine(s.Proof,"isolated-inventory"):
       verify?null:DefaultHome(AppDomain.CurrentDomain.BaseDirectory);
   if(!verify) PrepareHome(home);
   s.Database=verify?Path.Combine(s.Proof,"synthetic-test.db"):Path.Combine(home,demo?"demo.db":"parts.db");
   RejectSpecialFile(s.Database);
   return s;
  }
  internal static string DefaultHome(string directory) {
   string marker=Path.Combine(directory,PortableFile);
   RejectSpecialFile(marker);
   if(!File.Exists(marker))return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"PartsDeskWorkbench");
   if(new FileInfo(marker).Length>64||!String.Equals(File.ReadAllText(marker,Encoding.UTF8).Trim(),PortableSignature,StringComparison.Ordinal))
    throw new IOException("便携版标记无效。请重新完整解压安装包。未打开库存。");
   return Path.GetFullPath(Path.Combine(directory,"Data"));
  }
  internal FileStream AcquireFileLock() {
   string file=Path.Combine(Path.GetDirectoryName(Database),".partsdesk-instance-"+Path.GetFileName(Database)+".lock");
   RejectSpecialFile(file);
   try{return new FileStream(file,FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);}
   catch(IOException error){
    int win32=error.HResult&0xffff;
    if(win32==32||win32==33)return null;
    throw;
   }
  }
  internal static void EnsureRegularDirectory(string d) {
   var full=Path.GetFullPath(d);
   for(var part=new DirectoryInfo(full);part!=null;part=part.Parent) {
    if(part.Exists&&(part.Attributes&FileAttributes.ReparsePoint)!=0)
     throw new IOException("不会通过目录链接打开库存；请选择普通本地目录。");
   }
   Directory.CreateDirectory(full);
   if((File.GetAttributes(full)&FileAttributes.ReparsePoint)!=0)throw new IOException("库存路径是目录链接。");
  }
  static void RejectSpecialFile(string f) {
   if(Directory.Exists(f))throw new IOException("数据库文件名被目录占用。");
   if(File.Exists(f)&&(File.GetAttributes(f)&FileAttributes.ReparsePoint)!=0)
    throw new IOException("拒绝打开数据库或配置标记的链接。");
  }
  internal static bool IsMarkerStaging(string test,string marker) {
   string prefix=Path.GetFileName(marker)+".pending-";
   string leaf=Path.GetFileName(test);
   Guid token;
   return leaf.StartsWith(prefix,StringComparison.Ordinal)&&
    Guid.TryParseExact(leaf.Substring(prefix.Length),"N",out token);
  }
  internal static void WriteMarker(string path,string value) {
   string pending=path+".pending-"+Guid.NewGuid().ToString("N");
   bool made=false;
   try {
    using(var file=new FileStream(pending,FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
     made=true;
     byte[] bytes=new UTF8Encoding(false).GetBytes(value);
     file.Write(bytes,0,bytes.Length);file.Flush(true);
    }
    try{File.Move(pending,path);}
    catch(IOException){if(!File.Exists(path))throw;}
    RejectSpecialFile(path);
   }finally {
    try{if(made&&File.Exists(pending))File.Delete(pending);}
    catch(IOException){}catch(UnauthorizedAccessException){}
   }
  }
  static void PrepareHome(string home) {
   EnsureRegularDirectory(home);
   string mark=Path.Combine(home,ProfileFile);
   RejectSpecialFile(mark);
   if(!File.Exists(mark)){
    if(Directory.EnumerateFileSystemEntries(home).Any(p=>!IsMarkerStaging(p,mark)&&
       !String.Equals(p,mark,StringComparison.OrdinalIgnoreCase)))
     throw new IOException("目录已含文件但不是拾件工作台的数据目录。请选择新的空目录或现有的拾件工作台数据目录。");
    WriteMarker(mark,Signature);
   }
   if(File.ReadAllText(mark,Encoding.UTF8)!=Signature)
    throw new IOException("数据目录标记不兼容。本次未打开任何数据库。");
  }
  public string LockName() {
   using(var hash=SHA256.Create()){
    byte[] key=hash.ComputeHash(Encoding.UTF8.GetBytes(Path.GetFullPath(Database).ToUpperInvariant()));
    return "Local\\PartsDeskWorkbench-"+BitConverter.ToString(key).Replace("-","");
   }
  }
 }
}
