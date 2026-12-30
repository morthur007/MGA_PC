import json,subprocess,sys
from pathlib import Path
from zipfile import ZipFile
p=Path("eveCheck");p.mkdir(exist_ok=True)
s=json.loads(Path("MGA_PC.Tests/Fixtures/ReturnEveSync.json").read_text())
q=s['plan']
def arr(a):return 'new double[]{'+','.join(map(str,a))+'}'
def state(b):return 'new StateVector(EjectionPlan.Read('+arr(b['r'])+'),EjectionPlan.Read('+arr(b['v'])+'))'
bodies={b['name']:b for b in s['bodies']}
src="""using System;using System.Linq;using System.Collections.Generic;using MGA_PC;using MGA_PC.Search;
System.Globalization.CultureInfo.CurrentCulture=System.Globalization.CultureInfo.InvariantCulture;
var bodies=new Dictionary<string,(string parent,BodySnapshot b)>();
double epoch="""+str(s["ut"])+""";
var ship="""+state(s['ship'])+""";
"""
for name,b in bodies.items():
 if not b['parent']:continue
 c=bodies[b['parent']]
 src+=f'bodies["{name}"]=("{b["parent"]}",new BodySnapshot("{name}",{b["gravParameter"]},{b["Radius"]},{b["atmosphereDepth"]},{b["sphereOfInfluence"]},{state(b["orbit"]["state"])},{c["gravParameter"]},{c["Radius"]},epoch,{b["terrainRadius"]}));\n'
src+='var q=new FlightPlan{'
for k in ('returnYears','returnBranch','returnSeed','resonantPair','captureApo','parkingRadius','arrivalMu','selectedMoon','searchVersion','searchPhase'):
 src+=k+'='+json.dumps(q[k])+','
for k in ('seed','altitudes','returnSolution'):src+=k+'='+arr(q[k])+','
src+='departure=new EjectionPlan{parent="Sun",vessel="test",sequence=new string[]{'+','.join(map(json.dumps,q["departure"]["sequence"]))+'},epochs='+arr(q["departure"]["epochs"])+',ut='+str(q['departure']['ut'])+'},'
src+='encounters=new Encounter[]{'+','.join('new Encounter{pe='+str(e['pe'])+'}' for e in q["encounters"])+'},nodes=new FlightNode[]{'+','.join('new FlightNode{kind="'+e['kind']+'"}' for e in q['nodes'])+'},'
src+='captureMode=CaptureAssistMode.SingleMoon,brakeOptions=new[]{new BrakePlan{'+','.join(k+'='+json.dumps(q["brakeOptions"][0][k]) for k in ('Moon','Margin','MoonMargin','MoonAssistedEllipticalCaptureDv','CaptureDv'))+'}}};\n'
src+="""
var seq=q.departure.sequence.Select(k=>bodies[k].b).ToArray();
var moons=bodies.Values.Where(k=>k.parent==seq.Last().Name).Select(k=>k.b).ToArray();
"""
code=Path('replay/Program.cs').read_text()
src+=code[code.index('for(int i=0;i<40'):code.index(' continue;\n}')].replace('i<40','i<=40').replace('double now=9075','double now=i==40?epoch:9075').replace('bodies.Where(k=>k.Value.GetProperty("parent").GetString()!=null)','bodies.Values').replace('k.Value.GetProperty("parent").GetString(),Shift(B(k.Key))','k.parent,Shift(k.b)').replace('trace.Last()', 'trace.Last()')
(p/'Program.cs').write_text(src)
(p/'Eve.csproj').write_text('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net472</TargetFramework><OutputType>Exe</OutputType><AssemblyName>Flight</AssemblyName><LangVersion>latest</LangVersion></PropertyGroup><ItemGroup><Reference Include="MGA_PC.Core"><HintPath>../exp/Retooled/MGA_PC.Core.dll</HintPath></Reference></ItemGroup></Project>')
subprocess.run(['dotnet','build','eveCheck/Eve.csproj','-c','Release','-p:NuGetAudit=false','-v:q','-o','eveCheck/check'],check=True)
for label in ['before','after']:
 core=p/'check/MGA_PC.Core.dll'
 if label=='before':
  core.write_bytes(ZipFile('aplicacao/MGA_PC-Experimental-Multi.zip').read('GameData/MGA_PC/Plugins/MGA_PC.Core.dll'))
 else:core.write_bytes(Path('exp/Retooled/MGA_PC.Core.dll').read_bytes())
 with open(p/(label+'.log'),'wb') as f:subprocess.run([sys.executable,'mono.py','eveCheck/check/Flight.exe'],stdout=f,check=True)
