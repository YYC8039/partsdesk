using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Inventory {
 internal sealed partial class Desk {
  Button newStockButton, stockMoveButton;
  Action<Window,ComboBox,TextBox,TextBox,TextBox,Button> movementProbe;
  Action<Window,TextBox,TextBox,TextBox,TextBox,TextBox,TextBox,TextBox,TextBox,Button> editProbe;

  void StockMovement(Part part) {
   var p=store.GetPart(part.Id);
   if(p.Archived||p.QtyMode!="exact"||!p.QtyExact.HasValue)
     throw new InvalidOperationException("先实点这条库存，将数量口径改为「精确」后再登记。");
   var d=Dialog("登记库存变动",550,550);
   var shell=new DockPanel{Margin=new Thickness(17)};
   var hero=new StackPanel();
   hero.Children.Add(OneLine("登记库存变动",21,ink,true));
   var identity=Txt(p.Name+"  ·  "+Locate(p)+"  ·  现有 "+Quantity(p)+" 件",13,muted);
   identity.Margin=Gap(0,5,0,12);hero.Children.Add(identity);Dock(shell,hero,System.Windows.Controls.Dock.Top);
   var form=new StackPanel();
   form.Children.Add(Caption("操作类型"));
   var verbs=new[]{"入库","出库","退料","转移到其他盒位"};
   var how=new ComboBox{ItemsSource=verbs,SelectedIndex=0,Margin=Gap(0,0,0,9)};
   System.Windows.Automation.AutomationProperties.SetName(how,"库存变动类型");
   form.Children.Add(how);
   var qty=Field(form,"变动数量（正整数）","");
   var destinations=new StackPanel();
   var box=Field(destinations,"目标盒号，可用 / 表示多级位置","");
   var slot=Field(destinations,"目标格号","");
   form.Children.Add(destinations);
   var info=Txt("",12,muted);info.Margin=Gap(0,1,0,7);form.Children.Add(info);
   var error=Txt("",12,Danger,true);error.Margin=Gap(0,3,0,0);form.Children.Add(error);
   var cancel=Btn("返回",d.Close);cancel.IsCancel=true;
   var apply=Btn("确认入库",delegate{
    try{
      long n;
      if(!long.TryParse(qty.Text,NumberStyles.Integer,CultureInfo.CurrentCulture,out n)||n<=0||n>Int32.MaxValue)
       throw new FormatException("填写 1 至 2,147,483,647 的整数。");
      int op=how.SelectedIndex;
      if((op==1||op==3)&&IsStale(p))throw new InvalidOperationException("这条库存待盘点。先核对数量或确认盘点日期，再执行出库或转移。");
      if((op==1||op==3)&&n>p.QtyExact.Value)throw new InvalidOperationException("可用库存不足，不会写入。");
      if((op==0||op==2)&&n>Int32.MaxValue-p.QtyExact.Value)throw new InvalidOperationException("登记后超过单盒位支持的数量。请分到其他盒位。");
      if(op==0) store.Receive(p.Id,p.Revision,n);
      else if(op==1) store.Issue(p.Id,p.Revision,n);
      else if(op==2) store.Return(p.Id,p.Revision,n);
      else {
       if(String.IsNullOrWhiteSpace(box.Text)&&String.IsNullOrWhiteSpace(slot.Text))throw new FormatException("填写目标盒号或格号。");
       store.Transfer(p.Id,p.Revision,box.Text,slot.Text,n);
      }
      InvalidateForStockChange();
      d.DialogResult=true;
    }catch(Exception ex){error.Text=ex.Message;}
   },true);
   var mode=0;
   Action render=delegate{
    mode=Math.Max(0,how.SelectedIndex);
    bool transfer=mode==3;
    destinations.Visibility=transfer?Visibility.Visible:Visibility.Collapsed;
    apply.Content="确认"+(transfer?"转移":verbs[mode]);
    long n;
    if(long.TryParse(qty.Text,out n)&&n>0&&n<=Int32.MaxValue) {
     decimal next=(decimal)p.QtyExact.Value+((mode==1||transfer)?-n:n);
     info.Text=(transfer?"从当前盒位移出：":"当前库存：")+p.QtyExact.Value+" → "+next+
       (transfer?"。目标盒位在同一个事务中增加 "+n+" 件。":"。确认后生成库存流水。");
    } else info.Text=transfer?"转移不改变该物料的总量，只改变两个盒位。":"未确认前不会写入库存。";
    error.Text="";
   };
   how.SelectionChanged+=delegate{render();};qty.TextChanged+=delegate{render();};render();
   var actions=Row(apply,cancel);actions.Margin=Gap(0,9,0,0);
   Dock(shell,actions,System.Windows.Controls.Dock.Bottom);
   shell.Children.Add(new ScrollViewer{Content=form,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
   d.Content=shell;d.Loaded+=delegate{qty.Focus();};
   if(movementProbe!=null)d.ContentRendered+=delegate{
    d.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle,new Action(delegate{movementProbe(d,how,qty,box,slot,apply);}));
   };
   if(d.ShowDialog()==true){stockSelection=p.Id;ShowPage("stock");Say("已登记"+(mode==3?"转移":verbs[mode])+"并写入流水");}
  }
 }
}
