from pathlib import Path
p=Path('micro.py')
s=p.read_text()
s=s.replace('subprocess.run([','''q=m/'MGA_PC.KSP/Dynamic.cs'
t=q.read_text().replace('lock(gate)','using(new Audit.Hold(gate))').replace('run(at);','long begin=Stopwatch.GetTimestamp();run(at);Audit.Time(10,begin);')
t=t.replace('public View Current => current;',"""public View Current => current;
        public void Measure(){
            var sample=Current.Rows;
            var many=Enumerable.Range(0,4096).Select(i=>sample[i%sample.Length]).ToArray();
            current=new View(many,100);
            var ticks=new long[100000];
            var cal=new GameCalendar(21600,9201600,null);
            for(int mode=0;mode<5;mode++){
                int count=mode==4?32:ticks.Length;
                object observed=null;
                for(int i=-4;i<count;i++){
                    long begin=Stopwatch.GetTimestamp();
                    switch(mode){
                        case 0: observed=Current;break;
                        case 1: observed=Status(false);break;
                        case 2: observed=Current;observed=Status(false);break;
                        case 3: observed=Format(new Progress{phase="C",done=1,total=100,last=1,gain=100},false);break;
                        case 4: observed=new FlightHarness.Board(this,Current,null,null,0,false,cal,true);break;
                    }
                    if(i>=0)ticks[i]=Stopwatch.GetTimestamp()-begin;
                }
                GC.KeepAlive(observed);
                Array.Sort(ticks,0,count);
                Console.WriteLine("POLL "+mode+" "+string.Join(" ",new[]{.5,.95,.99,1}.Select(x=>(ticks[(int)Math.Ceiling(x*count)-1]*1000.0/Stopwatch.Frequency).ToString("F6"))));
            }
        }""")
q.write_text(t)
q=m/'MGA_PC.Core/Audit.cs'
q.write_text(q.read_text().replace("new long[9]","new long[11]").replace("public static void Inc", """
  public struct Hold:System.IDisposable {
   object gate;
   public Hold(object g){gate=g;long t=System.Diagnostics.Stopwatch.GetTimestamp();System.Threading.Monitor.Enter(g);Time(9,t);}
   public void Dispose(){System.Threading.Monitor.Exit(gate);}
  }
  public static void Time(int index,long t){Inc(index);a[index]+=System.Diagnostics.Stopwatch.GetTimestamp()-t-1;}
  public static void Inc"""))
q=m/'BenchMain.cs'
q.write_text(q.read_text().replace('    Console.WriteLine($"READ', '    Console.WriteLine($"READ').replace('foreach(var row in stream.Current.Rows)',"""Console.WriteLine("TIMES "+string.Join(" ",new[]{9,10}.Select(i=>Audit.All.Sum(a=>a[i])*1.0/Stopwatch.Frequency))+" "+GC.CollectionCount(0));
    if(job.Workers==12)stream.Measure();
    foreach(var row in stream.Current.Rows.Take(7))"""))
subprocess.run([''').replace('short/','timed/').replace('[1,12,4,8,12,1]','[12,1,8]')
exec(s)