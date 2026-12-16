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
  public static List<TabularRow> ReadFile(string path){
   var f=new FileInfo(path);
   if(f.Length>Limit)throw new FormatException("文件超过 16 MB，请拆分。");
   if(String.Equals(f.Extension,".xlsx",StringComparison.OrdinalIgnoreCase))
     using(var s=f.OpenRead())return ReadXlsx(s);
   return Parse(Bom.BomParser.Decode(File.ReadAllBytes(path)));
  }
  public static List<TabularRow> Parse(string input){
   if(input==null||input.Length>Limit)throw new FormatException("输入文本无效或过大。");
   input=input.TrimStart('\uFEFF');
   char sep=',', quote='"';bool quoted=false;
   for(int i=0;i<input.Length;i++){
    char c=input[i];if(c==quote){if(quoted&&i+1<input.Length&&input[i+1]==quote)i++;else quoted=!quoted;}
    else if(!quoted&&(c=='\r'||c=='\n')){if(i>0)break;}
    else if(!quoted&&c=='\t'){sep='\t';break;}
    else if(!quoted&&(c=='，'||c==';')&&sep==',')sep=c;
    else if(!quoted&&c==',')sep=',';
   }
   var rows=new List<TabularRow>();var cells=new List<string>();var b=new StringBuilder();
   int line=1,start=1; bool close=false;quoted=false;string error=null;
   Action add=delegate{
    cells.Add(b.ToString());
    if(error!=null || cells.Any(x=>!String.IsNullOrWhiteSpace(x)))rows.Add(new TabularRow{Number=start,Cells=cells.ToArray(),Error=error});
    cells.Clear();b.Clear();error=null;close=false;
   };
   for(int i=0;i<input.Length;i++){
    char c=input[i];
    if(quoted){if(c==quote){if(i+1<input.Length&&input[i+1]==quote){b.Append(quote);i++;}else{quoted=false;close=true;}}
     else {b.Append(c);if(c=='\n'||c=='\r'&&(i+1==input.Length||input[i+1]!='\n'))line++;} continue;}
    if(c=='\r'||c=='\n'){if(c=='\r'&&i+1<input.Length&&input[i+1]=='\n')i++;add();start=++line;continue;}
    if(c==sep){cells.Add(b.ToString());b.Clear();close=false;continue;}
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
    using(var z=new ZipArchive(s,ZipArchiveMode.Read,true)){
     var sheet=Nodes(Read(z,"xl/workbook.xml"),"sheet").FirstOrDefault(x=>String.IsNullOrEmpty(Attr(x,"state"))||Attr(x,"state")=="visible");
     if(sheet==null)throw new FormatException("没有可见工作表。");
     var rel=Nodes(Read(z,"xl/_rels/workbook.xml.rels"),"Relationship").FirstOrDefault(x=>Attr(x,"Id")==Attr(sheet,"id"));
     var target=rel==null?null:Attr(rel,"Target");
     if(String.IsNullOrEmpty(target)||Attr(rel,"TargetMode")=="External"||target.Contains("..")||target.Contains("\\")||target.Contains(":"))throw new FormatException("不支持外部或异常工作表路径。");
     var ss=z.GetEntry("xl/sharedStrings.xml")==null?new string[0]:Nodes(Read(z,"xl/sharedStrings.xml"),"si").Select(x=>String.Concat(Nodes(x,"t").Select(t=>t.Value))).ToArray();
     var rows=new List<TabularRow>();
     foreach(var row in Nodes(Read(z,target.StartsWith("/")?target.Substring(1):"xl/"+target),"row")){
      int n;if(!Int32.TryParse(Attr(row,"r"),out n))n=rows.Count+1;string err=null;
      var a=new List<string>();int next=1;
      foreach(var c in row.Elements().Where(x=>x.Name.LocalName=="c")){
       int col=0;
       foreach(char ch in Attr(c,"r")??""){if(ch<'A'||ch>'Z')break;col=col*26+ch-'A'+1;if(col>256)throw new FormatException("工作表列超过 256。");}
       if(col==0)col=next;next=col+1;if(col>256)throw new FormatException("工作表列超过 256。");
       while(a.Count<col)a.Add("");
       var t=Attr(c,"t");var v=Nodes(c,"v").Select(x=>x.Value).FirstOrDefault()??"";
       if(t=="s"){int i;if(!Int32.TryParse(v,out i)||i<0||i>=ss.Length){err="共享文本索引无效。";v="";}else v=ss[i];}
       else if(t=="inlineStr")v=String.Concat(Nodes(c,"t").Select(x=>x.Value));
       if(t=="e"||Nodes(c,"f").Any())err="请先把公式转换为值，并修正错误单元格。";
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
    v=v??"";var t=v.TrimStart();if(t.Length>0&&"=+-@".IndexOf(t[0])>=0)v="'"+v;return "\""+v.Replace("\"","\"\"")+"\"";})));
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
