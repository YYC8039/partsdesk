using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using Inventory.Bom;

internal static class BomReleaseTests {
 static void Check(bool ok,string name){if(!ok)throw new Exception(name);}
 static void Reject<T>(Action run,string name) where T:Exception{
  try{run();}catch(T){return;}throw new Exception("Expected "+typeof(T).Name+": "+name);
 }
 static void Put(ZipArchive archive,string path,string contents){
  using(var writer=new StreamWriter(archive.CreateEntry(path).Open()))writer.Write(contents);
 }
 static MemoryStream Workbook(string cell){
  var stream=new MemoryStream();
  using(var z=new ZipArchive(stream,ZipArchiveMode.Create,true)){
   Put(z,"xl/workbook.xml","<workbook xmlns:r='urn:rels'><sheets><sheet name='BOM' r:id='r1'/></sheets></workbook>");
   Put(z,"xl/_rels/workbook.xml.rels","<Relationships><Relationship Id='r1' Target='worksheets/bom.xml'/></Relationships>");
   Put(z,"xl/worksheets/bom.xml","<worksheet><sheetData><row r='1'><c t='inlineStr' r='A1'><is><t>MPN</t></is></c><c t='inlineStr' r='B1'><is><t>Qty</t></is></c></row><row r='2'><c t='inlineStr' r='A2'><is><t>ABC</t></is></c>"+cell+"</row></sheetData></worksheet>");
  }
  stream.Position=0;return stream;
 }
 static int Main(){
  const string head="MPN,Qty,Reference,DNP\n";
  Reject<FormatException>(()=>BomParser.ParseText(head+"A,1,R1,\nB,1,\uff32\uff11,"),"full-width and ASCII duplicate");
  Reject<FormatException>(()=>BomParser.ParseText(head+"A,2,R1-R2,"),"unexpanded range cannot hide a duplicate");
  Reject<FormatException>(()=>BomParser.ParseText(head+"A,2,\"R1,r1\","),"duplicate in one row");
  var dnp=BomParser.ParseText(head+"A,1,R1,yes\nA,2,r1,no");
  Check(dnp[0].DoNotPlace&&dnp[1].Quantity==2,"DNP excluded and explicit quantity retained");
  Check(BomParser.ParseText("Value,Reference\n10k,\uff32\uff11").Single().Quantity==1,"full-width quantity inference");
  Reject<FormatException>(()=>BomParser.ParseText(head+"A,2147483648,R1,"),"quantity out of range");
  var req=new BomLine{Mpn="X",Quantity=Int32.MaxValue};
  var boxes=new[]{new StockItem{Id=2,CatalogId=3,Mpn="X",Quantity=Int32.MaxValue,Mode="exact"},
                  new StockItem{Id=1,CatalogId=3,Mpn="X",Quantity=Int32.MaxValue,Mode="exact"}};
  var plan=BomMatcher.Plan(new[]{req,req,new BomLine{Mpn="X",Quantity=1}},boxes,1);
  Check(plan[0].Available==2L*Int32.MaxValue&&plan[0].Allocations.Single().StockId==1&&
        plan[1].Allocations.Single().StockId==2&&plan[2].Shortage==1,"no 32-bit inventory sum overflow or duplicate allocation");
  req.ExtraQuantity=1;
  Reject<OverflowException>(()=>BomMatcher.Plan(new[]{req},boxes,1),"demand addition overflow");
  Reject<OverflowException>(()=>BomMatcher.Plan(new[]{req},boxes,2),"demand multiplication overflow");
  var idConflict=new BomLine{Mpn="X",Lcsc="C12",Quantity=1};
  boxes[0].Lcsc="C12";boxes[1].Lcsc="C13";
  Check(BomMatcher.Plan(new[]{idConflict},boxes,1).Single().Status=="Ambiguous","supplier ID conflict forces review");
  using(var w=Workbook("<c r='B2'><v>3</v></c>"))
   Check(BomParser.ParseXlsx(w).Single().Quantity==3,"plain XLSX works");
  using(var w=Workbook("<c r='B2'><f>1+2</f><v>3</v></c>"))
   Reject<FormatException>(()=>BomParser.ParseXlsx(w),"cached formula rejected");
  using(var w=Workbook("<c r='B2'><v>3</v></c><c r='B2'><v>4</v></c>"))
   Reject<FormatException>(()=>BomParser.ParseXlsx(w),"duplicate XLSX coordinate");
  using(var w=Workbook("<c r='IW2'><v>3</v></c>"))
   Reject<FormatException>(()=>BomParser.ParseXlsx(w),"XLSX column size bound");
  Console.WriteLine("BOM beta boundaries passed.");return 0;
 }
}
