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
      string home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PartsDeskUiPreview");
      bool demo = (args.Length==1&&args[0]=="--demo") || (args.Length==0&&Path.GetFileNameWithoutExtension(Assembly.GetExecutingAssembly().Location).EndsWith("-UI预览",StringComparison.OrdinalIgnoreCase));
      bool verify = (args.Length == 2 || args.Length == 4) && args[0] == "--verify";
      bool migrate = args.Length == 2 && args[0] == "--import-legacy";
      if (args.Length > 0 && !demo && !verify && !migrate) {
        MessageBox.Show("用法：PartsDesk.exe [--demo | --import-legacy parts.db]","拾件");
        return 2;
      }
      string proof = verify ? Path.GetFullPath(args[1]) : null;
      System.Threading.Mutex singleton=null;
      try {
        if (verify) Directory.CreateDirectory(proof);
        string db = verify ? Path.Combine(proof,"synthetic-test.db") : Path.Combine(home, demo ? "demo.db" : "parts.db");
        if(!verify) {
          var lockName="Local\\PartsDeskUiPreview-"+(demo?"Demo":"Inventory")+"-1";
          singleton=new System.Threading.Mutex(false,lockName);
          bool locked;
          try { locked=singleton.WaitOne(0); } catch(System.Threading.AbandonedMutexException) { locked=true; }
          if(!locked) { MessageBox.Show("拾件已打开，请在任务栏切回。","拾件"); return 3; }
        }
        if (verify && File.Exists(db)) throw new InvalidOperationException("测试目录已有数据库，请使用新目录。");
        Directory.CreateDirectory(Path.GetDirectoryName(db));
        var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
        Desk.SetTheme(false);
        var window = new Desk(db,demo||verify);
        if(verify && args.Length==4) { window.Width=int.Parse(args[2],CultureInfo.InvariantCulture);window.Height=int.Parse(args[3],CultureInfo.InvariantCulture); }
        if(migrate) {
          try { window.CopyLegacy(args[1]); }
          finally { window.Close(); }
          return 0;
        }
        if (verify) window.ContentRendered += delegate {
          window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(delegate {
            try { window.Verify(proof); app.Shutdown(0); }
            catch(Exception e) { File.WriteAllText(Path.Combine(proof,"verification-failed.txt"),e.ToString()); app.Shutdown(1); }
          }));
        };
        return app.Run(window);
      } catch(Exception e) {
        if(verify && Directory.Exists(proof)) File.WriteAllText(Path.Combine(proof,"verification-failed.txt"),e.ToString());
        else MessageBox.Show("没有改动旧数据库。\n\n"+e.Message,"拾件 · 启动失败",MessageBoxButton.OK,MessageBoxImage.Error);
        return 1;
      } finally {
        if(singleton!=null) singleton.Dispose();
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
    string page="stock", stockQuery="", stockScope="全部";
    string lastBatch;
    TextBox searchBox;
    Brush ink=C("#172B2D"), muted=C("#536B6C"), line=C("#DCE7E3"), paper=C("#F3F7F4"), leaf=C("#146052"), amber=C("#815022");
    const string Family="Segoe UI, Microsoft YaHei UI";
    public Desk(string db, bool demo) {
      database=db; this.demo=demo; store=new InventoryStore(db);
      if(demo && store.ListParts(true).Count==0) Seed();
      Title=demo?"拾件 · 元器件库存 · 演示":"拾件 · 元器件库存";
      MinWidth=750; MinHeight=418; Width=Math.Max(MinWidth,Math.Min(1350,SystemParameters.WorkArea.Width-18)); Height=Math.Max(MinHeight,Math.Min(810,SystemParameters.WorkArea.Height-14));
      WindowStartupLocation=WindowStartupLocation.CenterScreen;
      FontFamily=new FontFamily(Family); FontSize=13;
      Background=paper; UseLayoutRounding=true; SnapsToDevicePixels=true;
      Content=root; root.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(186)});
      root.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
      side.Background=C("#162F30"); side.Padding=new Thickness(14,18,14,12); root.Children.Add(side);
      Grid.SetColumn(canvas,1); root.Children.Add(canvas);
      PreviewKeyDown+=Keys; Closed+=delegate { store.Dispose(); };
      SizeChanged+=delegate{Adapt();}; ShowPage("stock");
    }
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
    Border Card(UIElement child, Thickness? padding=null) {
      return new Border{Background=C("#FFFFFF"),BorderBrush=line,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(12),Padding=padding??new Thickness(17),Child=child,ClipToBounds=true};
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
      if(e.Key==Key.D1) {ShowPage("stock");e.Handled=true;}
      if(e.Key==Key.D2) {ShowPage("bom");e.Handled=true;}
      if(e.Key==Key.D3) {ShowPage("data");e.Handled=true;}
    }
    void ShowPage(string id) {
      page=id; canvas.Children.Clear(); DrawNav(); footer=new TextBlock(); Dock(canvas,CommandBar(),System.Windows.Controls.Dock.Top);
      var message=new Border{Padding=Gap(PageInset,5,PageInset,5),Background=C("#EAF2EE"),Child=footer};
      footer.Foreground=muted;footer.FontSize=12; Dock(canvas,message,System.Windows.Controls.Dock.Bottom);
      Say("就绪");
      if(id=="stock") DrawInventory();
      else if(id=="bom") DrawBom();
      else DrawData();
    }
    void DrawNav() {
      var navigation=new DockPanel();
      var top=new StackPanel();
      var logo=Txt("拾",20,C("#173D34"),true); logo.HorizontalAlignment=HorizontalAlignment.Center;
      var logoBox=new Border{Background=C("#A7DBBC"),CornerRadius=new CornerRadius(10),Width=43,Height=43,Child=logo,Margin=Gap(0,0,11,0)};
      var branding=new StackPanel(); branding.Children.Add(Txt("拾件",24,Brushes.White,true)); branding.Children.Add(Txt("PARTS DESK",10,C("#A5C4BC"),true));
      if(compact){logoBox.Width=34;logoBox.Height=34;logoBox.HorizontalAlignment=HorizontalAlignment.Center;logoBox.Margin=Gap(0,0,0,12);top.Children.Add(logoBox);} else top.Children.Add(Row(logoBox,branding));
      var note=Txt("元器件工作台",12,C("#AAC5BF"));note.Margin=Gap(3,19,0,31);if(!compact)top.Children.Add(note);
      var label=Txt("工作区",11,C("#A1BFB7"),true);label.Margin=Gap(4,0,0,8);if(!compact)top.Children.Add(label);
      var names=new[]{new[]{"stock","▤   库存","Ctrl+1"},new[]{"bom","≡   BOM 对账","Ctrl+2"},new[]{"data","◇   数据与备份","Ctrl+3"}};
      foreach(var nav in names) {
        var id=nav[0];var b=Btn(compact?(id=="stock"?"库":id=="bom"?"BOM":"备"):nav[1],delegate {ShowPage(id);});
        b.Style=(Style)FindResource(page==id?"NavOn":"Nav");b.ToolTip=nav[1]+"  "+nav[2];System.Windows.Automation.AutomationProperties.SetName(b,nav[1]);if(compact){b.Padding=Gap(0,6,0,6);b.HorizontalContentAlignment=HorizontalAlignment.Center;}top.Children.Add(b);
      }
      Dock(navigation,top,System.Windows.Controls.Dock.Top);
      var bottom=new StackPanel();
      bottom.Children.Add(new Border{Height=1,Background=C("#3C5D58"),Margin=Gap(0,0,0,13)});
      if(!compact)bottom.Children.Add(Txt(demo?"●  演示环境":"●  离线工作区",12,C("#B6E6CD"),true));
      var foot=Txt("PARTS DESK  /  1.0",10,C("#9FBFB5"));foot.Margin=Gap(0,6,0,0);if(!compact)bottom.Children.Add(foot);
      Dock(navigation,bottom,System.Windows.Controls.Dock.Bottom);navigation.Children.Add(new Border());side.Child=navigation;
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
