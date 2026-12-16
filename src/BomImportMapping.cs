using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Inventory.Bom {
 public sealed class BomImportMapping {
  public int HeaderRow=1;
  public string Worksheet;
  public char? Delimiter;
  public IDictionary<string,int> Columns=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
 }
 public sealed class BomImportRow {
  public int Number;
  public string[] Cells;
 }
 public sealed class BomImportSheet {
  public string Name;
  public char? Delimiter;
  public List<BomImportRow> Rows;
  public BomImportMapping SuggestedMapping;
 }
 public static partial class BomParser {
  public static readonly IReadOnlyList<string> MappingFields=Array.AsReadOnly(new[]{
   "Reference","Name","Value","Package","Spec","Mpn","Lcsc","Quantity","Dnp","Mount"});
  static int[] MappedColumns(BomImportMapping map,int width) {
   if(map.HeaderRow<1||map.Columns==null)throw new FormatException("请指定有效表头行和字段。");
   var columns=Enumerable.Repeat(-1,MappingFields.Count).ToArray();
   var used=new HashSet<int>();
   foreach(var pair in map.Columns) {
    int i=-1;
    for(int k=0;k<MappingFields.Count;k++)if(String.Equals(MappingFields[k],pair.Key,StringComparison.OrdinalIgnoreCase))i=k;
    if(i<0)throw new FormatException("未知字段："+pair.Key);
    if(pair.Value==-1)continue;
    if(pair.Value<0||pair.Value>=width)throw new FormatException("字段指向不存在的列："+pair.Key);
    if(!used.Add(pair.Value)||columns[i]>=0)throw new FormatException("同一列不能映射到多个字段："+pair.Key);
    columns[i]=pair.Value;
   }
   if((columns[7]<0&&columns[0]<0)||new[]{1,2,5,6}.All(i=>columns[i]<0))throw new FormatException("请映射数量或位号，并至少映射一个物料识别字段。");
   return columns;
  }
  static List<Row> TextRows(string text,char? delimiter,out char selected) {
   if(String.IsNullOrWhiteSpace(text)||text.Length>Limit)throw new FormatException("导入文本为空或超出大小限制。");
   text=text.TrimStart('\uFEFF');
   var first=text.Split('\n')[0].TrimEnd('\r');
   int offset=0;
   if(first.Length==5&&first.StartsWith("sep=",StringComparison.OrdinalIgnoreCase)){
    if(!delimiter.HasValue)delimiter=first[4];
    int end=text.IndexOf('\n');text=end<0?"":text.Substring(end+1);offset=1;
   }
   List<Row> best=null; int bestScore=Int32.MinValue;selected='\t';FormatException last=null;
   foreach(char sep in delimiter.HasValue?new[]{delimiter.Value}:new[]{'\t',',',';'}){
    if(sep=='\r'||sep=='\n'||sep=='"'||sep=='\0')throw new FormatException("不支持该分隔符。");
    List<Row> rows;
    try{rows=Delimited(text,sep);}catch(FormatException ex){last=ex;continue;}
    if(offset!=0)foreach(var row in rows)row.Number+=offset;
    var sample=rows.Where(r=>r.Cells.Any(c=>!String.IsNullOrWhiteSpace(c))).Take(30).ToList();
    var shapes=sample.Where(r=>r.Cells.Length>1).GroupBy(r=>r.Cells.Length).Select(g=>g.Count()).DefaultIfEmpty(0).Max();
    var recognized=GuessMapping("",rows,sep);
    int score=shapes*10+((recognized!=null)?1000:0);
    if(best==null||score>bestScore){best=rows;bestScore=score;selected=sep;}
   }
   if(best==null)throw last??new FormatException("无法读取分隔文本。");
   return best;
  }
  static BomImportMapping GuessMapping(string name,List<Row> rows,char? delimiter){
   foreach(var row in rows.Take(20)){
    int[] cols;
    try{cols=Columns(row.Cells);}catch(FormatException){continue;}
    if(!Header(cols))continue;
    var map=new BomImportMapping{HeaderRow=row.Number,Worksheet=name,Delimiter=delimiter};
    for(int i=0;i<cols.Length;i++)if(cols[i]>=0)map.Columns.Add(MappingFields[i],cols[i]);
    return map;
   }
   return null;
  }
  static BomImportSheet Describe(string name,List<Row> rows,char? delimiter,bool previewOnly) {
   return new BomImportSheet{Name=name,Delimiter=delimiter,SuggestedMapping=GuessMapping(name,rows,delimiter),
    Rows=(previewOnly?rows.Take(100):rows).Select(r=>new BomImportRow{Number=r.Number,Cells=r.Cells}).ToList()};
  }
  public static List<BomImportSheet> InspectText(string text){
   char sep;return new List<BomImportSheet>{Describe("",TextRows(text,null,out sep),sep,true)};
  }
  public static List<BomImportSheet> InspectFile(string path){
   using(var file=File.OpenRead(path)){
    if(String.Equals(Path.GetExtension(path),".xlsx",StringComparison.OrdinalIgnoreCase))
    { Inventory.TabularFiles.ValidateImportStream(file); return ReadSheets(file).Select(p=>Describe(p.Key,p.Value,null,true)).ToList(); }
    return InspectText(Decode(ReadBytes(file,Limit)));
   }
  }
  public static List<BomLine> ParseFile(string path,BomImportMapping mapping){
   if(mapping==null)return ParseFile(path);
   using(var file=File.OpenRead(path))
    return String.Equals(Path.GetExtension(path),".xlsx",StringComparison.OrdinalIgnoreCase)?ParseXlsx(file,mapping):ParseText(Decode(ReadBytes(file,Limit)),mapping);
  }
  public static List<BomLine> ParseText(string text,BomImportMapping mapping){
   if(mapping==null)return ParseText(text);
   char separator;return ConvertRows(TextRows(text,mapping.Delimiter,out separator),mapping);
  }
  public static List<BomLine> ParseXlsx(Stream stream,BomImportMapping mapping){
   Inventory.TabularFiles.ValidateImportStream(stream);
   if(mapping==null)return ParseXlsx(stream);
   foreach(var sheet in ReadSheets(stream)){
    if(String.IsNullOrEmpty(mapping.Worksheet)||String.Equals(sheet.Key,mapping.Worksheet,StringComparison.Ordinal))
     return ConvertRows(sheet.Value,mapping);
   }
   throw new FormatException("找不到所选的可见工作表："+mapping.Worksheet);
  }
 }
}
