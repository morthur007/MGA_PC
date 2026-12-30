// SPDX-License-Identifier: MPL-2.0
using System.Text.Json;
using NUnit.Framework;
using MGA_PC.Search;
using static System.Math;
namespace MGA_PC;
public partial class Cases {
    internal static void ProfileB(){
        System.Globalization.CultureInfo.CurrentCulture=System.Globalization.CultureInfo.InvariantCulture;
        foreach(string name in new[]{"Probe","Karen","EveSync"})new Cases().ArcFixture(name);
        Study.B1();
    }
    [TestCase("Probe"),TestCase("Karen"),TestCase("EveSync")]
    public void ArcFixture(string name){
        var d=JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"Fixtures",$"Return{name}.json"))).RootElement;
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
        var orig=new StateVector(EjectionPlan.Read(q.departure.position),EjectionPlan.Read(q.departure.velocity));
        KeplerPropagator.Propagate(orig,seq[0].Mu,epoch-q.departure.ut,out var predicted);
        var live=new Hierarchy();
        foreach(var b in bodies.Where(k=>k.Value.GetProperty("parent").GetString()!=null))
         live.Add(b.Value.GetProperty("parent").GetString(),B(b.Key));

        if(name=="EveSync"){
            q=SelectedRoute.Refit(q,seq,ship,moons,resynchronize:true,live:live);
            predicted=ship;
        }
        InspectB(name,q,seq,predicted,live);
    }
    internal static (int rank,double cond) Spectrum(double[,] a){
        int n=a.GetLength(0);
        // Equilibrate columns (m/s, 1000 s) and rows (m/s), then one-sided Jacobi SVD.
        for(int pass=0;pass<2;pass++)for(int j=0;j<n;j++){
            double sum=0;
            for(int i=0;i<n;i++)sum+=Pow(pass==0?a[i,j]:a[j,i],2);
            if(sum>0)for(int i=0;i<n;i++)if(pass==0)a[i,j]/=Sqrt(sum);else a[j,i]/=Sqrt(sum);
        }
        for(int sweep=0;sweep<80;sweep++){
            bool changed=false;
            for(int p=0;p<n;p++)for(int q=p+1;q<n;q++){
                double x=0,y=0,z=0;
                for(int i=0;i<n;i++){x+=a[i,p]*a[i,p];y+=a[i,q]*a[i,q];z+=a[i,p]*a[i,q];}
                if(Abs(z)<=1e-13*Sqrt(x*y))continue;
                changed=true;
                double angle=.5*Atan2(2*z,x-y),c=Cos(angle),s=Sin(angle);
                for(int i=0;i<n;i++){
                    double u=a[i,p],v=a[i,q];
                    a[i,p]=c*u+s*v;a[i,q]=c*v-s*u;
                }
            }
            if(!changed)break;
        }
        var singular=Enumerable.Range(0,n).Select(j=>Sqrt(Enumerable.Range(0,n).Sum(i=>a[i,j]*a[i,j]))).ToArray();
        return (singular.Count(x=>x>singular.Max()*1e-9),singular.Max()/singular.Min());
    }
    static void InspectB(string name,FlightPlan q,BodySnapshot[] seq,StateVector ship,Hierarchy tree){
        int k=q.resonantPair;
        var p=new MgaProblem(seq,altitudeMeters:q.altitudes,capture:true,vessel:ship,apoapsis:q.captureApo,launchWindow:q.departure.ut-seq[0].ReferenceUT+3000);
        p.SetReturn(k,q.returnYears);
        var x=q.seed.ToArray();x[0]=q.departure.epochs[1]-seq[0].ReferenceUT-x[1];
        var cat=tree.Children(q.departure.parent);
        var b=ResonantReturn.Close(p,x,cat,default,q.returnSolution);
        Console.WriteLine($"{name} {b.Status} {b.Hazard}");
        Assert.That(b.Status,Is.EqualTo(SolverStatus.Success));
        if(Environment.GetEnvironmentVariable("MGA_B1")=="1")Study.Measure(name,q,seq,ship,tree,p,x,b);
        foreach(double f in new[]{.25,.5,.75}){
            var a=ReturnArc.Anchor(p,b,f);
            Assert.That(a,Is.Not.Null);
            var z=ReturnArc.Compress(b.Solution,seq.Length-1);
            foreach(double delta in new[]{0,1e-7,-1e-7}){
                var arc=a.Move(delta);
                int rank=0;double cond=0;
                arc.Diagnose=j=>(rank,cond)=Spectrum(j);
                var t=ResonantReturn.Split(p,x,cat,default,z,arc);
                Console.WriteLine($"{name} f={f} da={delta} {t.Status} {t.Hazard} rank={rank}/{z.Length} cond={cond:G4} iter={t.Iterations} burn={t.Legs[k]?.Dsm.Burn.Norm:G5} diff={t.DeltaV-b.DeltaV:G4}");
                if(delta==0){
                    Assert.That(t.Status,Is.EqualTo(SolverStatus.Success));
                    Assert.That(rank,Is.EqualTo(z.Length));
                    Assert.That(t.Legs[k].Dsm.Burn.Norm,Is.LessThan(1e-5));
                    Assert.That(t.DeltaV,Is.EqualTo(b.DeltaV).Within(1e-5));
                    Assert.That(t.Periapsis,Is.EqualTo(b.Periapsis).Within(1));
                    Assert.That(t.Branch,Is.EqualTo(b.Branch));
                    for(int j=0;j<seq.Length-1;j++){
                        Assert.That((t.Legs[j].Arrival.R-b.Legs[j].Arrival.R).Norm,Is.LessThan(1));
                        Assert.That((t.Legs[j].Arrival.V-b.Legs[j].Arrival.V).Norm,Is.LessThan(1e-5));
                    }
                }
                if(t.Status==SolverStatus.Success){
                    var plan=FlightPlan.Build(seq,t,"test",q.departure.parent);
                    plan.altitudes=q.altitudes;plan.captureApo=q.captureApo;plan.parkingRadius=q.parkingRadius;
                    plan.arrivalMu=seq.Last().Mu;plan.returnSeed=q.returnSeed;plan.seed=x;
                    if(delta==0){
                        Assert.That(plan.nodes.Any(m=>m.kind=="DSM"),Is.False);
                        var direct=FlightPlan.Build(seq,b,"test",q.departure.parent);
                        direct.captureApo=plan.captureApo;direct.parkingRadius=plan.parkingRadius;direct.arrivalMu=plan.arrivalMu;
                        double Final(FlightPlan fp){
                            var brake=MoonBrake.Solve(fp,seq.Last(),tree.Children(seq.Last().Name),q.Brake?.Margin??10000,
                                only:q.selectedMoon,satelliteMargin:q.Brake?.Clearance,autoMargin:q.Brake==null);
                            Assert.That(brake,Is.Not.Null);
                            fp.brakeOptions=new[]{brake};
                            return fp.Choose(brake.Moon).departure.total;
                        }
                        Assert.That(Final(plan),Is.EqualTo(Final(direct)).Within(1e-5));
                        continue;
                    }
                    if(plan.parkingRadius>0)plan=plan.Choose(null);
                    var node=plan.nodes.Single(m=>m.kind=="DSM");
                    var live=MGA_PC.KSP.NodeChain.TargetDsm(plan,node,t.Legs[k].Dsm.Before,p.Mu);
                    Assert.That(live.closedLoopCorrectionDv,Is.LessThan(1e-5));
                    var mid=t.Legs[k].Dsm.Before;
                    var perturbed=new StateVector(mid.R+new Vec3d(1,-.5,0),mid.V+new Vec3d(.01,-.02,.03));
                    var corrected=MGA_PC.KSP.NodeChain.TargetDsm(plan,node,perturbed,p.Mu);
                    var after=new StateVector(perturbed.R,perturbed.V+EjectionPlan.Read(corrected.burn));
                    var entry=plan.boundaries[2*k+1];
                    Assert.That(KeplerPropagator.Propagate(after,p.Mu,entry.ut-node.ut,out var end),Is.EqualTo(SolverStatus.Success));
                    Assert.That((end.R-EjectionPlan.Read(entry.primaryR)).Norm,Is.LessThan(1));
                    if(f==.5 && delta>0){
                        var assist=MoonBrake.Solve(plan,seq.Last(),tree.Children(seq.Last().Name),q.Brake?.Margin??10000,
                            only:q.selectedMoon,satelliteMargin:q.Brake?.Clearance,autoMargin:q.Brake==null);
                        Assert.That(assist,Is.Not.Null);
                        plan.brakeOptions=new[]{assist};plan=plan.Choose(assist.Moon);
                        var synced=SelectedRoute.Refit(plan,seq,ship,tree.Children(seq.Last().Name),live:tree,resynchronize:true);
                        Assert.That(synced.selectedMoon,Is.EqualTo(plan.selectedMoon));
                        Assert.That(synced.returnArc,Is.EqualTo(plan.returnArc));
                    }
                    var settings=new JsonSerializerOptions{IncludeFields=true,IgnoreReadOnlyProperties=true};
                    PlanJson.Validate(JsonSerializer.Serialize(plan,settings),"test",false);
                    var saved=JsonSerializer.Deserialize<FlightPlan>(JsonSerializer.Serialize(plan,settings),settings);
                    var replay=SelectedRoute.Refit(saved,seq,ship,tree.Children(seq.Last().Name),live:tree);
                    Assert.That(replay.returnArc,Is.EqualTo(plan.returnArc));
                    Assert.That(replay.returnBranch,Is.EqualTo(b.Branch));
                    Assert.That(replay.departure.total,Is.EqualTo(plan.departure.total).Within(1e-5));
                }
            }
        }
    }
}
