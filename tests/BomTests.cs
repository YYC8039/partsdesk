using System;using System.IO;using System.IO.Compression;using System.Text;using System.Linq;using System.Collections.Generic;using Inventory.Bom;
internal static class BomTests {
 static void Assert(bool b,string n){if(!b)throw new Exception(n);}
 static void Bad(Action a){try{a();}catch(FormatException){return;}throw new Exception("expected FormatException");}
 static void Put(ZipArchive z,string p,string x){using(var w=new StreamWriter(z.CreateEntry(p).Open()))w.Write(x);}
 static int Main(){
  var a=BomParser.ParseText("Comment,Designator,Footprint,LCSC Part #,Qty\n\"10uF, X5R\",\"C1,C2\",0603,C96446,2");
  Assert(a.Count==1&&a[0].Quantity==2&&a[0].Lcsc=="C96446"&&a[0].Value=="10uF, X5R","quoted CSV");
  var t=BomParser.ParseText("位号\t参数\t封装\nC1，C2\t100nF\t0603");
  Assert(t[0].Quantity==2,"TSV Chinese");
  Bad(()=>BomParser.ParseText("MPN,Qty\nABC,2.5"));Bad(()=>BomParser.ParseText("MPN,Qty\nABC,2147483648"));Bad(()=>BomParser.ParseText("MPN,Qty\nABC,"));
  Assert(BomParser.ParseText("MPN,Qty,DNP\nX,,yes")[0].DoNotPlace,"DNP");
  Assert(BomParser.Decode(Encoding.GetEncoding(54936).GetBytes("位号\t数量"))=="位号\t数量","GB18030");
  Assert(BomParser.Decode(Encoding.Unicode.GetBytes("MPN,Qty\nABC,2")).Contains("ABC"),"UTF16 no BOM");
  using(var m=new MemoryStream()){
   using(var z=new ZipArchive(m,ZipArchiveMode.Create,true)){
    Put(z,"xl/workbook.xml","<workbook xmlns:r='urn:rels'><sheets><sheet name='bom' r:id='rId7'/></sheets></workbook>");
    Put(z,"xl/_rels/workbook.xml.rels","<Relationships><Relationship Id='rId7' Target='worksheets/bom.xml'/></Relationships>");
    Put(z,"xl/sharedStrings.xml","<sst><si><t>MPN</t></si><si><r><t>AB</t></r><r><t>C</t></r></si></sst>");
    Put(z,"xl/worksheets/bom.xml","<worksheet><sheetData><row r='4'><c t='s' r='A4'><v>0</v></c><c t='inlineStr' r='C4'><is><t>Qty</t></is></c></row><row r='5'><c t='s' r='A5'><v>1</v></c><c r='C5'><v>3</v></c></row></sheetData></worksheet>");
   }
   m.Position=0;var x=BomParser.ParseXlsx(m);Assert(x[0].Mpn=="ABC"&&x[0].SourceRow==5&&x[0].Quantity==3,"XLSX sparse/relationship");
  }
  var s=new StockItem{Id=1,Lcsc="C96446",Quantity=5,Mode="Exact",Location="A1"};
  var p=BomMatcher.Plan(new[]{a[0],a[0]},new[]{s},2);
  Assert(p[0].Status=="ExactAvailable"&&p[0].Allocations[0].Quantity==4&&p[1].Shortage==3&&s.Quantity==5,"reservation");
  s.Mode="Approximate";p=BomMatcher.Plan(new[]{a[0],a[0]},new[]{s},2);
  Assert(p[0].Status=="ApproximateEnough"&&p[1].Status=="ApproximateInsufficient"&&p[0].Allocations.Count==0&&p[1].Shortage==null,"approx no deduction");
  s.Mode="Existence";p=BomMatcher.Plan(a,new[]{s},1);Assert(p[0].Status=="ExistsOnly","existence");
  a[0].Mpn="OTHER";p=BomMatcher.Plan(a,new[]{s},1);Assert(p[0].Status=="Ambiguous","conflicting IDs");
  Assert(BomMatcher.NormalizeValue("100nF","C")==BomMatcher.NormalizeValue("0.1μF","C"),"cap normalize");
  Assert(BomMatcher.NormalizeValue("1m","R")!=BomMatcher.NormalizeValue("1M","R"),"case matters");
  Console.WriteLine("BOM tests passed"); return 0;
 }
}
