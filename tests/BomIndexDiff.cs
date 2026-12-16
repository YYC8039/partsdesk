using System;
using System.Globalization;
using System.Linq;
using Inventory.Bom;

// Compile with the baseline Bom.cs and then the current Bom.cs; stdout must match byte-for-byte.
internal static class BomIndexDiff {
 static readonly string[] Names={"","R","C","L","Part","resistor","Capacitor","Other"};
 static readonly string[] Values={"","10k","10000Ω","10kΩ","104","100nF","0.1uF","1uH","1m","1M","Other","2K2"};
 static readonly string[] Specs={"","25V 5%","50V 5%","1% 0.25W","10%"};
 static readonly string[] Packages={"","0603","0805","SMA"};
 static readonly string[] Codes={"","C1","C02","c03","C4","C12","C12","C99"};
 static readonly string[] Mpn={"","P-1","p-2","p-3","p-4","O-12","P-1","X0"};
 static readonly string[] Modes={"exact","approx","presence"};
 static readonly string[] Refs={"","C1","R4","L2","D3"};
 static string Pick(Random r,string[] a){return a[r.Next(a.Length)];}
 static int Main(){
  var r=new Random(20261216);
  for(int pass=0;pass<300;pass++){
   var stock=Enumerable.Range(1,32).Select(i=>new StockItem{
    Id=33-i,CatalogId=r.Next(0,6),Name=Pick(r,Names),Value=Pick(r,Values),
    Spec=Pick(r,Specs),Package=Pick(r,Packages),Mpn=Pick(r,Mpn),Lcsc=Pick(r,Codes),
    Mode=Pick(r,Modes),Quantity=r.Next(0,20),Location="A-"+i,
    LastConfirmed=r.Next(3)==0?(DateTime?)null:new DateTime(2026,1,r.Next(1,28)),
    Aliases=new[]{"  Lcsc:"+Pick(r,Codes)+"  ","MPN:"+Pick(r,Mpn),"MPN:"+Pick(r,Mpn),"untyped"}
   }).ToList();
   var bom=Enumerable.Range(1,90).Select(i=>{
    var selected=stock[r.Next(stock.Count)];
    bool use=r.Next(3)==0;
    return new BomLine{SourceRow=i,Reference=Pick(r,Refs),
     Name=use?selected.Name:Pick(r,Names),Value=use?selected.Value:Pick(r,Values),
     Spec=use?selected.Spec:Pick(r,Specs),Package=use?selected.Package:Pick(r,Packages),
     Mpn=use?selected.Mpn:Pick(r,Mpn),Lcsc=use?selected.Lcsc:Pick(r,Codes),
     DoNotPlace=r.Next(12)==0,Quantity=r.Next(1,9),ExtraQuantity=r.Next(0,4)};
   }).ToArray();
   foreach(var p in BomMatcher.Plan(bom,stock,r.Next(1,5))){
    Console.WriteLine(String.Join("|",new[]{p.Status,p.Required.ToString(CultureInfo.InvariantCulture),
      p.Available.ToString(CultureInfo.InvariantCulture),p.Shortage.ToString(),
      String.Join(",",p.Candidates.Select(x=>x.Id)),String.Join(",",p.Allocations.Select(x=>x.StockId+":"+x.Location+":"+x.Quantity))}));
   }
  }
  return 0;
 }
}
