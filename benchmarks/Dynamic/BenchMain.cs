using MGA_PC.KSP;
using System.Diagnostics;
namespace MGA_PC;
static partial class Study {
 static partial void Run(string[] args){
    if(args[0]=="stress"){Stress();return;}
    var proc=Process.GetCurrentProcess();
    var start=proc.TotalProcessorTime;
    var stream=new PlanningJob.Stream(job){Log=Console.WriteLine};
    var sw=Stopwatch.StartNew();
    var task=Task.Run(()=>stream.Run(default));
    int frames=0;double sum=0,max=0;bool stopped=false;
    while(!task.Wait(16)){
        var tick=Stopwatch.GetTimestamp();
        var view=stream.Current;var message=stream.Status(false);
        double ms=(Stopwatch.GetTimestamp()-tick)*1000.0/Stopwatch.Frequency;
        sum+=ms;max=Math.Max(max,ms);frames++;
        if(args[0]=="stop"&&view.Rows.Length>=1&&!stopped){
            tick=Stopwatch.GetTimestamp();stream.Halt(true);task.Wait();
            Console.WriteLine($"STOP {(Stopwatch.GetTimestamp()-tick)*1000.0/Stopwatch.Frequency:F4}");
            stopped=true;
        }
    }
    task.GetAwaiter().GetResult();
    Console.WriteLine($"TOTAL {sw.Elapsed.TotalSeconds:F5} {(proc.TotalProcessorTime-start).TotalSeconds:F4} {frames} {sum/Math.Max(1,frames):F5} {max:F4} {stream.Current.Rows.Length}");
 }
}
