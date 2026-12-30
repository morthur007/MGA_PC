from pathlib import Path
root=Path('../..')
s=(root/'MGA_PC.Core/Search/MoonBrake.cs').read_text(encoding='utf8')
s=s[:s.index('    [Serializable]')]+s[s.index('    public static class MoonBrake'):].replace('class MoonBrake','class MeasuredBrake')
s=s.replace('                clearance = minPe - moon.Safe;', '''                using(var timer=Meter.Measure(moon.Name)){
                clearance = minPe - moon.Safe;''').replace('                report?.Invoke(local);','                report?.Invoke(local);').replace('                    best = local;', '                    best = local;\n                }')
s=s.replace('                    ct.ThrowIfCancellationRequested();','                    Meter.Attempt();\n                    ct.ThrowIfCancellationRequested();')
s=s.replace('foreach (var moon in children)','foreach (var moon in Cascade.Current?.Order(children)??children)')
s=s.replace('                using(var timer=Meter.Measure(moon.Name)){','''                if(Cascade.Current?.SkipMoon(moon.Name)==true)continue;
                Cascade.Cold();
                using(var timer=Meter.Measure(moon.Name)){''')
s=s.replace('                for (int k = -60;', '''                var hint=Cascade.Current?.Seed(moon.Name);
                if(hint!=null){
                    double t=center+scale*hint.time;
                    Try(t,hint.q,hint.angle);
                    double d=scale/256;
                    Try(t-d,hint.q,hint.angle);Try(t+d,hint.q,hint.angle);
                    Try(t,hint.q,hint.angle-.02);Try(t,hint.q,hint.angle+.02);
                    Try(t,hint.q+.01,hint.angle);Try(t,Max(1.0002,hint.q-.01),hint.angle);
                    Cascade.Current.Trial(incumbent);
                    local=null;incumbent=double.PositiveInfinity;
                    bestT=bestQ=bestAngle=0;cachedTime=double.NaN;
                }
                for (int k = -60;''')
s=s.replace('                report?.Invoke(local);','''                Cascade.Current?.Done(moon.Name,(bestT-center)/scale,bestQ,bestAngle,incumbent);
                report?.Invoke(local);''')
import sys
if 'detail' not in sys.argv:
 s=s.replace('Meter.Attempt();','').replace('var hint=Cascade','Meter.Attempt(605);var hint=Cascade').replace('double t=center+scale*hint.time;', 'Meter.Attempt(7);double t=center+scale*hint.time;').replace('double step = scale / 16','Meter.Attempt(150);double step = scale / 16')
if 'detail' in sys.argv:
 from instrument import detail
 s=detail(s)
if 'grouped' in sys.argv:
 from improve import improve
 s=improve(s)
Path('MeasuredBrake.cs').write_text(s,encoding='utf8',newline='\n')
s=(root/'MGA_PC.KSP/PlanningJob.cs').read_text(encoding='utf-8-sig').replace('MoonBrake.Solve(p,','MeasuredBrake.Solve(p,')
needle=next(x for x in s.splitlines() if 'MeasuredBrake.Solve(p,' in x)
s=s.replace(needle,'                if(Meter.Phase=="replay"||Cascade.Exhaustive)'+needle.strip().replace('MeasuredBrake','MoonBrake')+'\n                else '+needle.strip())
Path('PlanningJob.cs').write_text(s,encoding='utf8',newline='\n')
