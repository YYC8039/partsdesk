using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace Inventory.Bom {
 public sealed class BomLine {
  public int SourceRow {get;set;} public int Quantity {get;set;} public int ExtraQuantity {get;set;}
  public string Reference {get;set;} public string Name {get;set;} public string Value {get;set;}
  public string Package {get;set;} public string Spec {get;set;} public string Mpn {get;set;} public string Lcsc {get;set;}
  public bool DoNotPlace {get;set;}
 }
 public sealed class StockItem {
  public int Id {get;set;} public long CatalogId {get;set;} public int Quantity {get;set;} public string Name {get;set;}
  public string Value {get;set;} public string Package {get;set;} public string Spec {get;set;}
  public string Mpn {get;set;} public string Lcsc {get;set;} public string Mode {get;set;}
  public string Location {get;set;} public DateTime? LastConfirmed {get;set;}
  public IEnumerable<string> Aliases {get;set;}
 }
 public sealed class Allocation { public int StockId {get;set;} public string Location {get;set;} public int Quantity {get;set;} }
 public sealed class PlanLine {
  public BomLine Bom {get;set;} public int Required {get;set;} public long Available {get;set;}
  public int? Shortage {get;set;} public string Status {get;set;} 
  public List<StockItem> Candidates {get;set;} public List<Allocation> Allocations {get;set;}
  public IEnumerable<string> Locations {get {return Candidates.Select(x=>x.Location).Where(x=>!String.IsNullOrWhiteSpace(x)).Distinct();}}
 }
 public static partial class BomParser {
  const int Limit = 16*1024*1024;
  public static List<BomLine> ParseFile(string path) {using(var f=File.OpenRead(path)) return String.Equals(Path.GetExtension(path),".xlsx",StringComparison.OrdinalIgnoreCase)?ParseXlsx(f):ParseText(Decode(ReadBytes(f,Limit)));}
  static byte[] ReadBytes(Stream s,int limit) {using(var b=new MemoryStream()){var a=new byte[16384];int n;while((n=s.Read(a,0,a.Length))>0){if(b.Length+n>limit)throw new FormatException("导入文件超出大小限制。");b.Write(a,0,n);}return b.ToArray();}}
  public static string Decode(byte[] a) {
   if(a==null)throw new ArgumentNullException("a");
   if(a.Length>=3&&a[0]==239&&a[1]==187&&a[2]==191)return new UTF8Encoding(false,true).GetString(a,3,a.Length-3);
   if(a.Length>=2&&a[0]==255&&a[1]==254)return new UnicodeEncoding(false,false,true).GetString(a,2,a.Length-2);
   if(a.Length>=2&&a[0]==254&&a[1]==255)return new UnicodeEncoding(true,false,true).GetString(a,2,a.Length-2);
   if(a.Length%2==0&&a.Length>=4) {
    int even=0,odd=0;for(int i=0;i<a.Length;i++)if(a[i]==0){if(i%2==0)even++;else odd++;}
    if(odd>=2 && odd>3*even)return new UnicodeEncoding(false,false,true).GetString(a);
    if(even>=2 && even>3*odd)return new UnicodeEncoding(true,false,true).GetString(a);
   }
   try {return new UTF8Encoding(false,true).GetString(a);}
   catch(DecoderFallbackException){return Encoding.GetEncoding(54936,EncoderFallback.ExceptionFallback,DecoderFallback.ExceptionFallback).GetString(a);}
  }
  static string Head(string x) {return Regex.Replace((x??"").Normalize(NormalizationForm.FormKC).ToLowerInvariant(),@"[\s_#.\-:/\\（）()]+","");}
  static readonly string[][] Keys = {
   new[]{"Reference","Designator","RefDes","Refs","位号","元件位号","器件位号","位号组合","参考编号"},
   new[]{"Name","PartName","元件名称","器件名称","器件","名称","物料名称"},
   new[]{"Value","Comment","参数","值","标称值","数值","注释","器件值"},
   new[]{"Package","Footprint","封装","PCB封装","元件封装","器件封装"},
   new[]{"Spec","Specification","规格","描述","规格型号","技术参数"},
   new[]{"MPN","Manufacturer Part","Manufacturer Part Number","Mfr Part","制造商料号","制造商物料编号","厂家型号","型号","原厂型号","制造商零件编号"},
   new[]{"LCSC","LCSC Part","LCSC Part #","LCSC Part Number","Supplier Part","JLCPCB Part #","JLCPCB Part","立创编号","立创商城编号","商城编号","立创商城商品编号","商品编号","供应商料号"},
   new[]{"Quantity","Qty","Count","数量","用量","单板数量","所需数量","元件数量"},
   new[]{"DNP","DNI","DoNotPlace","不贴装","不装配","不焊接"},
   new[]{"Mount","装配","贴装","是否贴装","是否装配","是否贴片","是否焊接"}
  };
  static int[] Columns(string[] a) {
   var h=a.Select(Head).ToArray(); var c=Enumerable.Repeat(-1,Keys.Length).ToArray();
   for(int k=0;k<c.Length;k++) {
    var known=Keys[k].Select(Head).ToArray();
    for(int i=0;i<h.Length;i++)if(known.Contains(h[i])){if(c[k]>=0)throw new FormatException("同一字段的表头重复："+a[i]);c[k]=i;}
   }
   return c;
  }
  static bool Header(int[] c){return (c[7]>=0||c[0]>=0) && Enumerable.Range(1,6).Any(i=>i!=4&&c[i]>=0);}
  sealed class Row {public int Number; public string[] Cells;}
  static string Cell(string[] a,int n) {return n>=0&&n<a.Length?(a[n]??"").Trim():"";}
  static List<BomLine> ConvertRows(List<Row> rows, BomImportMapping mapping = null) {
   int hdr=-1;int[] cols=null;
   if(mapping!=null){
    hdr=rows.FindIndex(r=>r.Number==mapping.HeaderRow);
    if(hdr<0)throw Bad(mapping.HeaderRow,"找不到指定表头行");
    cols=MappedColumns(mapping,rows[hdr].Cells.Length);
   } else {
    for(int i=0;i<rows.Count&&i<20;i++) { var c=Columns(rows[i].Cells);if(Header(c)){hdr=i;cols=c;break;} }
   }
   if(hdr<0)throw new FormatException("未找到 BOM 表头；至少需要物料标识与数量或位号。");
   var ans=new List<BomLine>();
   var placedRefs=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
   for(int i=hdr+1;i<rows.Count;i++){
    var row=rows[i];var a=row.Cells;
    if(a.All(String.IsNullOrWhiteSpace))continue;
    var v=cols.Select(n=>Cell(a,n)).ToArray();
    var b=new BomLine {SourceRow=row.Number,Reference=v[0],Name=v[1],Value=v[2],Package=v[3],Spec=v[4],Mpn=v[5],Lcsc=v[6]};
    string dnp=Head(v[8]),mount=Head(v[9]);
    b.DoNotPlace=new[]{"1","true","yes","y","dnp","dni","是","不贴装","不装配"}.Contains(dnp)||new[]{"0","false","no","n","否","dnp","dni","不贴装","不装配"}.Contains(mount);
    if(dnp.Length>0&&!b.DoNotPlace&&!new[]{"0","false","no","n","否"}.Contains(dnp))throw Bad(row.Number,"无法识别 DNP 标记");
    if(mount.Length>0&&!b.DoNotPlace&&!new[]{"1","true","yes","y","是","贴装","装配"}.Contains(mount))throw Bad(row.Number,"无法识别贴装标记");
    if(b.Lcsc.Length>0&&!Regex.IsMatch(b.Lcsc,@"^C[0-9]+$",RegexOptions.IgnoreCase))throw Bad(row.Number,"立创料号格式应为 C 加数字");
    if(!b.DoNotPlace&&b.Name.Length==0&&b.Value.Length==0&&b.Lcsc.Length==0&&b.Mpn.Length==0)throw Bad(row.Number,"缺少物料标识");
    var refs=ReferenceTokens(b.Reference);
    if(!b.DoNotPlace && refs.Any(reference=>!ValidReference(reference)))
     throw Bad(row.Number,"位号无法识别；请逐个列出位号，不要使用范围或占位符");
    if(cols[7]<0){
     if(!b.DoNotPlace&&refs.Length==0)throw Bad(row.Number,"缺少有效位号，无法推算数量");
     b.Quantity=refs.Length;
    }else{
     decimal quantity;
     if(b.DoNotPlace&&v[7].Length==0)b.Quantity=0;
     else if(!Decimal.TryParse(v[7].Normalize(NormalizationForm.FormKC),NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out quantity)
       ||quantity<(b.DoNotPlace?0:1)||quantity>Int32.MaxValue||Decimal.Truncate(quantity)!=quantity)
      throw Bad(row.Number,"数量应为有效的整数");
     else b.Quantity=(int)quantity;
    }
    if(!b.DoNotPlace){
     foreach(var reference in refs)
      if(!placedRefs.Add(reference))throw Bad(row.Number,"位号重复："+reference);
    }
    ans.Add(b);
   }
   if(ans.Count==0)throw new FormatException("找到表头，但没有物料行。");
   return ans;
  }
  static string[] ReferenceTokens(string references){
   return Regex.Split((references??"").Normalize(NormalizationForm.FormKC),@"[\s,;、]+").Where(x=>x.Length>0).ToArray();
  }
  static bool ValidReference(string reference){return Regex.IsMatch(reference,@"^[A-Za-z][A-Za-z0-9_]*[0-9]+$");}
  static FormatException Bad(int row,string message){return new FormatException("第 "+row+" 行："+message+"。");}
  public static List<BomLine> ParseText(string text) {
   if(String.IsNullOrWhiteSpace(text))throw new FormatException("没有内容。");
   if(text.Length>Limit)throw new FormatException("内容超出大小限制。");
   text=text.TrimStart('\uFEFF');
   string first=text.Split('\n')[0].TrimEnd('\r');char[] ds=new[]{'\t',',',';'};
   if(first.Length==5&&first.StartsWith("sep=",StringComparison.OrdinalIgnoreCase)){ds=new[]{first[4]};int n=text.IndexOf('\n');text=n<0?"":text.Substring(n+1);}
   int offset=first.Length==5&&first.StartsWith("sep=",StringComparison.OrdinalIgnoreCase)?1:0;
   FormatException last=null;
   foreach(char sep in ds) {
    List<Row> rows;
    try {rows=Delimited(text,sep);}catch(FormatException e){last=e;continue;}
    if(!rows.Take(20).Any(r=>Header(Columns(r.Cells))))continue;
    if(offset!=0)foreach(var row in rows)row.Number+=offset;
    return ConvertRows(rows);
   }
   throw last??new FormatException("未识别 CSV/TSV 的 BOM 表头。");
  }
  static List<Row> Delimited(string text,char sep){
   var ans=new List<Row>();var fields=new List<string>();int cellCount=0;var b=new StringBuilder(); bool quoted=false,closed=false;int row=1,start=1;
   for(int i=0;i<text.Length;i++){
    char ch=text[i];
    if(quoted){
     if(ch=='"'){if(i+1<text.Length&&text[i+1]=='"'){b.Append('"');i++;}else{quoted=false;closed=true;}}
     else {if(ch=='\n'||(ch=='\r'&&(i+1==text.Length||text[i+1]!='\n')))row++; b.Append(ch);}
     continue;
    }
    if(ch==sep){AddTextCell(fields,b,ref cellCount,start);b.Clear();closed=false;continue;}
    if(ch=='\r'||ch=='\n'){
     if(ch=='\r'&&i+1<text.Length&&text[i+1]=='\n')i++;
     AddTextCell(fields,b,ref cellCount,start);AddTextRow(ans,fields,start);fields.Clear();b.Clear();closed=false;start=++row;continue;
    }
    if(closed){if(ch==' '||ch=='\t')continue;throw Bad(row,"引号后应为分隔符");}
    if(ch=='"'){if(b.Length!=0)throw Bad(row,"未转义引号");quoted=true;}else b.Append(ch);
   }
   if(quoted)throw Bad(start,"引号未闭合");
   if(fields.Count>0||b.Length>0||closed){AddTextCell(fields,b,ref cellCount,start);AddTextRow(ans,fields,start);}
   return ans;
  }
  static void AddTextCell(List<string> fields,StringBuilder value,ref int total,int row){
   if(fields.Count>=Inventory.TabularFiles.MaxImportColumns||++total>Inventory.TabularFiles.MaxImportCells)
    throw Bad(row,"分隔文本列数或总单元格数超出限制");
   fields.Add(value.ToString());
  }
  static void AddTextRow(List<Row> rows,List<string> fields,int row){
   if(rows.Count>=Inventory.TabularFiles.MaxImportRows)throw Bad(row,"分隔文本行数超出限制");
   rows.Add(new Row{Number=row,Cells=fields.ToArray()});
  }
  static XDocument ReadXml(ZipArchiveEntry e) {
   if(e==null||e.Length>Limit)throw new FormatException("工作簿结构无效或工作表过大。");
   using(var s=e.Open())using(var xml=XmlReader.Create(s,new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=Limit}))
    return XDocument.Load(xml);
  }
  static string XAttr(XElement e,string key){return (string)e.Attributes().FirstOrDefault(a=>a.Name.LocalName==key);}
  static IEnumerable<XElement> Nodes(XContainer e,string name){return e.Descendants().Where(x=>x.Name.LocalName==name);}
  public static List<BomLine> ParseXlsx(Stream stream) {
   foreach(var entry in ReadSheets(stream)){
    if(entry.Value.Take(20).Any(r=>Header(Columns(r.Cells))))return ConvertRows(entry.Value);
   }
   throw new FormatException("找不到含 BOM 表头的可见工作表。");
  }
  static IEnumerable<KeyValuePair<string,List<Row>>> ReadSheets(Stream stream) {
   Inventory.TabularFiles.ValidateImportStream(stream);
   using(var archive=new ZipArchive(stream,ZipArchiveMode.Read,true)){
    Inventory.TabularFiles.ValidateWorkbookArchive(archive);
    int totalRows=0,totalCells=0;
    var book=ReadXml(archive.GetEntry("xl/workbook.xml"));
    var rel=ReadXml(archive.GetEntry("xl/_rels/workbook.xml.rels"));
    string[] strings=new string[0]; var entry=archive.GetEntry("xl/sharedStrings.xml");
    if(entry!=null)strings=Nodes(ReadXml(entry),"si").Select(x=>String.Concat(Nodes(x,"t").Select(t=>t.Value))).ToArray();
    foreach(var sheet in Nodes(book,"sheet").Where(x=>String.IsNullOrEmpty(XAttr(x,"state"))||XAttr(x,"state")=="visible")){
     var link=Nodes(rel,"Relationship").SingleOrDefault(e=>XAttr(e,"Id")==XAttr(sheet,"id"));
     string target=link==null?"":XAttr(link,"Target")??"";
     if(link==null||XAttr(link,"TargetMode")=="External"||target.Contains("..")||target.Contains("\\")||!Regex.IsMatch(target,@"^(/xl/)?worksheets/[^/:]+\.xml$"))continue;
     string location=target.StartsWith("/")?target.Substring(1):"xl/"+target;
     var rows=new List<Row>();
     foreach(var r in Nodes(ReadXml(archive.GetEntry(location)),"row")) {
      if(++totalRows>Inventory.TabularFiles.MaxImportRows)throw new FormatException("工作簿行数超出限制。");
      int nr;if(!Int32.TryParse(XAttr(r,"r"),out nr)||nr<=0)nr=rows.Count+1;
      var a=new List<string>();var seenColumns=new HashSet<int>();int next=0;
      foreach(var c in r.Elements().Where(x=>x.Name.LocalName=="c")) {
       string id=XAttr(c,"r")??""; int col=0,n=0;
       foreach(char p in id){if(p<'A'||p>'Z')break;col=checked(col*26+(p-'A'+1));n++;if(col>Inventory.TabularFiles.MaxImportColumns)throw Bad(nr,"列数超出限制");}
       if(n==0)col=next+1;
       if(col>Inventory.TabularFiles.MaxImportColumns||!seenColumns.Add(col))throw Bad(nr,"工作表列数超出限制或坐标重复");
       next=col;
       if(col>a.Count){
        totalCells+=col-a.Count;
        if(totalCells>Inventory.TabularFiles.MaxImportCells)throw Bad(nr,"工作簿单元格数量超出限制");
        while(a.Count<col)a.Add("");
       }
       if(Nodes(c,"f").Any())throw Bad(nr,"不接受公式单元格，请先在表格软件中粘贴为值");
       string type=XAttr(c,"t")??"";
       string val=Nodes(c,"v").Select(x=>x.Value).FirstOrDefault()??"";
       if(type=="s"){int si;if(!Int32.TryParse(val,out si)||si<0||si>=strings.Length)throw Bad(nr,"共享字符串索引无效");val=strings[si];}
       if(type=="inlineStr")val=String.Concat(Nodes(c,"t").Select(t=>t.Value));
       if(type=="e")val="#单元格错误或无缓存结果";
       a[col-1]=val;
      }
      rows.Add(new Row { Number=nr,Cells=a.ToArray() });
     }
     yield return new KeyValuePair<string,List<Row>>(XAttr(sheet,"name")??"",rows);
    }
   }
  }
 }

 public static class BomMatcher {
  static string S(string x){return (x??"").Trim().Normalize(NormalizationForm.FormKC);}
  static string K(string x){return S(x).ToUpperInvariant();}
  static string P(string x){return Regex.Replace(K(x),@"\s+","");}
  static string Family(string x,string reference){
   var n=K(x);if(n=="R"||n=="RES"||n.StartsWith("RESISTOR")||n.Contains("电阻"))return "R";
   if(n=="C"||n=="CAP"||n.StartsWith("CAPACITOR")||n.Contains("电容"))return "C";
   if(n=="L"||n=="IND"||n.StartsWith("INDUCTOR")||n.Contains("电感"))return "L";
   if(n.Length==0){var m=Regex.Match(K(reference),@"^([RCL])\d");if(m.Success)return m.Groups[1].Value;}
   return "";
  }
  public static string NormalizeValue(string input,string family){
   string a=Regex.Replace(S(input),@"\s+","").Replace("μ","u").Replace("µ","u");
   if(family=="R"){
    a=Regex.Replace(a,@"[Ωω]$","").Replace("Ω","R").Replace("ω","R");
   }
   if(family=="C" && Regex.IsMatch(a,@"^[1-9][0-9][0-6]$")){
    decimal value=Decimal.Parse(a.Substring(0,2),CultureInfo.InvariantCulture)*0.000000000001m;
    for(int i=0;i<a[2]-'0';i++)value*=10;
    return "C:"+value.ToString("G29",CultureInfo.InvariantCulture);
   }
   if(String.IsNullOrEmpty(a))return "";
   if(family=="R"||family=="C"||family=="L"){
    var infix=Regex.Match(a,@"^([0-9]+)([RrKkMmUunp])([0-9]+)$");
    if(infix.Success)a=infix.Groups[1].Value+"."+infix.Groups[3].Value+infix.Groups[2].Value;
    var m=Regex.Match(a,@"^(\d+(?:\.\d+)?|\.\d+)([pPnNuUmMkKrR]?)([fFhH]?)$");
    if(m.Success){
     string u=m.Groups[2].Value, ending=m.Groups[3].Value.ToUpperInvariant();
     if((family=="C"&&ending=="F"&&u!="R"&&u!="r")||(family=="L"&&ending=="H"&&u!="R"&&u!="r")||(family=="R"&&ending==""&&new[]{"","R","r","K","k","M","m"}.Contains(u))){
      decimal val;if(Decimal.TryParse(m.Groups[1].Value,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out val)){
       decimal mult=1;
       switch(u){case "p":case "P":mult=0.000000000001m;break;case "n":case "N":mult=0.000000001m;break;case "u":case "U":mult=0.000001m;break;case "m":mult=0.001m;break;case "M":mult=1000000m;break;case "K":case "k":mult=1000m;break;}
       try {return family+":"+ (val*mult).ToString("G29",CultureInfo.InvariantCulture);}catch(OverflowException){}
      }
     }
    }
   }
   return "raw:"+a; // unknown units remain case-sensitive
  }
  static bool SameSpec(BomLine b,StockItem s){return K(b.Spec)==K(s.Spec);}
  static bool Has(string value,string typed,string canonical,IEnumerable<string> aliases) {
   string v=K(value);return v.Length>0&&(v==K(canonical)||(aliases??Enumerable.Empty<string>()).Any(a=>K(a)==typed+":"+v));
  }
  static bool IdentityCompatible(BomLine b,StockItem s){
   if(K(b.Package).Length>0&&P(b.Package)!=P(s.Package))return false;
   if(K(b.Spec).Length>0&&!SameSpec(b,s))return false;
   string f=Family(b.Name,b.Reference);if(f.Length==0)f=Family(s.Name,"");
   if(f.Length>0&&K(b.Value).Length>0&&NormalizeValue(b.Value,f)!=NormalizeValue(s.Value,f))return false;
   return true;
  }
  static int Mode(StockItem s){
   switch(K(s.Mode)){case "EXACT":case "精确":case "精确数量":return 2;case "APPROXIMATE":case "APPROX":case "约数":case "大概":case "估算":return 1;default:return 0;}
  }
  static bool Natural(BomLine b,StockItem s){
   string f=Family(b.Name,b.Reference);
   // Value-only passives do not prove voltage, tolerance, dielectric or power.
   return f.Length>0&&f==Family(s.Name,"")&&P(b.Package).Length>0&&P(b.Package)==P(s.Package)
    &&K(b.Spec).Length>0&&SameSpec(b,s)&&S(b.Value).Length>0&&NormalizeValue(b.Value,f)==NormalizeValue(s.Value,f);
  }
  static bool Possible(BomLine b,StockItem s) {
   string f=Family(b.Name,b.Reference);
   if(f.Length==0)f=Family(s.Name,"");
   if(S(b.Value).Length>0&&S(s.Value).Length>0&&NormalizeValue(b.Value,f)==NormalizeValue(s.Value,f))return true;
   return K(b.Name).Length>0&&K(b.Name)==K(s.Name);
  }
  // Local to one immutable planning pass. Values are stock-list positions, not IDs.
  sealed class PlanIndex {
   readonly List<StockItem> stock;
   readonly Dictionary<string,List<int>> ids=NewMap(),names=NewMap();
   readonly Dictionary<string,Dictionary<string,List<int>>> byFamily=new Dictionary<string,Dictionary<string,List<int>>>(StringComparer.Ordinal);
   readonly Dictionary<string,Dictionary<string,List<int>>> stockFamilyValues=new Dictionary<string,Dictionary<string,List<int>>>(StringComparer.Ordinal);
   static readonly string[] Families={"","R","C","L"};
   static Dictionary<string,List<int>> NewMap(){return new Dictionary<string,List<int>>(StringComparer.Ordinal);}
   static void Put(Dictionary<string,List<int>> map,string key,int position){
    List<int> occurrences;
    if(!map.TryGetValue(key,out occurrences)){occurrences=new List<int>();map.Add(key,occurrences);}
    if(occurrences.Count==0||occurrences[occurrences.Count-1]!=position)occurrences.Add(position);
   }
   static void Add(SortedSet<int> to,Dictionary<string,List<int>> map,string key){
    List<int> positions;
    if(map.TryGetValue(key,out positions))to.UnionWith(positions);
   }
   public PlanIndex(List<StockItem> items){
    stock=items;
    foreach(string f in Families){byFamily.Add(f,NewMap());stockFamilyValues.Add(f,NewMap());}
    for(int i=0;i<items.Count;i++){
     var item=items[i];string name=K(item.Name), lc=K(item.Lcsc),mp=K(item.Mpn);
     if(name.Length!=0)Put(names,name,i);
     if(lc.Length!=0)Put(ids,"LCSC:"+lc,i);
     if(mp.Length!=0)Put(ids,"MPN:"+mp,i);
     foreach(var alias in item.Aliases??Enumerable.Empty<string>()){
      string key=K(alias);
      if(key.StartsWith("LCSC:",StringComparison.Ordinal)||key.StartsWith("MPN:",StringComparison.Ordinal))Put(ids,key,i);
     }
     if(S(item.Value).Length==0)continue;
     string ownFamily=Family(item.Name,"");
     foreach(string f in Families){
      string v=NormalizeValue(item.Value,f);
      Put(byFamily[f],v,i);
      if(f==ownFamily)Put(stockFamilyValues[f],v,i);
     }
    }
   }
   IEnumerable<StockItem> Items(SortedSet<int> positions){return positions.Select(i=>stock[i]);}
   public IEnumerable<StockItem> ByIdentifier(BomLine line){
    var positions=new SortedSet<int>();string lc=K(line.Lcsc),mp=K(line.Mpn);
    if(lc.Length!=0)Add(positions,ids,"LCSC:"+lc);
    if(mp.Length!=0)Add(positions,ids,"MPN:"+mp);
    return Items(positions);
   }
   public IEnumerable<StockItem> ByNatural(BomLine line){
    var positions=new SortedSet<int>();string f=Family(line.Name,line.Reference);
    if(f.Length!=0&&S(line.Value).Length!=0)Add(positions,byFamily[f],NormalizeValue(line.Value,f));
    return Items(positions);
   }
   public IEnumerable<StockItem> ByPossible(BomLine line){
    var positions=new SortedSet<int>();string f=Family(line.Name,line.Reference),name=K(line.Name);
    if(name.Length!=0)Add(positions,names,name);
    if(S(line.Value).Length!=0){
     if(f.Length!=0)Add(positions,byFamily[f],NormalizeValue(line.Value,f));
     else foreach(string candidateFamily in Families)Add(positions,stockFamilyValues[candidateFamily],NormalizeValue(line.Value,candidateFamily));
    }
    return Items(positions);
   }
  }
  public static List<PlanLine> Plan(IEnumerable<BomLine> lines,IEnumerable<StockItem> stocks,int builds){
   if(lines==null||stocks==null)throw new ArgumentNullException(lines==null?"lines":"stocks");
   if(builds<1)throw new ArgumentOutOfRangeException("builds");
   var stock=stocks.ToList(); 
   if(stock.Any(x=>x==null||x.Id<=0||x.Quantity<0)||stock.GroupBy(x=>x.Id).Any(g=>g.Count()>1))throw new ArgumentException("库存 ID 必须为唯一正整数，库存不得为负。");
   var index=new PlanIndex(stock);
   var rem=stock.ToDictionary(x=>x.Id,x=>x.Quantity);
   var result=new List<PlanLine>();
   foreach(var b in lines){
    if(b==null||b.Quantity<0||b.ExtraQuantity<0||(!b.DoNotPlace&&b.Quantity==0))throw new ArgumentException("BOM 数量无效。");
    int required=b.DoNotPlace?0:checked(b.Quantity*builds+b.ExtraQuantity);
    var line=new PlanLine{Bom=b,Required=required,Candidates=new List<StockItem>(),Allocations=new List<Allocation>()};
    result.Add(line);
    if(b.DoNotPlace){line.Status="Skipped";continue;}
    bool lc=K(b.Lcsc).Length>0,mp=K(b.Mpn).Length>0;
    List<StockItem> good;
    if(lc||mp){
     var seen=index.ByIdentifier(b).Where(s=>Has(b.Lcsc,"LCSC",s.Lcsc,s.Aliases)||Has(b.Mpn,"MPN",s.Mpn,s.Aliases)).ToList();
     good=seen.Where(s=>(!lc||Has(b.Lcsc,"LCSC",s.Lcsc,s.Aliases))&&(!mp||Has(b.Mpn,"MPN",s.Mpn,s.Aliases))&&IdentityCompatible(b,s)).ToList();
     if(seen.Count!=good.Count){line.Status="Ambiguous";line.Candidates=seen;continue;}
    }else{good=index.ByNatural(b).Where(s=>Natural(b,s)).ToList();}
    line.Candidates=good;
    if(good.Count==0){line.Candidates=index.ByPossible(b).Where(s=>Possible(b,s)).Take(20).ToList();line.Status=line.Candidates.Count>0?"Ambiguous":"NotFound";if(line.Status=="NotFound")line.Shortage=required;continue;}
    if(good.Count>1){
     string mpn=K(good[0].Mpn),lcsc=K(good[0].Lcsc),package=P(good[0].Package),spec=K(good[0].Spec);
     bool sameCatalog=!lc&&!mp&&good[0].CatalogId>0&&good.All(x=>x.CatalogId==good[0].CatalogId);
     bool compatibleLocations=good.All(x=>P(x.Package)==package&&K(x.Spec)==spec);
     bool sameExplicit=(lc||mp)&&(mpn.Length>0||lcsc.Length>0)&&good.All(x=>K(x.Mpn)==mpn&&K(x.Lcsc)==lcsc);
     if(!compatibleLocations||!(sameCatalog||sameExplicit)){
      line.Status="Ambiguous";continue;
     }
    }
    int count=good.Select(s=>Mode(s)).Max();int remain=required;
    var actual=good.Where(x=>Mode(x)==count).OrderByDescending(x=>x.LastConfirmed).ThenBy(x=>x.Id).ToList();
    if(count==0){line.Status="ExistsOnly";continue;}
    foreach(var item in actual)line.Available=checked(line.Available+rem[item.Id]);
    if(count==1){
     line.Status=line.Available>=required?"ApproximateEnough":"ApproximateInsufficient";
     // Track virtual reservation for subsequent rows; never produce deductions.
     foreach(var item in actual){int n=Math.Min(rem[item.Id],remain);rem[item.Id]-=n;remain-=n;}
     continue;
    }
    foreach(var item in actual){
     int n=Math.Min(rem[item.Id],remain);if(n==0)continue;
     rem[item.Id]-=n;remain-=n;line.Allocations.Add(new Allocation{StockId=item.Id,Location=item.Location,Quantity=n});
    }
    line.Shortage=remain;line.Status=remain==0?"ExactAvailable":"ExactShortage";
   }
   return result;
  }
 }
}


