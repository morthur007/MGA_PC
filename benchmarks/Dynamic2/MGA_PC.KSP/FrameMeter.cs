// SPDX-License-Identifier: MPL-2.0
using System;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;
using Clock=System.Diagnostics.Stopwatch;

namespace MGA_PC.KSP
{
    public sealed partial class FlightHarness
    {
        struct Sample {
            public long Frame,Layout,Repaint,Pump,Read,Heap,Resident;
            public int Workers,Revision,Rows,Visible;
            public bool Low;
            public string Phase;
            public double Search;
        }
        bool sampleFrames;
        long lastTick,sampleLayout,sampleRepaint,samplePump,sampleRead,ram,nextRam;
        int samples;
        Sample[] trace;
        Task<string> writing;
        System.Diagnostics.Process meterProcess;
        static long Ticks()=>Clock.GetTimestamp();
        static double Ms(long delta)=>1000.0*delta/Clock.Frequency;
        void OnGUI(){
            if(!sampleFrames){DrawMeasuredWindow();return;}
            var type=Event.current.type;
            long a=Ticks();
            try{DrawMeasuredWindow();}
            finally{
                if(type==EventType.Layout)sampleLayout+=Ticks()-a;
                if(type==EventType.Repaint)sampleRepaint+=Ticks()-a;
            }
        }
        void ToggleSample(){
            if(!sampleFrames){
                if(writing!=null)return;
                trace=new Sample[30000];
                samples=0;
                meterProcess=System.Diagnostics.Process.GetCurrentProcess();
                sampleLayout=sampleRepaint=samplePump=sampleRead=nextRam=0;
                lastTick=Ticks();
                sampleFrames=true;
                Debug.Log("[MGA_PC] recording frames");
                return;
            }
            sampleFrames=false;
            meterProcess.Dispose();
            var data=trace;
            trace=null;
            int n=samples;
            if(n==0)return;
            string dir=Path.Combine(KSPUtil.ApplicationRootPath,"GameData","MGA_PC","PluginData","metrics");
            string file=Path.Combine(dir,DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fffffff")+".csv");
            Debug.Log("[MGA_PC] saving "+file);
            writing=Task.Run(()=>ExportSamples(file,data,n));
        }
        void SampleFrame(){
            if(writing!=null&&writing.IsCompleted){
                if(writing.IsFaulted)Debug.LogError("[MGA_PC] "+writing.Exception);
                else Debug.Log(writing.Result);
                writing=null;
            }
            if(!sampleFrames)return;
            long now=Ticks();
            if(now>=nextRam){
                nextRam=now+Clock.Frequency;
                try{meterProcess.Refresh();ram=meterProcess.WorkingSet64;}
                catch(Exception){ram=-1;}
            }
            var s=runningSearch;
            var v=s?.Current;
            trace[samples++]=new Sample{Frame=now-lastTick,Layout=sampleLayout,Repaint=sampleRepaint,
                Pump=samplePump,Read=sampleRead,Heap=GC.GetTotalMemory(false),Resident=ram,
                Workers=s?.ActiveWorkers??0,Low=lowPriority,Revision=v?.Revision??0,
                Phase=s?.PhaseName??(work!=null?"legacy":"idle"),Search=s?.SearchSeconds??0,
                Rows=v?.Rows.Length??cachedResults?.Length??0,Visible=visible?Math.Min(shown,ranked?.Length??0):0};
            lastTick=now;
            sampleLayout=sampleRepaint=samplePump=sampleRead=0;
            if(samples==trace.Length)ToggleSample();
        }
        static string ExportSamples(string file,Sample[] data,int n){
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            double sum=0,tail=0;
            int worst=(n+99)/100;
            using(var w=new StreamWriter(file)){
                w.WriteLine("frame,elapsed_s,frame_ms,layout_ms,repaint_ms,pump_ms,snapshot_ms,heap_bytes,working_set_bytes,workers,below_normal,revision,results,shown,phase,search_s");
                for(int i=0;i<n;i++){
                    var r=data[i];
                    sum+=Ms(r.Frame);
                    w.WriteLine(FormattableString.Invariant($"{i},{sum/1000:F6},{Ms(r.Frame):F6},{Ms(r.Layout):F6},{Ms(r.Repaint):F6},{Ms(r.Pump):F6},{Ms(r.Read):F6},{r.Heap},{r.Resident},{r.Workers},{r.Low},{r.Revision},{r.Rows},{r.Visible},{r.Phase},{r.Search:F6}"));
                }
            }
            long delta=data[n-1].Resident-data[0].Resident;
            Array.Sort(data,0,n,System.Collections.Generic.Comparer<Sample>.Create((a,b)=>a.Frame.CompareTo(b.Frame)));
            for(int i=n-worst;i<n;i++)tail+=Ms(data[i].Frame);
            string result=FormattableString.Invariant($"[MGA_PC] frames={n} fps={1000*n/sum:F2} low1={1000*worst/tail:F2} p95={Ms(data[(int)Math.Ceiling(.95*n)-1].Frame):F3} p99={Ms(data[(int)Math.Ceiling(.99*n)-1].Frame):F3} worst={Ms(data[n-1].Frame):F3} ramDelta={delta}");
            File.WriteAllText(Path.ChangeExtension(file,"log"),result);
            return result;
        }
    }
}
