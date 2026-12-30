from pathlib import Path
import shutil
for name in ("MGA_PC.Tests","MGA_PC.Cli"):
 root=Path("../..",name)
 for path in root.rglob("*"):
  if not path.is_file() or "bin" in path.parts or "obj" in path.parts:continue
  dest=Path(name)/path.relative_to(root)
  dest.parent.mkdir(exist_ok=True,parents=True)
  if path.suffix==".csproj":
   s=path.read_text(encoding="utf8").replace("../examples/","../../../examples/")
   if name=="MGA_PC.Tests":
    s=s.replace("</Project>",'<ItemGroup><Compile Include="../MGA_PC.KSP/Dynamic*.cs"/></ItemGroup></Project>')
   dest.write_text(s,encoding="utf8")
  else:shutil.copyfile(path,dest)

test=Path("MGA_PC.Tests/ReturnDumpTests.cs")
s=test.read_text(encoding="utf-8")
extra="""
        using(var cancel=new CancellationTokenSource()){
            cancel.Cancel();
            Assert.Throws<OperationCanceledException>(()=>ResonantReturn.Close(problem,seed,seq, cancel.Token,solution));
        }
        var older=FlightPlan.Build(seq,tr,"test","Sun");
        var pin=new PlanningJob.Entry(new PlanningJob.Result{Plan=older,Bodies=seq,Path=tr},"same","a");
        var newer=new PlanningJob.Entry(new PlanningJob.Result{Plan=plan,Bodies=seq,Path=tr},"same","b");
        var src=new PlanningJob.Stream(new PlanningJob{Workers=1});
        var concurrent=Task.Run(()=>new FlightHarness.Board(src,new PlanningJob.Stream.View(new[]{newer},2),pin,older,0,false,new GameCalendar(21600,9201600,null),true));
        src.Halt(true);
        var board=concurrent.GetAwaiter().GetResult();
        Assert.That(board.Next,Is.EqualTo(0));
        Assert.That(board.Plans[board.Pin],Is.SameAs(older));
        Assert.That(board.Entries[board.Pin],Is.SameAs(pin));
        Assert.That(board.Plans[board.Next],Is.SameAs(plan));
        for(int count=1;count<=64;count++)
            for(int mode=0;mode<=5;mode++)
                Assert.That(WorkerPolicy.Count(mode,999,count),Is.InRange(1,count));
"""
test.write_text(s.replace("        That(plan.returnBranch",extra+"        That(plan.returnBranch"),encoding="utf8")
