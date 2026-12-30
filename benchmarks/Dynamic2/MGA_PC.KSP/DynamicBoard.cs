// SPDX-License-Identifier: MPL-2.0
using System;
using System.Linq;
namespace MGA_PC.KSP
{
    public sealed partial class FlightHarness
    {
        // The worker owns its result records. The panel edits only its private copies.
        internal sealed class Board
        {
            internal PlanningJob.Stream Source;
            internal PlanningJob.Entry[] Entries;
            internal System.Collections.Generic.List<PlanningJob.Result> Data;
            internal FlightPlan[] Plans;
            internal Card[] Cards, Rank;
            internal string[] Labels;
            internal int Revision, Pin, Next=-1, Sort;
            internal bool Clean,English;
            internal GameCalendar Calendar;
            internal PlanningJob.Entry Requested;
            internal FlightPlan SelectedPlan;
            public Board(PlanningJob.Stream source,PlanningJob.Stream.View snapshot,
                PlanningJob.Entry pin,FlightPlan selectedPlan,int sort,bool clean,GameCalendar clock,bool english)
            {
                Source=source;Requested=pin;SelectedPlan=selectedPlan;
                Sort=sort;Clean=clean;Calendar=clock;English=english;
                Revision=snapshot.Revision;Entries=snapshot.Rows;
                Pin=pin==null?0:Array.IndexOf(Entries,pin);
                if(Pin<0){
                    Next=Array.FindIndex(Entries,e=>e.Key==pin.Key);
                    Pin=Entries.Length;
                    Entries=Entries.Concat(new[]{pin}).ToArray();
                }
                Data=Entries.Select(x=>x.Row.Copy()).ToList();
                if(pin!=null)Data[Pin].Plan=selectedPlan;
                Plans=Data.Select(x=>x.Plan).ToArray();
                Cards=Data.Select((r,i)=>new Card(i,r.Plan,clock,r)).ToArray();
                Rank=Card.Rank(Next<0?Cards:Cards.Take(Pin).ToArray(),sort,clean);
                Labels=Cards.Select(c=>Human.TotalSpeed(c.Total)+" m/s   "+c.Route).ToArray();
            }
        }
    }
}
