using System;

namespace LethalTrauma;

// Reuse the status packet. An unconscious patient can still have a pulse.
internal sealed class BedsideSignal
{
    internal int Oxygen { get; private set; }
    internal int Bpm { get; private set; }
    internal int Charges { get; private set; }
    internal TraceState State { get; private set; }=TraceState.NoSignal;
    internal double Beat { get; private set; }
    internal bool Live => State!=TraceState.NoSignal;
    ulong patient=Cases.NoId;

    internal void Update(ulong id,int reading,int stock,float elapsed)
    {
        Charges=Math.Clamp(stock,0,6);
        if(id==Cases.NoId || reading==0)
        {
            patient=Cases.NoId;
            Oxygen=Bpm=0;
            State=TraceState.NoSignal;
            Beat=0;
            return;
        }
        Bpm=reading&255;
        Oxygen=Math.Min(100,(reading>>22)&127);
        State=Bpm==0?TraceState.Flat:Cardiac.Classify(Report.Active,reading,StressStage.Calm,false);
        Beat=id==patient?Beat+Math.Max(0,elapsed)*Bpm/60d:0;
        patient=id;
    }

    internal float Trace(float secondsAgo)=>Cardiac.Wave(State,Beat-secondsAgo*Bpm/60d);
}