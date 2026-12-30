using System.Diagnostics;
using MGA_PC.KSP;
using System.Globalization;
namespace MGA_PC;
static partial class Study {
 static void Require(bool ok,string reason){if(!ok)throw new Exception(reason);}
 static void Stress(){
    var clock=new GameCalendar(21600,9201600,null);
    var src=job;
    var smaller=job.Fork();smaller.Workers=8;smaller.Via=src.Via.Where(x=>x==src.From||x.Name=="Eve"||x.Name=="Duna").ToArray();
    var timings=new List<double>();var cpu=Process.GetCurrentProcess();
    string hash=null;
    for(int trial=0;trial<12;trial++){
        if(trial>=10)smaller.Workers=trial==10?4:8;
        var config=trial<4?src:smaller;
        var stream=new PlanningJob.Stream(config);
        long probe=0;double worst=0;int polls=0;
        var cpuStart=cpu.TotalProcessorTime;
        int pubs=0;string phase="";var improvements=new Dictionary<string,double>();
        stream.Log=line=>{
            var a=line.Split(' ');
            if(a[0]=="FIRST")return;
            if(a[0]=="P"){Volatile.Write(ref phase,a[2]);return;}
            double cost=double.Parse(a[4],CultureInfo.InvariantCulture);
            Require(!improvements.TryGetValue(a[3],out double old)||old>=cost,"regression");
            improvements[a[3]]=cost;
            Interlocked.Increment(ref pubs);
        };
        int mode=trial%4;
        bool full=trial>=10;
        var task=Task.Run(()=>stream.Run(default));
        string target=trial<4?"A":new[]{"B","C","D"}[(trial-4)%3];
        var timer=Stopwatch.StartNew();
        PlanningJob.Entry pin=null;int rev=0;
        while(!task.IsCompleted){
            long start=Stopwatch.GetTimestamp();
            var view=stream.Current;
            string title=stream.Status(trial%2==0);
            long ticks=Stopwatch.GetTimestamp()-start;
            probe+=ticks;worst=Math.Max(worst,1000.0*ticks/Stopwatch.Frequency);polls++;
            if(view.Rows.Length>0){
                if(pin==null)pin=view.Rows[0];
                if(view.Revision!=rev){
                    rev=view.Revision;
                    var b=new FlightHarness.Board(stream,view,pin,pin.Row.Plan,0,false,clock,true);
                    Require(b.Plans[b.Pin]==pin.Row.Plan&&b.Entries[b.Pin]==pin,"pin");
                    Require(b.Rank.Length==view.Rows.Length,"duplicate row");
                    Require(b.Rank.All(c=>Math.Abs(c.Total-view.Rows[c.Index].Cost)<1e-6),"displayed total");
                }
            }
            if(!full&&Volatile.Read(ref phase)==target&&(target!="A"||pubs>0))break;
            Thread.Sleep(2);
        }
        if(!full){
            Thread.Sleep(2+trial*3);
            bool late=task.IsCompleted;
            var stop=Stopwatch.StartNew();
            bool keep=mode!=1;
            stream.Halt(keep);
            int frozen=Volatile.Read(ref pubs);
            task.GetAwaiter().GetResult();
            var ms=stop.Elapsed.TotalMilliseconds;
            Require(frozen==pubs,"late publication");
            Require(keep?stream.Current.Rows.Length==improvements.Count:stream.Current.Rows.Length==0,"wrong stop");
            Console.WriteLine($"STOP {trial} {phase} {keep} {late} {ms:F4} {pubs} {GC.GetTotalMemory(true)}");
            if(!late)timings.Add(ms);
        }else{
            task.GetAwaiter().GetResult();
            var rows=stream.Current.Rows;
            Require(rows.Length>0&&rows.Any(x=>x.Row.Plan.resonantPair>0),"resonant missing");
            Require(stream.Status(true)=="Search complete"&&stream.Status(false)=="Busca concluÃ­da","translation");
            string s=string.Join(";",rows.Select(x=>x.Key+x.Version+x.Cost.ToString("R")));
            Require(hash==null||s==hash,"nondeterminism");hash=s;
            Console.WriteLine($"DONE {trial} {rows.Length} {pubs} {timer.Elapsed.TotalSeconds:F4} {GC.GetTotalMemory(true)}");
        }
        Console.WriteLine($"OBS {trial} {polls} {1000.0*probe/Stopwatch.Frequency/Math.Max(1,polls):F6} {worst:F5} {(cpu.TotalProcessorTime-cpuStart).TotalSeconds:F3}");
    }
    Console.WriteLine($"STOP_MAX {timings.Count} {timings.Max():F4}");
    Require(timings.Count>=6&&timings.Max()<=500,"stop bound");
 }
}
