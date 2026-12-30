
namespace MGA_PC {
 public static class Audit {
  public static System.Collections.Concurrent.ConcurrentBag<long[]> All=new System.Collections.Concurrent.ConcurrentBag<long[]>();
  [System.ThreadStatic] static long[] a;

  public struct Hold:System.IDisposable {
   object gate;
   public Hold(object g){gate=g;long t=System.Diagnostics.Stopwatch.GetTimestamp();System.Threading.Monitor.Enter(g);Time(9,t);}
   public void Dispose(){System.Threading.Monitor.Exit(gate);}
  }
  public static void Time(int index,long t){Inc(index);a[index]+=System.Diagnostics.Stopwatch.GetTimestamp()-t-1;}
  public static void Inc(int i){if(a==null){a=new long[11];All.Add(a);} a[i]++;}
 }
}