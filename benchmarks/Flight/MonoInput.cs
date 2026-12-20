// SPDX-License-Identifier: MPL-2.0
#if NETFRAMEWORK
namespace MGA_PC.Cli;
public sealed class StateData
{
    public double[] R {get;set;}
    public double[] V {get;set;}
    public StateVector State()=>new StateVector(new Vec3d(R[0],R[1],R[2]),new Vec3d(V[0],V[1],V[2]));
}
public sealed class EpochData { public StateData State {get;set;} }
public sealed class Row
{
    public string Name {get;set;}
    public string Parent {get;set;}
    public double Radius {get;set;}
    public double GravParameter {get;set;}
    public double? SphereOfInfluence {get;set;}
    public double AtmosphereDepth {get;set;}
    public bool Atmosphere {get;set;}
    public EpochData Orbit {get;set;}
    public BodySnapshot Snapshot(Row star,double ut,bool swap)=>
        new BodySnapshot(Name,GravParameter,Radius,Atmosphere ? AtmosphereDepth : 0,
            SphereOfInfluence.Value,Orbit.State.State(),star.GravParameter,star.Radius,ut);
}
public sealed class FlightData
{
    public Row[] Bodies {get;set;}
    public Row Vessel {get;set;}
    public double? Ut {get;set;}
    public Row Find(string name)=>Bodies.Single(x=>x.Name==name);
    public static FlightData Load(string file)=>new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<FlightData>(File.ReadAllText(file));
}
#endif
