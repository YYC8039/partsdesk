using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Collections.Generic;
using System.Text;
using Inventory;
using Inventory.Bom;
internal static class ImportSafetyTests {
 static void A(bool b,string name){if(!b)throw new Exception(name);}
 static void F(Action a,string name){try{a();}catch(FormatException){return;}throw new Exception(name);}
 static void Add(ZipArchive z,string path,string content){using(var w=new StreamWriter(z.CreateEntry(path).Open()))w.Write(content);}
 static MemoryStream Book(string sheet,string target="worksheets/sheet2.xml",Action<ZipArchive> extra=null){
  var m=new MemoryStream();
  using(var z=new ZipArchive(m,ZipArchiveMode.Create,true)){
   Add(z,"xl/workbook.xml","<workbook xmlns:r='urn:rels'><sheets><sheet name='hidden' r:id='r1' state='hidden'/><sheet name='visible' r:id='r2'/><sheet name='another' r:id='r3'/></sheets></workbook>");
   Add(z,"xl/_rels/workbook.xml.rels","<Relationships><Relationship Id='r1' Target='worksheets/sheet1.xml'/><Relationship Id='r2' Target='"+target+"'/><Relationship Id='r3' Target='worksheets/sheet3.xml'/></Relationships>");
   Add(z,"xl/worksheets/sheet1.xml","<worksheet/>"); Add(z,"xl/worksheets/sheet2.xml",sheet);Add(z,"xl/worksheets/sheet3.xml","<worksheet/>");
   if(extra!=null)extra(z);
  }
  m.Position=0;return m;
 }
 static int Main(){
  A(TabularFiles.Parse("\r\n\r\n值\t数量\n0805\t9").Last().Number==4,"blank lines + TSV");
  A(TabularFiles.Parse("sep=;\r\nvalue;qty\r\npart;4")[1].At(1)=="4","Excel delimiter directive");
  F(()=>TabularFiles.Parse(new String(',',256)),"CSV column limit");
  F(()=>TabularFiles.Parse(String.Concat(Enumerable.Repeat("x\n",50001))),"CSV row limit");
  F(()=>TabularFiles.Parse(String.Concat(Enumerable.Repeat(new String(',',249)+"x\n",4001))),"CSV cell limit");
  var eda="Designator\tFootprint\tQuantity\tValue\tLCSC Part #\r\nC1\t0603\t1\t100nF\tC14663";
  string d=Path.Combine(Path.GetTempPath(),"PartsDesk-ImportTest-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(d);
  try{
   var csv=Path.Combine(d,"嘉立创EDA.csv"); File.WriteAllText(csv,eda,Encoding.Unicode);
   var mapped=BomParser.InspectFile(csv)[0].SuggestedMapping;var b=BomParser.ParseFile(csv,mapped);
   A(mapped!=null&&b.Count==1&&b[0].Package=="0603"&&b[0].Lcsc=="C14663","documented EasyEDA Unicode tabs + JLC columns, synthetic row");
   File.WriteAllText(csv,"商品名称,厂家型号,封装规格,采购数量\n一颗器件,NAME-1,0603,3",Encoding.GetEncoding(54936));
   var gb=TabularFiles.ReadFile(csv);A(gb[1].At(0)=="一颗器件"&&gb[1].At(3)=="3","documented LCSC ERP column text; not a real order");
   using(var f=File.Create(csv))f.SetLength(16*1024*1024+1);
   F(()=>TabularFiles.ReadFile(csv),"oversize CSV path");
  }finally{Directory.Delete(d,true);}
  var sheet="<worksheet><sheetData><row r='1'><c r='B1' t='inlineStr'><is><t>visible</t></is></c></row><row r='2'><c r='A2'><f>1+1</f><v>2</v></c></row></sheetData></worksheet>";
  using(var x=Book(sheet)){var r=TabularFiles.ReadXlsx(x);A(r.Count==2&&r[0].At(1)=="visible"&&r[1].Error!=null,"first visible + refuse cached formula row");}
  using(var x=Book(sheet,"../worksheet.xml"))F(()=>TabularFiles.ReadXlsx(x),"relationship traversal denied");
  using(var x=Book(sheet,extra:z=>Add(z,"XL/WORKSHEETS/SHEET2.XML",sheet)))F(()=>TabularFiles.ReadXlsx(x),"duplicate entry case alias denied");
  using(var x=Book(sheet,extra:z=>{var bytes=new byte[1024*1024];using(var e=z.CreateEntry("big.xml").Open())for(int i=0;i<65;i++)e.Write(bytes,0,bytes.Length);})) {
   A(x.Length<16*1024*1024,"highly compressible synthetic fixture");F(()=>TabularFiles.ReadXlsx(x),"total decompression limit");
  }
  using(var x=Book("<!DOCTYPE worksheet [<!ENTITY a 'x'>]><worksheet/>"))F(()=>TabularFiles.ReadXlsx(x),"DTD denied");
  using(var x=new MemoryStream(Encoding.ASCII.GetBytes("not a workbook")))F(()=>TabularFiles.ReadXlsx(x),"malformed ZIP");
  using(var x=new MemoryStream(new byte[16*1024*1024+1]))F(()=>TabularFiles.ReadXlsx(x),"oversize workbook stream");
  using(var w=new StringWriter()){
   TabularFiles.WriteCsv(w,new[]{new[]{" =SUM(A1)","＠A1","\tCMD","0603"}});
   var o=w.ToString();A(o.Contains("\"' =SUM(A1)\"")&&o.Contains("\"'＠A1\"")&&o.Contains("\"'\tCMD\"")&&o.Contains("\"0603\""),"CSV formula guards");
  }
  Console.WriteLine("PASS: import limits, quote structure, TSV/GB18030/UTF16, cached formulas, first visible sheet, corrupt ZIP, duplicate and traversal, DTD and decompression budget.");return 0;
 }
}
