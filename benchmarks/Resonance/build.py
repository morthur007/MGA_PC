"""Build an isolated experimental CLI. No source writes outside obj/."""
import json
from pathlib import Path
import subprocess
import sys

here = Path(__file__).resolve().parent
root = here.parents[1]
out = here / "obj" / "study"
out.mkdir(parents=True, exist_ok=True)
core = root / "MGA_PC.Core"


def source(name):
    return next(core.rglob(name + ".cs")).read_text(encoding="utf-8-sig")


def generate(name, *changes):
    text = source(name)
    for old, new in changes:
        if text.count(old) != 1:
            raise ValueError(old)
        text = text.replace(old, new)
    (out / (name + ".cs")).write_text(text, encoding="utf-8")


# Enable one internal repeated pair only. Retain the original depth and cap.
generate("DepthBudget", ("if(b.Name==x.Last.Name) continue;", """
if (b.Name == x.Last.Name && (!Study.Enabled || x.Path.Length == 1 ||
    Study.Pair(x.Path) > 0)) continue;"""))
generate("RouteSearcher",
         ("perf.Generation=SearchPerf.Now-setup;\n                        perf.Generated=report.Tried;", """if (Study.Append)
                        {
                            var extra=pending.Where(b=>Study.Pair(b)>0).ToArray();
                            Study.Enabled=false;
                            report.Tried=perf.Pruned=perf.Finished=0;
                            pending=DepthBudget.Select(from,to,via,maxLegs,maxSequences,budget,report,perf,ct);
                            Study.Enabled=true;
                            pending.AddRange(extra);
                            report.Tried+=extra.Length;
                        }
                        perf.Generation=SearchPerf.Now-setup;
                        perf.Generated=report.Tried;"""),
         ("var report = new SearchReport();", """if (Study.Wide>0)
            {
                seeds=Enumerable.Range(42,Study.Wide).ToArray();
                generations=64;
                topK=12;
            }
            var report = new SearchReport();"""),
         ("int legs = sequence.Length - 1;", """int legs = sequence.Length - 1;
                    Study.Note(sequence);"""),
         ("var t = SearchPerf.Now;", """Study.Configure(variant, current);
                                var t = SearchPerf.Now;"""),
         ("var path = TrajectoryRefiner.Refine", """var path = variant.PairIndex > 0
                                        ? Study.Close(variant,candidate.X,catalog,ct)
                                        : TrajectoryRefiner.Refine"""),
         ("if (hit.SecondaryMoonEncounters.Count > 0)", """if (variant.PairIndex > 0 && hit.SecondaryMoonEncounters.Count > 0) continue;
                                        if (hit.SecondaryMoonEncounters.Count > 0)"""))
generate("MgaProblem",
         ("public readonly BodySnapshot[] Bodies;", """public int PairIndex, Years, Turns;
        public readonly BodySnapshot[] Bodies;"""),
         ("total += x[i];", "total += i == PairIndex+1 && PairIndex>0 ? Years*Search.Arrival.Period(Bodies[i]) : x[i];"),
         ("tau += x[i];", "tau += i == PairIndex+1 && PairIndex>0 ? Years*Search.Arrival.Period(Bodies[i]) : x[i];"),
         ("if (LegAt(i - 1, x, a.R, b.R, start, x[i], out var arc, out var impulse) != SolverStatus.Success)", """LambertArc arc;
                Impulse impulse=default;
                if (i == PairIndex+1 && PairIndex>0)
                {
                    if (!Study.Cone(this,a,vin,x[i],out arc)) return Score.Bad;
                }
                else if (LegAt(i - 1, x, a.R, b.R, start, x[i], out arc, out impulse) != SolverStatus.Success)"""))

# Reuse the actual pericenter, departure and finite boundary construction.
refiner = source("TrajectoryRefiner")
geometry = refiner[refiner.index("                for (int i = 0; i < n; i++)", refiner.index("double geometry")):
                   refiner.index("                for (int i = 0; i < n - 1; i++)")]
text = (here/"Study.cs").read_text(encoding="utf-8-sig")
(out/"Study.cs").write_text(text.replace("// INSERT_BOUNDARIES",geometry),encoding="utf-8")

# Avoid a dependency on Unity's JSON assemblies under embedded Mono.
data = json.loads(next((root/"examples").glob("snapshot-1*.json")).read_text(encoding="utf-8"))
def vector(v):
    return "new Vec3d(" + ",".join(str(x)+"d" for x in v)+")"
def state(b):
    s = b["orbit"]["state"]
    return f'new StateVector({vector(s["r"])},{vector(s["v"])})'
lines = ["namespace MGA_PC; static partial class Study {",
         f"static StateVector Ship => {state(data['vessel'])};",
         "static void Load(Search.Hierarchy tree) {"]
for b in data["bodies"]:
    if not b["parent"]:
        continue
    parent = next(a for a in data["bodies"] if a["name"] == b["parent"])
    args = [b["gravParameter"], b["Radius"], b["atmosphereDepth"] if b["atmosphere"] else 0,
            b["sphereOfInfluence"], state(b), parent["gravParameter"], parent["Radius"],
            data["ut"], b.get("terrainRadius") or b["Radius"]]
    values = ",".join(x if isinstance(x,str) else str(x)+"d" for x in args)
    lines.append(f'tree.Add("{b["parent"]}",new BodySnapshot("{b["name"]}",{values}));')
(out/"Input.cs").write_text("\n".join(lines+["}}"]),encoding="utf8")
files = [p for p in core.rglob("*.cs") if not {"bin","obj"}.intersection(p.parts)
         and p.stem not in ("DepthBudget","RouteSearcher","MgaProblem")]
files += [root/"MGA_PC.KSP"/f for f in ("PlanningJob.cs","MgaLoc.cs")]
files += list(here.glob("*.cs"))
includes = "\n".join(f'<Compile Include="../../../../{p.relative_to(root).as_posix()}" />' for p in files if p.name!="Study.cs")
tfm = "net472" if "--mono" in sys.argv else "net8.0"
(out/"Study.csproj").write_text(f"""<Project Sdk="Microsoft.NET.Sdk">
<PropertyGroup><TargetFramework>{tfm}</TargetFramework><LangVersion>latest</LangVersion>
<OutputType>Exe</OutputType><ImplicitUsings>disable</ImplicitUsings></PropertyGroup>
<ItemGroup>{includes}</ItemGroup></Project>""",encoding="utf8")
subprocess.run(["dotnet","build","-c","Release","-p:NuGetAudit=false","-v:q"],cwd=out,check=True)
