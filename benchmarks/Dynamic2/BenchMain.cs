using MGA_PC.KSP;
using System.Diagnostics;
namespace MGA_PC;
static partial class Study {
 static partial void Run(string[] args){
    if(args[0]=="mix"){
        job.Workers=int.Parse(args[4]);job.Dsm=true;
        var trial=new PlanningJob.Stream(job){Policy=int.Parse(args[5]),Trace=Console.WriteLine};
        int horizon=int.Parse(args[6]);
        var process=Process.GetCurrentProcess();
        var cpu=process.TotalProcessorTime;
        var task1=Task.Run(()=>trial.Run(default));
        while(!task1.Wait(100)){
            process.Refresh();
            Console.WriteLine($"{trial.SearchSeconds:F6} S {(process.TotalProcessorTime-cpu).TotalSeconds:F4} {process.WorkingSet64} {GC.GetTotalMemory(false)}");
            if(horizon>0 && trial.SearchSeconds>=horizon){
                var watch=Stopwatch.StartNew();
                trial.Halt(true);task1.GetAwaiter().GetResult();
                Console.WriteLine($"STOP {watch.Elapsed.TotalMilliseconds:F3}");
                return;
            }
        }
        Console.WriteLine($"DONE {trial.SearchSeconds:F6}");
        return;
    }
    int available=WorkerPolicy.Available;
    job.Workers=WorkerPolicy.Count(5,int.Parse(Environment.GetEnvironmentVariable("WORKERS")??"8"),available);
    job.BackgroundPriority=Environment.GetEnvironmentVariable("LOW")=="1";
    ThreadPool.SetMinThreads(available+2,10);
    Console.WriteLine($"ENV {WorkerPolicy.Logical} {available} {WorkerPolicy.Quota} {job.Workers} {job.BackgroundPriority}");
    long before=GC.GetTotalMemory(true);
    if(args[0]=="stress"){Stress();return;}
    var proc=Process.GetCurrentProcess();
    var start=proc.TotalProcessorTime;
    var stream=new PlanningJob.Stream(job){Log=Console.WriteLine,Detail=Console.WriteLine};
    var sw=Stopwatch.StartNew();
    var task=Task.Run(()=>stream.Run(default));
    int frames=0;double read=0,sum=0,max=0;bool stopped=false;
    while(!task.Wait(16)){
        var tick=Stopwatch.GetTimestamp();
        var view=stream.Current;read=Math.Max(read,(Stopwatch.GetTimestamp()-tick)*1000.0/Stopwatch.Frequency);var message=stream.Status(false);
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
    Console.WriteLine($"READ {read:F6} {before} {GC.GetTotalMemory(true)}");
    foreach(var row in stream.Current.Rows)Console.WriteLine($"FINAL {row.Key} {row.Cost:R} {row.Version}");
 }
}
