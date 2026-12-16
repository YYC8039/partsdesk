using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Inventory {
  internal static class Program {
    [STAThread] public static int Main(string[] args) {
      Startup option=null;
      System.Threading.Mutex singleton=null;
      FileStream processGuard=null;
      bool ownsMutex=false;
      try{
        option=Startup.Open(args);
        if(!option.VerifyDemo&&!option.VerifyClean){
          singleton=new System.Threading.Mutex(false,option.LockName());
          bool locked;
          try{locked=singleton.WaitOne(0);}catch(System.Threading.AbandonedMutexException){locked=true;}
          ownsMutex=locked;
          if(!locked||(processGuard=option.AcquireFileLock())==null){
            MessageBox.Show("库存窗口已打开，请从任务栏切回。","拾件");return 3;
          }
        }
        InventoryStore.ConfirmSingleDatabaseLink(option.Database);
        var app=new Application {ShutdownMode=ShutdownMode.OnMainWindowClose};
        Desk.SetTheme(true);
        var window=new Desk(option.Database,option.Demo);
        if(option.VerifyDemo&&args.Length==4){
          window.Width=int.Parse(args[2],CultureInfo.InvariantCulture);
          window.Height=int.Parse(args[3],CultureInfo.InvariantCulture);
        }
        if(!option.Demo&&!option.VerifyClean)window.ConfigureAutomaticBackup();
        if(option.VerifyDemo||option.VerifyClean)window.ContentRendered+=delegate{
          window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(delegate{
            try{if(option.VerifyClean)window.VerifyClean(option.Proof);else window.Verify(option.Proof);app.Shutdown(0);}
            catch(Exception error){File.WriteAllText(Path.Combine(option.Proof,"verification-failed.txt"),error.ToString());app.Shutdown(1);}
          }));
        };
        return app.Run(window);
      }catch(Exception error){
        if(option!=null&&option.Proof!=null)File.WriteAllText(Path.Combine(option.Proof,"verification-failed.txt"),error.ToString());
        else if(!Startup.VerificationRequest(args))MessageBox.Show(error.Message,"拾件 · 未能启动",MessageBoxButton.OK,MessageBoxImage.Error);
        return 1;
      }finally{
        if(processGuard!=null)processGuard.Dispose();
        if(singleton!=null){if(ownsMutex)singleton.ReleaseMutex();singleton.Dispose();}
      }
    }
  }

  internal sealed partial class Desk : Window {
    InventoryStore store;
    readonly string database;
    readonly bool demo;
    readonly Grid root = new Grid();
    readonly DockPanel canvas = new DockPanel();
    readonly Border side = new Border();
    TextBlock footer;
    string page="workbench", stockQuery="", stockScope="全部";
    string lastBatch;
    TextBox searchBox;
    Brush ink=C("#172B2D"), muted=C("#536B6C"), line=C("#DCE7E3"), paper=C("#F3F7F4"), leaf=C("#146052"), amber=C("#815022");
    const string Family="Segoe UI, Microsoft YaHei UI";
    public Desk(string db, bool demo) {
      database=db; this.demo=demo; store=new InventoryStore(db);
      if(demo && store.ListParts(true).Count==0){Seed();SeedGraphiteFeed();}
      Title=demo?"拾件 · 石墨工作台 · 演示":"拾件 · 元器件工作台";
      MinWidth=750; MinHeight=418; Width=Math.Max(MinWidth,Math.Min(1390,SystemParameters.WorkArea.Width-18)); Height=Math.Max(MinHeight,Math.Min(850,SystemParameters.WorkArea.Height-14));
      WindowStartupLocation=WindowStartupLocation.CenterScreen;
      System.Windows.Shell.WindowChrome.SetWindowChrome(this,new System.Windows.Shell.WindowChrome {
        CaptionHeight=46, ResizeBorderThickness=new Thickness(5),GlassFrameThickness=new Thickness(0),
        CornerRadius=new CornerRadius(0),UseAeroCaptionButtons=false
      });
      FontFamily=new FontFamily(Family); FontSize=13;
      Background=paper; UseLayoutRounding=true; SnapsToDevicePixels=true;
      Content=root; root.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(198)});
      root.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
      side.Background=C("#162F30"); side.Padding=new Thickness(9,11,9,10); root.Children.Add(side);
      Grid.SetColumn(canvas,1); root.Children.Add(canvas);
      PreviewKeyDown+=Keys; Closed+=delegate { store.Dispose(); };
      SizeChanged+=delegate{Adapt();}; StateChanged+=delegate { if(WindowState!=WindowState.Minimized) ShowPage(page,false); }; ShowPage("workbench");
    }
    DispatcherTimer autoBackupTimer;
    DateTime backupRetryUtc=DateTime.MinValue;
    DateTime? savedBackupDay;
    bool backupRunning, deskClosed;
    string autoBackupMessage="程序运行时每日备份一次，保留最近 30 份。";
    TextBlock autoBackupLabel;
    internal void ConfigureAutomaticBackup() {
      autoBackupTimer=new DispatcherTimer(DispatcherPriority.Background,Dispatcher){Interval=TimeSpan.FromMinutes(1)};
      autoBackupTimer.Tick+=delegate{QueueAutomaticBackup();};
      ContentRendered+=delegate { autoBackupTimer.Start(); QueueAutomaticBackup(); };
      Closed+=delegate { deskClosed=true; autoBackupTimer.Stop(); };
    }
    void QueueAutomaticBackup() {
      var now=DateTime.Now;
      if(backupRunning||deskClosed||savedBackupDay==now.Date||DateTime.UtcNow<backupRetryUtc)return;
      backupRunning=true;
      System.Threading.ThreadPool.QueueUserWorkItem(delegate{
        AutomaticBackupState result=AutomaticBackupState.Empty;
        Exception failure=null;
        try{result=AutoBackup.Run(database,now.Date);}catch(Exception ex){failure=ex;}
        if(Dispatcher.HasShutdownStarted)return;
        Dispatcher.BeginInvoke(new Action(delegate{
          backupRunning=false;if(deskClosed)return;
          if(failure!=null){
            backupRetryUtc=DateTime.UtcNow.AddMinutes(10);
            autoBackupMessage="自动备份未完成；程序运行时会重试。可尝试手动备份。";
          }else if(result==AutomaticBackupState.PruneSkipped){
            backupRetryUtc=DateTime.UtcNow.AddMinutes(10);
            autoBackupMessage="当天自动备份已保存。有旧备份暂无法清理，程序运行时会重试。";
          }else if(result==AutomaticBackupState.Empty){
            autoBackupMessage="第一次录入库存后，程序运行时会自动备份。";
          }else{
            savedBackupDay=now.Date;
            autoBackupMessage="当天自动备份已保存。此后新增内容在次日自动备份，或立即手动备份。";
          }
          if(autoBackupLabel!=null)autoBackupLabel.Text=AutoBackupSummary();
        }));
      });
    }
    string AutoBackupSummary(){return demo?"演示库不创建自动备份。":autoBackupMessage+"  位置：库存目录下的 auto-backups。";}
    static SolidColorBrush C(string hex) { var b=new SolidColorBrush((Color)ColorConverter.ConvertFromString(Palette(hex))); b.Freeze(); return b; }
    static Thickness Gap(double a,double b,double c,double d) { return new Thickness(a,b,c,d); }
    TextBlock Txt(string value,double size=13,Brush color=null,bool strong=false) {
      return new TextBlock{Text=value??"",FontSize=size,Foreground=color??ink,FontWeight=strong?FontWeights.SemiBold:FontWeights.Normal,TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center};
    }
    TextBlock Caption(string t) { var x=Txt(t,12,muted); x.Margin=new Thickness(0,0,0,6); return x; }
    Button Btn(string text,Action run,bool primary=false) {
      var b=new Button{ Content=text };
      if(primary) b.Style=(Style)FindResource("Primary");
      b.Click+=delegate { Guard(run); };
      return b;
    }
    void Guard(Action a) {
      try { a(); }
      catch(Exception e) { Say("这次操作未完成"); MessageBox.Show(this,e.Message,"拾件",MessageBoxButton.OK,MessageBoxImage.Warning); }
    }
    void Say(string message) {
      footer.Text=message+(demo?"   ·   演示数据":"   ·   本地保存");
    }
    // Cached BOM results describe the last observed inventory revision.
    // Never show or export them as current after a different inventory mutation.
    void InvalidateForStockChange(){
      result=null;release=null;consumed=false;reviewedRows.Clear();demoPlanCache=null;
    }
    Border Card(UIElement child, Thickness? padding=null) {
      return new Border{Background=C("#FFFFFF"),BorderBrush=line,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(9),Padding=padding??new Thickness(17),Child=child,ClipToBounds=true};
    }
    static StackPanel Row(params UIElement[] children) {
      var row=new StackPanel{Orientation=Orientation.Horizontal};
      foreach(var item in children) {
        if(item is FrameworkElement) ((FrameworkElement)item).Margin=new Thickness(0,0,8,0);
        row.Children.Add(item);
      }
      return row;
    }
    static void Dock(DockPanel parent,UIElement child,System.Windows.Controls.Dock edge) { DockPanel.SetDock(child,edge); parent.Children.Add(child); }
    void Keys(object sender,KeyEventArgs e) {
      if((Keyboard.Modifiers & ModifierKeys.Control)==0) return;
      if(e.Key==Key.K){e.Handled=true;Guard(OpenFinder);return;}
      if(e.Key==Key.F && page=="stock" && searchBox!=null) {searchBox.Focus(); searchBox.SelectAll();e.Handled=true;}
      if(e.Key==Key.N && page=="stock") {Guard(delegate { Edit(null); });e.Handled=true;}
      if(e.Key==Key.D0) {ShowPage("workbench");e.Handled=true;}
      if(e.Key==Key.D1) {ClearLocationFilter();ShowPage("stock");e.Handled=true;}
      if(e.Key==Key.D4) {ShowPage("location");e.Handled=true;}
      if(e.Key==Key.D5) {ShowPage("history");e.Handled=true;}
      if(e.Key==Key.D2) {ShowPage("bom");e.Handled=true;}
      if(e.Key==Key.D3) {ShowPage("data");e.Handled=true;}
    }
    void ShowPage(string id,bool remember=true) {
      RememberPage(id,remember); canvas.Children.Clear(); DrawGraphiteNav(); footer=new TextBlock(); Dock(canvas,GraphiteBar(),System.Windows.Controls.Dock.Top);
      var message=new Border{Padding=Gap(PageInset,3,PageInset,3),Background=C("#EAF2EE"),Child=footer};
      footer.Foreground=muted;footer.FontSize=11; Dock(canvas,message,System.Windows.Controls.Dock.Bottom);
      Say("就绪");
      if(id=="stock") DrawInventory();
      else if(id=="bom") DrawBom();
      else if(id=="workbench") DrawWorkbench();
      else if(id=="location") DrawLocationPage();
      else if(id=="history") DrawHistoryPage();
      else DrawData();
    }
    DockPanel Work(string index,string title,string intro,UIElement right=null) {
      var work=new DockPanel{Margin=Gap(PageInset,compact?10:17,PageInset,compact?8:15)};
      canvas.Children.Add(work);
      var head=new DockPanel{Margin=Gap(0,0,0,compact?8:13)};
      if(right!=null) { if(right is FrameworkElement)((FrameworkElement)right).VerticalAlignment=VerticalAlignment.Center; Dock(head,right,System.Windows.Controls.Dock.Right); }
      var h=new StackPanel();if(!shortWindow)h.Children.Add(Txt(index,11,leaf,true));
      var headline=Txt(title,compact?25:30,ink,true);headline.Margin=Gap(0,4,0,4);h.Children.Add(headline);
      if(!compact)h.Children.Add(Txt(intro,13,muted));
      head.Children.Add(h);Dock(work,head,System.Windows.Controls.Dock.Top);return work;
    }
    Border Stat(string name,string value,string hint,Brush accent=null) {
      var s=new StackPanel();
      s.Children.Add(Txt(name,12,muted,true));
      var number=Txt(value,compact?21:26,accent??ink,true);number.Margin=Gap(0,3,0,3);s.Children.Add(number);
      if(!compact)s.Children.Add(Txt(hint,11,muted));
      var c=Card(s,compact?Gap(8,5,8,5):Gap(12,8,12,8));c.Margin=Gap(0,0,11,0);return c;
    }
    static Grid StatGrid(params Border[] cards) {
      var g=new Grid{Margin=Gap(0,0,0,15)};
      for(int i=0;i<cards.Length;i++){g.ColumnDefinitions.Add(new ColumnDefinition());Grid.SetColumn(cards[i],i);g.Children.Add(cards[i]);}
      return g;
    }
    DataGrid Table(params string[] specs) {
      var table=new DataGrid{EnableRowVirtualization=true,EnableColumnVirtualization=true};
      var weights=new List<double>();
      var fixedWidths=new List<double>();
      foreach(string spec in specs){
        string[] p=spec.Split('|');double n=double.Parse(p[2].TrimEnd('*'),CultureInfo.InvariantCulture);
        var b=new Binding(p[1]);
        weights.Add(p[2].EndsWith("*")?n:0);
        fixedWidths.Add(p[2].EndsWith("*")?0:n);
        var col=new DataGridTextColumn{ Header=p[0],Binding=b,MinWidth=p[2].EndsWith("*")?72:36,Width=p[2].EndsWith("*")?new DataGridLength(n,DataGridLengthUnitType.Star):new DataGridLength(n)};
        var es=new Style(typeof(TextBlock));es.Setters.Add(new Setter(TextBlock.TextTrimmingProperty,TextTrimming.CharacterEllipsis));
        es.Setters.Add(new Setter(TextBlock.ToolTipProperty,new Binding(p[1])));
        if(p[1]=="Status"){var tone=new Binding(p[1]);tone.Converter=new StatusTone();es.Setters.Add(new Setter(TextBlock.ForegroundProperty,tone));}
        if(p.Length>3 && p[3]=="strong"){es.Setters.Add(new Setter(TextBlock.FontWeightProperty,FontWeights.SemiBold));if(p[1]!="Status")es.Setters.Add(new Setter(TextBlock.ForegroundProperty,leaf));}
        col.ElementStyle=es;table.Columns.Add(col);
      }
      Action fit=delegate{
        double given=table.ActualWidth-19-fixedWidths.Sum();double scaled=weights.Sum();
        if(given<=0||scaled<=0)return;
        for(int i=0;i<table.Columns.Count;i++)if(weights[i]>0){
          var w=new DataGridLength(Math.Max(72,Math.Floor(given*weights[i]/scaled)));
          if(table.Columns[i].Width!=w)table.Columns[i].Width=w;
        }
      };
      table.Loaded+=delegate{fit();};table.SizeChanged+=delegate{fit();};table.LayoutUpdated+=delegate{fit();};
      return table;
    }
    sealed class StatusTone : IValueConverter {
      public object Convert(object value,Type type,object parameter,CultureInfo culture){
        string text=value as string;
        return C(text=="库存够"?"#146052":text=="缺料"||text=="没有匹配"?"#9C393A":text=="不装"?"#536B6C":"#815022");
      }
      public object ConvertBack(object value,Type type,object parameter,CultureInfo culture){throw new NotSupportedException();}
    }
    void PathCopy(string p) { Clipboard.SetText(p);Say("路径已复制"); }
  }
}
