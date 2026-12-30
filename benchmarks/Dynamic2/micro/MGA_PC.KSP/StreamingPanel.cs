// SPDX-License-Identifier: MPL-2.0
using System;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using static UnityEngine.GUILayout;
namespace MGA_PC.KSP
{
    public sealed partial class FlightHarness
    {
        const string WorkerKey="MGA_PC.Dynamic.Workers.";
        int preset;
        string customCount;
        bool lowPriority,dirtyPrefs;
        int WorkerCount => WorkerPolicy.Count(preset,int.TryParse(customCount,out var v)?v:1,WorkerPolicy.Available);
        void LoadWorkers(){
            preset=Math.Max(0,Math.Min(5,PlayerPrefs.GetInt(WorkerKey+"mode",0)));
            customCount=PlayerPrefs.GetInt(WorkerKey+"custom",1).ToString();
            lowPriority=PlayerPrefs.GetInt(WorkerKey+"low",0)!=0;
        }
        void WorkerControls(){
            string title=preset==0?MgaLoc.T("Automático"):preset==1?MgaLoc.T("Econômico"):
                preset==2?MgaLoc.T("Equilibrado"):preset==3?MgaLoc.T("Desempenho"):
                preset==4?MgaLoc.T("Máximo"):MgaLoc.T("Personalizado");
            var before=customCount;
            bool changed=Button(MgaLoc.T("Trabalhadores")+" · "+title+" ("+WorkerCount+"/"+WorkerPolicy.Available+")");
            if(changed)preset=(preset+1)%6;
            if(preset==5)Field(MgaLoc.T("Quantidade"),ref customCount);
            var low=Toggle(lowPriority,MgaLoc.T("Prioridade abaixo da normal"));
            if(changed||before!=customCount||low!=lowPriority){
                lowPriority=low;
                PlayerPrefs.SetInt(WorkerKey+"mode",preset);
                PlayerPrefs.SetInt(WorkerKey+"low",low?1:0);
                if(preset==5)PlayerPrefs.SetInt(WorkerKey+"custom",WorkerCount);
                dirtyPrefs=true;
            }
            if(Button(sampleFrames?MgaLoc.T("Encerrar medição"):MgaLoc.T("Medir FPS")))ToggleSample();
        }
        bool sampleFrames;
        double[] durations;
        long lastTick;
        int samples;
        long startMemory;
        void ToggleSample(){
            if(!sampleFrames){
                durations=new double[120000];samples=0;
                startMemory=System.Diagnostics.Process.GetCurrentProcess().WorkingSet64;
                lastTick=System.Diagnostics.Stopwatch.GetTimestamp();
                sampleFrames=true;
                return;
            }
            sampleFrames=false;
            if(samples==0)return;
            Array.Sort(durations,0,samples);
            int worst=(samples+99)/100;
            double avg=0,tail=0;
            for(int i=0;i<samples;i++){
                avg+=durations[i];
                if(i>=samples-worst)tail+=durations[i];
            }
            long delta=System.Diagnostics.Process.GetCurrentProcess().WorkingSet64-startMemory;
            Debug.Log(FormattableString.Invariant($"[MGA_PC] frames={samples} fps={1000*samples/avg:F2} low1={1000*worst/tail:F2} p95={durations[(int)Math.Ceiling(.95*samples)-1]:F3} p99={durations[(int)Math.Ceiling(.99*samples)-1]:F3} worst={durations[samples-1]:F3} ramDelta={delta}"));
            durations=null;
        }
        void SampleFrame(){
            if(!sampleFrames)return;
            long now=System.Diagnostics.Stopwatch.GetTimestamp();
            durations[samples++]=(now-lastTick)*1000.0/System.Diagnostics.Stopwatch.Frequency;
            lastTick=now;
            if(samples==durations.Length)ToggleSample();
        }
        bool unlimited=true, stopping;
        PlanningJob.Stream runningSearch;
        Task searchTask;
        Task<Board> preparing;
        PlanningJob.Stream boardOwner;
        PlanningJob.Entry[] displayed;
        int newVersion=-1, hiddenPin=-1, displayedRevision;
        float refreshAt;
        string searchText="";

        void StartStream(PlanningJob request)
        {
            request.Workers=WorkerCount;request.BackgroundPriority=lowPriority;
            Debug.Log($"[MGA_PC] dynamic workers={WorkerCount} low={lowPriority}");
            var source=runningSearch=new PlanningJob.Stream(request);
            searchText="";stopping=false;displayedRevision=0;refreshAt=0;
            displayed=null;newVersion=hiddenPin=-1;
            job=request.Fork();
            pendingJob=null;
            selected=0;
            autoSelect=focusBest=false;
            searchTask=Task.Run(()=>source.Run(default));
        }
        void EndStream(bool keep)
        {
            var old=runningSearch;
            runningSearch=null;stopping=false;searchText="";
            old?.Halt(keep);
            if(!keep){displayed=null;newVersion=hiddenPin=-1;}
        }
        void StopStream()
        {
            if(runningSearch==null)return;
            stopping=true;
            runningSearch.Halt(true);
            refreshAt=0;
        }
        PlanningJob.Entry Pinned => displayed!=null&&selected>=0&&selected<displayed.Length?displayed[selected]:null;
        void PumpStream()
        {
            var s=runningSearch;
            if(s==null){
                if(preparing!=null&&preparing.IsCompleted){var ignored=preparing.Exception;preparing=null;boardOwner=null;}
                if(searchTask!=null&&searchTask.IsCompleted){var ignored=searchTask.Exception;searchTask=null;}
                return;
            }
            if(!open){EndStream(true);return;}
            if(searchTask.IsFaulted){
                EndStream(true);Fail(searchTask.Exception.GetBaseException());return;
            }
            if(preparing!=null){
                if(!preparing.IsCompleted)return;
                var op=preparing;preparing=null;
                if(boardOwner!=s){var stale=op.Exception;boardOwner=null;return;}
                boardOwner=null;
                if(op.IsFaulted){EndStream(true);Fail(op.Exception.GetBaseException());return;}
                var b=op.Result;
                if(b.Source==s&&(!stopping||b.Revision==s.Current.Revision)&&b.Requested==Pinned&&b.SelectedPlan==plan&&b.Sort==sort&&b.Clean==clean&&b.Calendar==calendar&&b.English==MgaLoc.English){
                    displayed=b.Entries;displayedRevision=b.Revision;
                    job.Results=b.Data;
                    cachedResults=b.Plans;cards=b.Cards;ranked=b.Rank;summaries=b.Labels;
                    selected=b.Pin;newVersion=b.Next;hiddenPin=b.Next<0?-1:b.Pin;plan=b.Plans[selected];searched=true;
                    view.Invalidate();cardRects.Clear();
                }
            }
            if(Time.realtimeSinceStartup<refreshAt&&!searchTask.IsCompleted)return;
            refreshAt=Time.realtimeSinceStartup+.2f;
            searchText=s.Status(MgaLoc.English);
            var snapshot=s.Current;
            if(snapshot.Rows.Length>0&&snapshot.Revision!=displayedRevision){
                var pin=Pinned;var chosen=plan;var order=sort;var filtered=clean;var cal=calendar;var en=MgaLoc.English;
                boardOwner=s;
                preparing=Task.Run(()=>new Board(s,snapshot,pin,chosen,order,filtered,cal,en));
            }else if(searchTask.IsCompleted){
                notice=message=searchText;
                searched=true;
                EndStream(true);
            }
        }
        void StreamFooter()
        {
            Label(searchText);
            BeginHorizontal();
            if(!stopping&&GUILayout.Button(MgaLoc.T("Parar e manter resultados"),theme.Main,ExpandWidth(true))){
                var captured=runningSearch;
                captured.Halt(true);
                queue.Enqueue(()=>{if(runningSearch==captured)StopStream();});
            }
            var session=runningSearch;
            Link(MgaLoc.T("Cancelar"),()=>{if(session==runningSearch)ResetSearch();});
            EndHorizontal();
            if(tab==1&&plan!=null&&layoutAvailable&&!layoutBusy)ApplyFooter();
        }
    }
}
