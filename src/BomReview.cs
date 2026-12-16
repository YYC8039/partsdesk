using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Inventory.Bom;

namespace Inventory {
 internal sealed partial class Desk {
  Action<Window,Button,ComboBox> reviewProbe;
  void OpenBomReview(ResultRow row) {
   var d=Dialog("BOM 明细与人工核对",690,425);
   var shell=new DockPanel{Margin=new Thickness(14)};
   var title=Txt(row.Name+"  ·  "+row.Status,20,ink,true);title.Margin=Gap(0,0,0,7);Dock(shell,title,System.Windows.Controls.Dock.Top);
   var hint=Txt("候选只用于查资料和核对库存，不能把规格不同的器件自动视作替代。",12,muted);hint.Margin=Gap(0,0,0,8);Dock(shell,hint,System.Windows.Controls.Dock.Top);
   ShowBomDetail();var text=Txt(resultDetail.Text,13,ink);text.VerticalAlignment=VerticalAlignment.Top;
   var options=row.Line.Candidates.Take(20).ToList();
   var labels=options.Select(x=>String.Join("  ·  ",new[] {x.Location,x.Name,x.Package}.Where(v=>!String.IsNullOrWhiteSpace(v)))).ToList();
   var candidates=new ComboBox{ItemsSource=labels,SelectedIndex=options.Count>0?0:-1,MinWidth=180,MaxWidth=275,Margin=Gap(0,0,8,0)};
   if(options.Count==0)candidates.Visibility=Visibility.Collapsed;
   System.Windows.Automation.AutomationProperties.SetName(candidates,"选择库存候选");
   long jump=0;
   var jumpButton=Btn("打开候选库存",delegate{int i=candidates.SelectedIndex;if(i>=0&&i<options.Count){jump=options[i].Id;d.Close();}});
   jumpButton.IsEnabled=candidates.SelectedIndex>=0;
   var acknowledge=Btn("标记本次已核对",delegate{reviewedRows.Add(row.Line);ShowBomDetail();text.Text=resultDetail.Text;Say("已记录本次查看；库存和替代关系未变");d.Close();},true);
   acknowledge.IsEnabled=Matches(row.Line,2)&&!reviewedRows.Contains(row.Line);
   var cancel=Btn("关闭",delegate{d.Close();});cancel.IsCancel=true;
   var actions=new WrapPanel{Margin=Gap(0,10,0,0)};
   foreach(var e in new FrameworkElement[]{candidates,jumpButton,acknowledge,cancel}){ e.Margin=Gap(0,0,6,4);actions.Children.Add(e);}
   Dock(shell,actions,System.Windows.Controls.Dock.Bottom);
   shell.Children.Add(Card(new ScrollViewer{Content=text,VerticalScrollBarVisibility=ScrollBarVisibility.Auto},Gap(10,10,10,10)));
   d.Content=shell;if(reviewProbe!=null)d.ContentRendered+=delegate{d.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle,new Action(delegate{reviewProbe(d,acknowledge,candidates);}));};d.ShowDialog();
   if(jump>0){ClearLocationFilter();var p=store.GetPart(jump);stockQuery=p.Name;stockScope="全部";stockSelection=p.Id;ShowPage("stock");Say("已定位候选："+p.Name);}
  }
 }
}
