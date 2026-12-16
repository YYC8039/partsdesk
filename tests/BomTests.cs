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
   m.Position=0;var sheetMap=new BomImportMapping{HeaderRow=4,Worksheet="bom"};sheetMap.Columns["Mpn"]=0;sheetMap.Columns["Quantity"]=2;
   Assert(BomParser.ParseXlsx(m,sheetMap).Single().SourceRow==5,"manual workbook sheet sparse");
   m.Position=0;sheetMap.Worksheet="missing";Bad(()=>BomParser.ParseXlsx(m,sheetMap));
  }
  var s=new StockItem{Id=1,Lcsc="C96446",Package="0603",Value="10uF, X5R",Quantity=5,Mode="Exact",Location="A1"};
  var p=BomMatcher.Plan(new[]{a[0],a[0]},new[]{s},2);
  Assert(p[0].Status=="ExactAvailable"&&p[0].Allocations[0].Quantity==4&&p[1].Shortage==3&&s.Quantity==5,"reservation");
  s.Mode="Approximate";p=BomMatcher.Plan(new[]{a[0],a[0]},new[]{s},2);
  Assert(p[0].Status=="ApproximateEnough"&&p[1].Status=="ApproximateInsufficient"&&p[0].Allocations.Count==0&&p[1].Shortage==null,"approx no deduction");
  s.Mode="Existence";p=BomMatcher.Plan(a,new[]{s},1);Assert(p[0].Status=="ExistsOnly","existence");
  a[0].Mpn="OTHER";p=BomMatcher.Plan(a,new[]{s},1);Assert(p[0].Status=="Ambiguous","conflicting IDs");
  Assert(BomMatcher.NormalizeValue("100nF","C")==BomMatcher.NormalizeValue("0.1μF","C"),"cap normalize");
  Assert(BomMatcher.NormalizeValue("1m","R")!=BomMatcher.NormalizeValue("1M","R"),"case matters");
  Assert(new[]{"10K","10kΩ","10000Ω"}.Select(v=>BomMatcher.NormalizeValue(v,"R")).Distinct().Count()==1,"ohm suffix");
  Assert(new[]{"104","0.1uF","100nF"}.Select(v=>BomMatcher.NormalizeValue(v,"C")).Distinct().Count()==1,"capacitor code");
  Assert(BomMatcher.NormalizeValue("104","")== "raw:104" && BomMatcher.NormalizeValue("104","R")!="C:0.0000001","only confirmed capacitor");
  var map=new BomImportMapping{HeaderRow=2,Delimiter=';'};
  map.Columns["Quantity"]=0;map.Columns["Value"]=1;map.Columns["Reference"]=2;
  var manual="Project notes"+Environment.NewLine+"n;item;ref"+Environment.NewLine+"2;100nF;C1,C2";
  var typed=BomParser.ParseText(manual,map);
  Assert(typed.Single().Quantity==2&&typed.Single().SourceRow==3,"manual header/fields/source row");
  Assert(BomParser.InspectText(manual).Single().Rows.Count==3,"inspect unmapped header");
  map.Columns["Package"]=2; Bad(()=>BomParser.ParseText(manual,map));map.Columns.Remove("Package");
  Bad(()=>BomParser.ParseText("MPN,Qty,Reference\nA,1,R1\nB,2,R1"));
  var requirement=new BomLine{Name="C",Reference="C1",Value="104",Package="0603",Spec="50V 5% X7R",Lcsc="C1",Quantity=1};
  var insufficientSpec=new StockItem{Id=2,Name="C",Lcsc="C1",Value="100nF",Package="0603",Spec="25V 5% X7R",Mode="exact",Quantity=10};
  var match=BomMatcher.Plan(new[]{requirement},new[]{insufficientSpec},1).Single();
  Assert(match.Status=="Ambiguous"&&match.Allocations.Count==0&&match.Candidates.Count==1,"same ID does not override voltage");
  insufficientSpec.Spec=requirement.Spec;insufficientSpec.Package="";
  Assert(BomMatcher.Plan(new[]{requirement},new[]{insufficientSpec},1).Single().Allocations.Count==0,"missing required package");
  insufficientSpec.Package=requirement.Package;
  Assert(BomMatcher.Plan(new[]{requirement},new[]{insufficientSpec},1).Single().Status=="ExactAvailable","same ID package spec and canonical value");
  requirement.Lcsc=""; requirement.Quantity=3; insufficientSpec.CatalogId=9;insufficientSpec.Quantity=1;
  var other=new StockItem{Id=3,CatalogId=9,Name="C",Value="0.1uF",Package="0603",Spec="50V 5% X7R",Mode="exact",Quantity=2};
  Assert(BomMatcher.Plan(new[]{requirement},new[]{insufficientSpec,other},1).Single().Allocations.Count==2,"same catalog multiple drawers");
  other.CatalogId=8;
  Assert(BomMatcher.Plan(new[]{requirement},new[]{insufficientSpec,other},1).Single().Status=="Ambiguous","different catalog groups");
  other.CatalogId=9;other.Lcsc="C2";requirement.Lcsc="C1";requirement.Mpn="other";
  Assert(BomMatcher.Plan(new[]{requirement},new[]{insufficientSpec,other},1).Single().Status=="Ambiguous","catalog cannot override conflicting identifiers");
  var spare=new BomLine{Quantity=3,ExtraQuantity=2,Mpn="SPARE"};
  var noStock=new StockItem[0];
  var sparePlan=BomMatcher.Plan(new[]{spare},noStock,2).Single();
  Assert(sparePlan.Required==8&&sparePlan.Shortage==8,"build multiplier plus per-line spares");
  spare.DoNotPlace=true;
  Assert(BomMatcher.Plan(new[]{spare},noStock,2).Single().Required==0,"DNP ignores spares");
  spare.DoNotPlace=false;spare.ExtraQuantity=-1;
  try{BomMatcher.Plan(new[]{spare},noStock,2);throw new Exception("expected negative spare rejection");}catch(ArgumentException){}
  spare.Quantity=Int32.MaxValue;spare.ExtraQuantity=1;
  try{BomMatcher.Plan(new[]{spare},noStock,1);throw new Exception("expected spare addition overflow");}catch(OverflowException){}
  try{BomMatcher.Plan(new[]{spare},noStock,2);throw new Exception("expected quantity multiplication overflow");}catch(OverflowException){}
  Console.WriteLine("BOM tests passed"); return 0;
 }
}
