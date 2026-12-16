using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Interop;

namespace Inventory {
 internal sealed partial class Desk {
  // This probe is only called by --verify, with a synthetic database. Its
  // messages target this app's own modal dialog, not the user's keyboard.
  static class NativeConfirmationProbe {
   const uint WM_KEYDOWN=0x0100,WM_KEYUP=0x0101,WM_COMMAND=0x0111,DM_GETDEFID=0x0400;
   const int IDNO=7,VK_RETURN=13;
   delegate bool WindowEnum(IntPtr h,IntPtr arg);
   [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
   [DllImport("user32.dll")] static extern bool EnumThreadWindows(uint thread,WindowEnum visit,IntPtr arg);
   [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr hwnd,uint which);
   [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr hwnd,StringBuilder title,int count);
   [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr hwnd,StringBuilder name,int count);
   [DllImport("user32.dll")] static extern bool IsWindow(IntPtr hwnd);
   [DllImport("user32.dll")] static extern IntPtr GetDlgItem(IntPtr hwnd,int id);
   [DllImport("user32.dll",SetLastError=true)] static extern bool PostMessage(IntPtr hwnd,uint msg,IntPtr wParam,IntPtr lParam);
   [DllImport("user32.dll",SetLastError=true)] static extern IntPtr SendMessageTimeout(IntPtr hwnd,uint msg,IntPtr wParam,IntPtr lParam,uint flags,uint timeout,out IntPtr result);
   public static void EnterChoosesNo(IntPtr owner,string title,Action open) {
    uint ui=GetCurrentThreadId();
    Exception problem=null;
    var input=new Thread(delegate(){
     IntPtr modal=IntPtr.Zero;
     IntPtr negative=IntPtr.Zero;
     try {
      for(int i=0;i<140&&modal==IntPtr.Zero;i++) {
       EnumThreadWindows(ui,delegate(IntPtr candidate,IntPtr _){
        if(GetWindow(candidate,4)!=owner)return true;
        var caption=new StringBuilder(128);GetWindowText(candidate,caption,caption.Capacity);
        var type=new StringBuilder(32);GetClassName(candidate,type,type.Capacity);
        if(caption.ToString()!=title||type.ToString()!="#32770")return true;
        modal=candidate;return false;
       },IntPtr.Zero);
       if(modal==IntPtr.Zero)Thread.Sleep(24);
      }
      if(modal==IntPtr.Zero)throw new InvalidOperationException("Native confirmation was not shown: "+title);
      negative=GetDlgItem(modal,IDNO);
      IntPtr result;
      if(negative==IntPtr.Zero||SendMessageTimeout(modal,DM_GETDEFID,IntPtr.Zero,IntPtr.Zero,2,900,out result)==IntPtr.Zero||
         ((int)result.ToInt64()&0xffff)!=IDNO)throw new InvalidOperationException("Native dialog default was not No: "+title);
      if(!PostMessage(negative,WM_KEYDOWN,new IntPtr(VK_RETURN),new IntPtr(1)))throw new InvalidOperationException("Could not send Enter to this dialog.");
      if(IsWindow(negative))PostMessage(negative,WM_KEYUP,new IntPtr(VK_RETURN),new IntPtr(unchecked((int)0xc0000001)));
      for(int i=0;i<40&&IsWindow(modal);i++)Thread.Sleep(25);
      if(IsWindow(modal))throw new InvalidOperationException("Enter did not dismiss this native dialog.");
     }catch(Exception e) {
      problem=e;
      if(modal!=IntPtr.Zero&&IsWindow(modal))PostMessage(modal,WM_COMMAND,new IntPtr(IDNO),negative);
     }
    });
    input.IsBackground=true;input.Start();open();
    if(!input.Join(6500))throw new InvalidOperationException("Confirmation regression probe timed out.");
    if(problem!=null)throw problem;
   }
  }
 }
}
