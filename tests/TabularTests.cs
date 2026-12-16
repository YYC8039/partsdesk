using System;
using System.IO;
using System.Linq;
using Inventory;
internal static class TabularTests {
 static void A(bool ok,string why){if(!ok)throw new Exception(why);}
 static int Main(){
  var rows=TabularFiles.Parse("名称,数量,位置,规格\r\n\"件,甲\",2,A:1,\"50V\r\nX7R\"\r\n坏\"引号,5,A:2,");
  A(rows.Count==3&&rows[1].Number==2&&rows[2].Number==4&&rows[2].Error!=null,"quoted/multiline, physical row number/recoverable invalid row");
  A(rows[1].At(0)=="件,甲"&&rows[1].At(3).Contains("X7R"),"CSV values");
  A(TabularFiles.Parse("值\t数量\t位置\n0603\t9\t盒一").Last().At(0)=="0603","TSV keep leading zero");
  A(TabularFiles.Parse("先，2，A").First().At(1)=="2","fullwidth CSV");
  using(var w=new StringWriter()){TabularFiles.WriteCsv(w,new[]{new[]{" =1+1","0603","备注,\"甲\""}});A(w.ToString().StartsWith("\"' =1+1\",\"0603\""),"formula protection");}
  using(var m=new MemoryStream()){
   var data=new[]{new[]{"名称","数量","规格"},new[]{"0805","3","=dangerous"}};
   TabularFiles.WriteXlsx(m,data);m.Position=0;
   var x=TabularFiles.ReadXlsx(m);
   A(x.Count==2&&x[1].At(0)=="0805"&&x[1].At(2)=="=dangerous"&&x[1].Error==null,"XLSX result inline string, not formula");
  }
  Console.WriteLine("Tabular exchange tests passed: CSV, TSV, physical row lines, invalid quotes, XLSX, text-only formula safety.");
  return 0;
 }
}
