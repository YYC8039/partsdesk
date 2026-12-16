using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace Inventory {
 public sealed class TabularRow {
  public int Number; public string Error; public string[] Cells;
  public string At(int i){return Cells!=null&&i>=0&&i<Cells.Length?(Cells[i]??"").Trim():"";}
 }
 public static class TabularFiles {
  const int Limit=16*1024*1024;

  public const int MaxImportRows=50000, MaxImportColumns=256, MaxImportCells=1000000;
  public static void ValidateImportStream(Stream s){
   if(s==null||!s.CanRead||!s.CanSeek)throw new FormatException("工作簿需要可读取并可定位的文件。");
   if(s.Length>Limit)throw new FormatException("文件超过 16 MiB，请拆分。");
  }
  public static void ValidateWorkbookArchive(ZipArchive archive){
   if(archive.Entries.Count>1000)throw new FormatException("工作簿 ZIP 条目过多。");
   long total=0;
   var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
   foreach(var e in archive.Entries){
    string name=e.FullName;
    if(String.IsNullOrEmpty(name)||name[0]=='/'||name.Contains("\\")||name.Contains(":")||
       name.Split('/').Any(p=>p==".."||p==".")||!names.Add(name))
     throw new FormatException("工作簿中包含重复或异常的 ZIP 路径。");
    if(e.Length<0||e.Length>64L*1024*1024-total)throw new FormatException("工作簿解压总量超过 64 MiB。");
    total+=e.Length;
   }
  }
  static byte[] ReadImportBytes(Stream s){
   using(var output=new MemoryStream()){
    var buf=new byte[8192];int n;
    while((n=s.Read(buf,0,buf.Length))>0){
     if(output.Length+n>Limit)throw new FormatException("文件超过 16 MiB，请拆分。");
     output.Write(buf,0,n);
    }
    return output.ToArray();
   }
  }
  static void CheckShape(int rows,int cols,long cells){
   if(rows>MaxImportRows||cols>MaxImportColumns||cells>MaxImportCells)
    throw new FormatException("导入上限：50000 行、256 列、100 万个单元格。");
  }
  public static List<TabularRow> ReadFile(string path){
   var f=new FileInfo(path);
   if(f.Length>Limit)throw new FormatException("文件超过 16 MB，请拆分。");
   if(String.Equals(f.Extension,".xlsx",StringComparison.OrdinalIgnoreCase))
     using(var s=f.OpenRead())return ReadXlsx(s);
   if(!new[]{".csv",".tsv",".txt"}.Contains(f.Extension,StringComparer.OrdinalIgnoreCase))throw new FormatException("支持 CSV、TSV、TXT 和 XLSX 文件。");
   using(var stream=f.OpenRead())return Parse(Bom.BomParser.Decode(ReadImportBytes(stream)));
  }
  public static List<TabularRow> Parse(string input){
   if(input==null||input.Length>Limit)throw new FormatException("输入文本无效或过大。");
   input=input.TrimStart('\uFEFF');
   char sep=',', quote='"';bool quoted=false; int offset=0;
   int firstEnd=input.IndexOfAny(new[]{'\r','\n'});
   var first=firstEnd<0?input:input.Substring(0,firstEnd);
   bool nonblank=false; bool directive=first.Length==5&&first.StartsWith("sep=",StringComparison.OrdinalIgnoreCase);
   if(directive){
    sep=first[4]; if(sep!=','&&sep!=';'&&sep!='\t'&&sep!='，')throw new FormatException("不支持 sep= 分隔符。");
    int skip=firstEnd<0?input.Length:firstEnd+1;
    if(skip<input.Length&&input[skip]=='\n'&&input[skip-1]=='\r')skip++;
    input=input.Substring(skip);offset=1;
   }
   for(int i=0;!directive&&i<input.Length;i++){
    char c=input[i];if(c==quote){if(quoted&&i+1<input.Length&&input[i+1]==quote)i++;else quoted=!quoted;}
    else if(!quoted&&(c=='\r'||c=='\n')){if(nonblank)break;}
    else if(!quoted&&c=='\t'){sep='\t';break;}
    else if(!quoted&&(c=='，'||c==';')&&sep==',')sep=c;
    else if(!quoted&&c==',')sep=',';
    if(!Char.IsWhiteSpace(c))nonblank=true;
   }
   var rows=new List<TabularRow>();var cells=new List<string>();var b=new StringBuilder();
   int line=1+offset,start=1+offset;long cellCount=0; bool close=false;quoted=false;string error=null;
   Action add=delegate{
    cells.Add(b.ToString());
    if(error!=null || cells.Any(x=>!String.IsNullOrWhiteSpace(x))){cellCount+=cells.Count;CheckShape(rows.Count+1,cells.Count,cellCount);rows.Add(new TabularRow{Number=start,Cells=cells.ToArray(),Error=error});}
    cells.Clear();b.Clear();error=null;close=false;
   };
   for(int i=0;i<input.Length;i++){
    char c=input[i];
    if(quoted){if(c==quote){if(i+1<input.Length&&input[i+1]==quote){b.Append(quote);i++;}else{quoted=false;close=true;}}
     else {b.Append(c);if(c=='\n'||c=='\r'&&(i+1==input.Length||input[i+1]!='\n'))line++;} continue;}
    if(c=='\r'||c=='\n'){if(c=='\r'&&i+1<input.Length&&input[i+1]=='\n')i++;add();start=++line;continue;}
    if(c==sep){CheckShape(rows.Count+1,cells.Count+2,cellCount);cells.Add(b.ToString());b.Clear();close=false;continue;}
    if(c==quote&&b.Length==0&&!close){quoted=true;continue;}
    if(close&&!Char.IsWhiteSpace(c)||c==quote)error="引号或列分隔格式无效。";
    if(!close)b.Append(c);
   }
   if(quoted)error="引用字段的引号没有闭合。";
   if(error!=null||b.Length>0||cells.Count>0||close)add();
   return rows;
  }
  static XDocument Read(ZipArchive a,string name){
   var e=a.GetEntry(name);if(e==null||e.Length>Limit)throw new FormatException("工作簿缺少 "+name+" 或数据过大。");
   using(var s=e.Open())using(var r=XmlReader.Create(s,new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=Limit}))return XDocument.Load(r);
  }
  static IEnumerable<XElement> Nodes(XContainer r,string n){return r.Descendants().Where(x=>x.Name.LocalName==n);}
  static string Attr(XElement e,string n){return (string)e.Attributes().FirstOrDefault(x=>x.Name.LocalName==n);}
  public static List<TabularRow> ReadXlsx(Stream s){
   try {
    ValidateImportStream(s);
    using(var z=new ZipArchive(s,ZipArchiveMode.Read,true)){
     ValidateWorkbookArchive(z);
     var sheet=Nodes(Read(z,"xl/workbook.xml"),"sheet").FirstOrDefault(x=>String.IsNullOrEmpty(Attr(x,"state"))||Attr(x,"state")=="visible");
     if(sheet==null)throw new FormatException("没有可见工作表。");
     var rel=Nodes(Read(z,"xl/_rels/workbook.xml.rels"),"Relationship").FirstOrDefault(x=>Attr(x,"Id")==Attr(sheet,"id"));
     var target=rel==null?null:Attr(rel,"Target");
     if(String.IsNullOrEmpty(target)||Attr(rel,"TargetMode")=="External"||target.Contains("..")||target.Contains("\\")||target.Contains(":"))throw new FormatException("不支持外部或异常工作表路径。");
     var ss=z.GetEntry("xl/sharedStrings.xml")==null?new string[0]:Nodes(Read(z,"xl/sharedStrings.xml"),"si").Select(x=>String.Concat(Nodes(x,"t").Select(t=>t.Value))).ToArray();
     var rows=new List<TabularRow>(); int physical=0,lastRow=0;long usedCells=0,expandedText=0;
     foreach(var row in Nodes(Read(z,target.StartsWith("/")?target.Substring(1):"xl/"+target),"row")){
      int n;var label=Attr(row,"r");if(label==null)n=lastRow+1;
      else if(!Int32.TryParse(label,NumberStyles.None,CultureInfo.InvariantCulture,out n)||n<=lastRow||n>1048576)throw new FormatException("工作表行号无效、重复或无序。");
      lastRow=n;CheckShape(++physical,0,usedCells);string err=null;
      var a=new List<string>();int next=1;
      foreach(var c in row.Elements().Where(x=>x.Name.LocalName=="c")){
       int col=0;
       foreach(char ch in Attr(c,"r")??""){if(ch<'A'||ch>'Z')break;col=col*26+ch-'A'+1;if(col>256)throw new FormatException("工作表列超过 256。");}
       if(col==0)col=next;if(col<next)throw new FormatException("工作表第 "+n+" 行存在重复或逆序单元格。");next=col+1;if(col>256)throw new FormatException("工作表列超过 256。");
       usedCells+=col-a.Count;CheckShape(physical,col,usedCells);
       while(a.Count<col)a.Add("");
       var t=Attr(c,"t");var v=Nodes(c,"v").Select(x=>x.Value).FirstOrDefault()??"";
       if(t=="s"){int i;if(!Int32.TryParse(v,out i)||i<0||i>=ss.Length){err="共享文本索引无效。";v="";}else v=ss[i];}
       else if(t=="inlineStr")v=String.Concat(Nodes(c,"t").Select(x=>x.Value));
       if(t=="e"||Nodes(c,"f").Any())err="请先把公式转换为值，并修正错误单元格。";
       expandedText+=v.Length;if(expandedText>Limit)throw new FormatException("工作表展开文本超过 16 MiB。");
       a[col-1]=v;
      }
      if(err!=null||a.Any(x=>!String.IsNullOrWhiteSpace(x)))rows.Add(new TabularRow{Number=n,Cells=a.ToArray(),Error=err});
     }
     return rows;
    }
   }catch(InvalidDataException ex){throw new FormatException("不是可读的 XLSX 工作簿。",ex);}
   catch(XmlException ex){throw new FormatException("工作簿的 XML 已损坏。",ex);}
  }
  public static void WriteCsv(TextWriter w,IEnumerable<string[]> rows){
   foreach(var r in rows)w.WriteLine(String.Join(",",r.Select(v=>{
    v=v??"";var t=v.TrimStart().Normalize(NormalizationForm.FormKC);if((t.Length>0&&"=+-@".IndexOf(t[0])>=0)||(v.Length>0&&"\t\r\n".IndexOf(v[0])>=0))v="'"+v;return "\""+v.Replace("\"","\"\"")+"\"";})));
  }
  static void Put(ZipArchive z,string path,string xml){using(var w=new StreamWriter(z.CreateEntry(path).Open(),new UTF8Encoding(false)))w.Write(xml);}
  public static void WriteXlsx(Stream stream,IEnumerable<string[]> rows){
   const string ns="http://schemas.openxmlformats.org/spreadsheetml/2006/main",rs="http://schemas.openxmlformats.org/officeDocument/2006/relationships",pr="http://schemas.openxmlformats.org/package/2006/relationships";
   using(var z=new ZipArchive(stream,ZipArchiveMode.Create,true)){
    Put(z,"[Content_Types].xml","<Types xmlns='http://schemas.openxmlformats.org/package/2006/content-types'><Default Extension='rels' ContentType='application/vnd.openxmlformats-package.relationships+xml'/><Default Extension='xml' ContentType='application/xml'/><Override PartName='/xl/workbook.xml' ContentType='application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml'/><Override PartName='/xl/worksheets/sheet1.xml' ContentType='application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml'/></Types>");
    Put(z,"_rels/.rels","<Relationships xmlns='"+pr+"'><Relationship Id='rId1' Type='"+rs+"/officeDocument' Target='xl/workbook.xml'/></Relationships>");
    Put(z,"xl/workbook.xml","<workbook xmlns='"+ns+"' xmlns:r='"+rs+"'><sheets><sheet name='库存' sheetId='1' r:id='rId1'/></sheets></workbook>");
    Put(z,"xl/_rels/workbook.xml.rels","<Relationships xmlns='"+pr+"'><Relationship Id='rId1' Type='"+rs+"/worksheet' Target='worksheets/sheet1.xml'/></Relationships>");
    using(var dst=z.CreateEntry("xl/worksheets/sheet1.xml").Open())
    using(var w=XmlWriter.Create(dst,new XmlWriterSettings{Encoding=new UTF8Encoding(false)})){
     w.WriteStartElement("worksheet",ns);w.WriteStartElement("sheetData",ns);
     int n=0;foreach(var r in rows){w.WriteStartElement("row",ns);w.WriteAttributeString("r",(++n).ToString(CultureInfo.InvariantCulture));
      foreach(var c in r){w.WriteStartElement("c",ns);w.WriteAttributeString("t","inlineStr");w.WriteStartElement("is",ns);w.WriteStartElement("t",ns);
       w.WriteAttributeString("xml","space","http://www.w3.org/XML/1998/namespace","preserve");w.WriteString(c??"");w.WriteEndElement();w.WriteEndElement();w.WriteEndElement();}
      w.WriteEndElement();}
     w.WriteEndElement();w.WriteEndElement();
    }
   }
  }
 }
}
