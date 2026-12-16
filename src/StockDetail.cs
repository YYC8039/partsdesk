using System;
using System.Windows;
using System.Windows.Controls;

namespace Inventory {
 internal sealed partial class Desk {
  void NarrowDetail(Part p){
   var d=Dialog("器件与位置",485,480);
   var shell=new DockPanel{Margin=new Thickness(15)};
   var close=Btn("关闭",delegate{d.Close();});close.IsCancel=true;
   var copy=Btn("复制位置",delegate{Clipboard.SetText(Locate(p));Say("位置已复制");});
   copy.IsEnabled=Locate(p)!="未记位置";bool edit=false;
   var change=Btn("编辑器件",delegate{edit=true;d.Close();},true);change.IsEnabled=!p.Archived;
   Dock(shell,Row(change,copy,close),System.Windows.Controls.Dock.Bottom);
   var content=new StackPanel();content.Children.Add(Txt(p.Name,23,ink,true));content.Children.Add(Txt((p.Value??"")+"   "+(p.Package??""),13,muted));
   var data=Txt("位置  "+Locate(p)+"\n\n库存  "+Quantity(p)+"\n\n规格  "+(p.Spec??"")+"\n\n备注  "+(p.Note??""),15,ink);
   data.Margin=Gap(0,11,0,0);content.Children.Add(data);shell.Children.Add(new ScrollViewer{Content=content,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
   d.Content=shell;d.ShowDialog();if(edit)Edit(p);
  }
 }
}
