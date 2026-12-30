from pathlib import Path
import re
def detail(s):
 def source(name):
  return next(Path('../../MGA_PC.Core').rglob(name+'.cs')).read_text(encoding='utf-8-sig')
 def write(name,data):Path(name+'.cs').write_text(data,encoding='utf8',newline='\n')
 l=source('LambertIzzo').replace('class LambertIzzo','class AuditLambert').replace('double f = Eval(x','Audit.S.steps++;double f = Eval(x').replace('return RootSolver.Solve','Audit.S.fall++;return AuditRoot.Solve')
 write('AuditLambert',l)
 write('AuditRoot',source('RootSolver').replace('class RootSolver','class AuditRoot').replace('double f = eq.Eval','Audit.S.steps++;double f = eq.Eval').replace('public interface IEquation','public interface UnusedEquation'))
 f=source('LunarPolicy')
 f=f[f.index('        public static bool Shell'):f.index('        public static List<SecondaryMoonEncounter> Scan')]
 write('AuditFind','using System;using static System.Math;using System.Threading;namespace MGA_PC.Search {static class AuditFind {\n'+f.replace('Go(','Audit.Go(').replace('m.At(','Audit.At(m,')+'}}')
 start=s.index('                void Try(')
 end=s.index('                var hint=',start)
 body=s[start:end].replace('Meter.Attempt();','Meter.Attempt();Audit.S.Begin();')
 body=body.replace('LambertIzzo.Single','Audit.Solve').replace('Go(','Audit.Go(').replace('moon.At(','Audit.At(moon,').replace('LunarPolicy.Find','AuditFind.Find')
 for token,section in [('if (aim.R.Dot','After'),('var localIn','Turn'),('double energy = back','Capture'),('double dt = UntilPe','Validate'),('local = new BrakePlan','Save')]:
  body=body.replace(token, 'Audit.S.Mark(Audit.Section.'+section+');'+token)
 body=body.replace('double dt = UntilPe','Audit.S.Candidate(); double dt = UntilPe')
 why='Before Lambert Impact After After Periapsis Turn Turn After Capture Periapsis Cost Validate Validate Validate Validate Validate Validate'.split()
 assert body.count('return;')==len(why),body.count('return;')
 body=re.sub('return;',lambda m:'{Audit.S.End(Audit.Reject.'+why.pop(0)+');return;}',body)
 body=body.replace('bestAngle = angle;','bestAngle = angle;Audit.S.End(Audit.Reject.Success);').replace('catch (ArithmeticException) { }','catch (ArithmeticException) { Audit.S.End(Audit.Reject.Error); }')
 return (s[:start]+body+s[end:]).replace('var hint=Cascade','Audit.Set(moon.Name);var hint=Cascade').replace('for (int k = -60;', 'Audit.Phase("scan");for (int k = -60;').replace('for (int pass = 0;', 'Audit.Phase("pattern");for (int pass = 0;')
