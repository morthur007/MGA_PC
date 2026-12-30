using System.Text.Json;
using MGA_PC;
using MGA_PC.Search;
System.Globalization.CultureInfo.CurrentCulture=System.Globalization.CultureInfo.InvariantCulture;
foreach(string name in new[]{"Karen","Probe","EveSync"}){
var d=JsonDocument.Parse(File.ReadAllText($"MGA_PC.Tests/Fixtures/Return{name}.json")).RootElement;
var q=d.GetProperty("plan").Deserialize<FlightPlan>(new JsonSerializerOptions{IncludeFields=true});
var epoch=d.GetProperty("ut").GetDouble();
var bodies=d.GetProperty("bodies").EnumerateArray().ToDictionary(b=>b.GetProperty("name").GetString());
StateVector State(JsonElement b)=>new(EjectionPlan.Read(b.GetProperty("r").Deserialize<double[]>()),EjectionPlan.Read(b.GetProperty("v").Deserialize<double[]>()));
BodySnapshot B(string key){
 var b=bodies[key];var parent=bodies[b.GetProperty("parent").GetString()];
 return new BodySnapshot(key,b.GetProperty("gravParameter").GetDouble(),b.GetProperty("Radius").GetDouble(),b.GetProperty("atmosphereDepth").GetDouble(),b.GetProperty("sphereOfInfluence").GetDouble(),State(b.GetProperty("orbit").GetProperty("state")),parent.GetProperty("gravParameter").GetDouble(),parent.GetProperty("Radius").GetDouble(),epoch,b.GetProperty("terrainRadius").GetDouble());
}
var seq=q.departure.sequence.Select(B).ToArray();var ship=State(d.GetProperty("ship"));
var moons=bodies.Where(k=>k.Value.GetProperty("parent").GetString()==seq.Last().Name).Select(k=>B(k.Key)).ToArray();
if(name=="EveSync" && args.Length>0){
 for(int i=0;i<40;i++){
  double now=9075.7000001048364+i*.5;
  BodySnapshot Shift(BodySnapshot b)=>new BodySnapshot(b.Name,b.Mu,b.Radius,b.Atmosphere,b.Soi,b.At(now-epoch),b.CentralMu,b.CentralRadius,now,b.TerrainRadius);
  KeplerPropagator.Propagate(ship,seq[0].Mu,now-epoch,out var actual);
  var hierarchy=new Hierarchy();
  foreach(var k in bodies.Where(k=>k.Value.GetProperty("parent").GetString()!=null))
   hierarchy.Add(k.Value.GetProperty("parent").GetString(),Shift(B(k.Key)));
  var trace=new List<string>();
  try{
   var sync=SelectedRoute.Refit(q,seq.Select(Shift).ToArray(),actual,moons.Select(Shift).ToArray(),trace.Add,true,hierarchy);
   Console.WriteLine($"EPOCH {i} {now:R} pass {trace.Count} {sync.departure.total:R} {trace.Last()}");
  }catch(Exception ex){Console.WriteLine($"EPOCH {i} {now:R} fail {trace.Count} {ex.Message} {trace.LastOrDefault()}");}
 }
 continue;
}
var orig=new StateVector(EjectionPlan.Read(q.departure.position),EjectionPlan.Read(q.departure.velocity));
KeplerPropagator.Propagate(orig,seq[0].Mu,epoch-q.departure.ut,out var predicted);
Console.WriteLine($"parking dr={(predicted.R-ship.R).Norm:R} dv={(predicted.V-ship.V).Norm:R}");
KeplerPropagator.Propagate(ship,seq[0].Mu,q.departure.ut-epoch,out var future);
Console.WriteLine($"launch dr={(orig.R-future.R).Norm:R} dv={(orig.V-future.V).Norm:R}");
foreach(var mode in new[]{0,2}){
var live=new Hierarchy();
foreach(var b in bodies.Where(k=>k.Value.GetProperty("parent").GetString()!=null))
 live.Add(b.Value.GetProperty("parent").GetString(),B(b.Key));
var prob=new MgaProblem(seq,altitudeMeters:q.altitudes,capture:true,vessel:mode==2?predicted:ship,apoapsis:q.captureApo,launchWindow:q.departure.ut-epoch+3000);
prob.SetReturn(q.resonantPair,q.returnYears);
var x=(double[])q.seed.Clone();x[0]=q.departure.epochs[1]-epoch-x[1];
if(mode==1){x[0]=q.departure.ut-epoch;x[1]=q.departure.epochs[1]-q.departure.ut;}
var tr=ResonantReturn.Close(prob,x,seq,default,q.returnSolution);
Console.WriteLine($"{name} {tr.Status} {tr.Hazard}");
if(tr.Status!=SolverStatus.Success)continue;
var r=FlightPlan.Build(seq,tr,"test","Sun");r.altitudes=q.altitudes;r.seed=x;r.returnSeed=q.returnSeed;r.captureApo=q.captureApo;r.parkingRadius=q.parkingRadius;r.arrivalMu=seq.Last().Mu;
var edge=r.boundaries.Last();
Console.WriteLine($"entry={edge.ut:R} pe={r.encounters.Last().pe:R} shift={r.departure.ut-q.departure.ut:R}");
if(mode==2){
 r.brakeOptions=new[]{MoonBrake.Solve(r,seq.Last(),moons,q.Brake?.Margin??10000,only:q.selectedMoon,satelliteMargin:q.Brake?.Clearance,autoMargin:q.Brake==null)};
 var chosen=q.Brake==null?r.Choose(q.selectedMoon):q;
 Console.WriteLine("Moon plan "+JsonSerializer.Serialize(chosen.Brake,new JsonSerializerOptions{IncludeFields=true}));
var v=SelectedRoute.Refit(chosen,seq,ship,moons,Console.WriteLine,true,live);
 Console.WriteLine("Moon sync "+JsonSerializer.Serialize(v.Brake,new JsonSerializerOptions{IncludeFields=true}));
Console.WriteLine($"RESYNC {v.departure.total:R} {v.Brake.MoonAssistedEllipticalCaptureDv:R} {v.Brake.EntryUT:R} {v.Brake.MoonPeAlt:R} {v.Brake.TargetPeAlt:R} {v.departure.ut:R}");
}
if(q.Brake!=null){
var old=q.boundaries.Last();
Console.WriteLine($"dt={edge.ut-old.ut:R} dr={(EjectionPlan.Read(edge.localR)-EjectionPlan.Read(old.localR)).Norm:R} dv={(EjectionPlan.Read(edge.localV)-EjectionPlan.Read(old.localV)).Norm:R}");
try{Console.WriteLine(SelectedRoute.Refit(q,seq,ship,moons).departure.total);}catch(Exception e){Console.WriteLine(e.Message);}
}
foreach(var a in new[]{q,r}){
if(a.encounters==null)continue;
var b=MoonBrake.Solve(a,seq.Last(),moons,q.Brake?.Margin??10000,only:q.selectedMoon,satelliteMargin:q.Brake?.Clearance,autoMargin:q.Brake==null);
Console.WriteLine($"fresh {b?.MoonAssistedEllipticalCaptureDv:R} entry={b?.EntryUT:R}");
}
}
}