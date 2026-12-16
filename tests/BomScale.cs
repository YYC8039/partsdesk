using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Text;
using Inventory.Bom;

internal static class BomScale {
 const int StockCount=10000, RowCount=500, Rounds=3;
 static readonly CultureInfo Inv=CultureInfo.InvariantCulture;
 static string Table(bool hit) {
  var s=new StringBuilder("Reference,Name,LCSC,Quantity");
  for(int i=0;i<RowCount;i++){
   int id=(i*7919)%StockCount;
   s.AppendLine().Append("R").Append(i+1).Append(",SKU-").Append(hit?id:StockCount+id)
    .Append(",C").Append(hit?100000+id:100000+StockCount+id).Append(",3");
  }
  return s.ToString();
 }
 static long Check(IList<PlanLine> plan,bool hit){
  if(plan.Count!=RowCount)throw new Exception("Unexpected row count.");
  long total=0;
  foreach(var r in plan){
   if(r.Required!=6||r.Status!=(hit?"ExactAvailable":"NotFound")||
     r.Allocations.Sum(a=>a.Quantity)!=(hit?6:0)||r.Shortage!=(hit?0:6))
    throw new Exception("Unexpected result at source row "+r.Bom.SourceRow);
   total+=r.Allocations.Sum(a=>a.Quantity);
  }
  return total;
 }
 static int Main(){
  var stock=Enumerable.Range(0,StockCount).Select(i=>new StockItem{
    Id=i+1,CatalogId=i+1,Lcsc="C"+(100000+i).ToString(Inv),Name="SKU-"+i.ToString(Inv),
    Package="0603",Mode="exact",Quantity=100,Location="A-"+i.ToString(Inv)
  }).ToArray();
  var hit=Table(true);var miss=Table(false);
  // Small warm-up exercises both paths without measuring JIT and parser startup.
  var warm=BomParser.ParseText(hit);
  BomMatcher.Plan(warm.Take(2),stock.Take(15),2);
  Console.WriteLine(".NET "+Environment.Version+"; x64="+Environment.Is64BitProcess+
   "; stock="+StockCount+"; rows="+RowCount+"; rounds="+Rounds+
   "; timed independently: CSV in-memory parse and end-to-end BomMatcher.Plan");
  for(int round=1;round<=Rounds;round++)foreach(var found in new[]{true,false}){
   var watch=Stopwatch.StartNew();
   var rows=BomParser.ParseText(found?hit:miss);
   double parse=watch.Elapsed.TotalMilliseconds;
   watch.Restart();var plan=BomMatcher.Plan(rows,stock,2);watch.Stop();
   long reserved=Check(plan,found);
   Console.WriteLine(String.Format(Inv,"round={0} scenario={1} parse_ms={2:F1} plan_ms={3:F1} allocated={4}",
    round,found?"exact_lcsc_hit":"all_identifier_and_name_miss",parse,watch.Elapsed.TotalMilliseconds,reserved));
   Console.Out.Flush();
  }
  return 0;
 }
}
