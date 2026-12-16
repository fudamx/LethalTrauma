using System;

namespace LethalTrauma;

internal sealed partial class Vitals
{
    internal float Surge,Crash;
    internal bool Stimulated=>Surge>0;
    internal bool Rebound=>Crash>0;
    internal bool DeferAir;
    float pantDelay,lightLeft,lightSpan,soundLeft,soundSpan,lightPeak,soundPeak;
    internal float Bleach=>lightSpan>0?lightPeak*SmoothFade(lightLeft/lightSpan):0;
    internal float Acoustic=>soundSpan>0?soundPeak*SmoothFade(soundLeft/soundSpan):0;
    static float SmoothFade(float v)=>v*v*(3-2*v);
    // Each dose clears independently. Latch severity at injection so decay cannot
    // cancel an already triggered arrest or its delayed cardiac damage.
    readonly System.Collections.Generic.Queue<double> doses=new();
    double clock;
    internal float AdrenalineLoad {get;private set;}
    internal int Toxicity {get;private set;}
    internal bool Arrest {get;private set;}
    internal bool Acute=>Toxicity>=2 && Stimulated;
    internal bool Critical=>Toxicity==3 && Stimulated;
    internal float Ringing=>Critical?1:Acute?.75f:Rebound && Toxicity==2?.27f:0;
    internal float AirBurn=>Critical?3:Acute?2.45f:Rebound?(Toxicity==2?2:1.75f):1;
    int strainDamage;
    internal int TakeStrain()
    {
        int damage=strainDamage;
        strainDamage=0;
        return damage;
    }
    void Decay(float dt)
    {
        if(doses.Count==0) return;
        clock+=dt;
        while(doses.Count>0 && doses.Peek()<=clock) doses.Dequeue();
        double load=0;
        foreach(double end in doses) load+=(end-clock)/100;
        AdrenalineLoad=(float)load;
    }
    internal static int StageFor(float load)=>load>2.1f?3:load>1.1f?2:load>0?1:0;
    internal void Inject()
    {
        if(Arrest) return;
        doses.Enqueue(clock+100);
        Decay(0);
        if(Critical) return; // additional doses must never postpone collapse
        Toxicity=StageFor(AdrenalineLoad);
        Surge=Toxicity==3?5:35;
        Crash=pantDelay=0;
        if(!Down && Critical) Emit(Breath.Choke,1);
        UpdatePulse();
    }
    void UpdatePulse()
    {
        if(Arrest) Pulse=0;
        else if(Critical) Pulse=242+8*(float)Math.Sin(Surge*13)+4*(float)Math.Sin(Surge*29);
        else if(Acute) Pulse=207+12*(float)Math.Sin(Surge*4);
        else if(Rebound) Pulse=Math.Max(174,Math.Min(195,Pulse));
    }
    internal void Stabilize()
    {
        if(!Arrest) return;
        Arrest=false;
        Toxicity=0;
        Pulse=96;
        Wake();
    }
    void ResetResponse()
    {
        doses.Clear(); clock=0; AdrenalineLoad=0;
        Toxicity=strainDamage=0; Arrest=false;
        Surge=Crash=pantDelay=lightLeft=soundLeft=0;
        DeferAir=false;
    }
    internal void FlashTrauma(float distance,float facing,bool clear,bool lightning,float scale=1)
    {
        float range=lightning?48:20;
        if(distance<0 || distance>=range || scale<=0) return;
        float proximity=1-distance/range;
        float visual=Unit(proximity*(.17f+.83f*Unit((facing+1)/2))*scale)*(clear?1:.035f);
        float audio=proximity*(clear?1:.32f);
        if(visual>Bleach)
        {
            lightPeak=visual;
            lightLeft=lightSpan=4+4*visual;
        }
        if(audio>Acoustic)
        {
            soundPeak=audio;
            soundLeft=soundSpan=3+9*audio;
        }
        if(clear && distance<=(lightning?5:3)) doubleTime=Math.Max(doubleTime,3.5f);
    }
    void ResponseStep(float dt,int fractures,int bleeding)
    {
        lightLeft=Math.Max(0,lightLeft-dt);
        soundLeft=Math.Max(0,soundLeft-dt);
        Decay(dt);
        if(Arrest) return;
        if(Stimulated)
        {
            float active=Math.Min(Surge,dt);
            Surge-=active;
            if(Stimulated)
            {
                UpdatePulse();
                pantDelay-=dt;
                if(Acute && !Down && pantDelay<=0)
                {
                    Emit(Critical?Breath.Gasp:Breath.Pant,1);
                    // Retain the fraction of a frame past the deadline, without replaying missed cues.
                    float period=Critical?.62f:1.15f;
                    pantDelay=period+pantDelay%period;
                }
                return;
            }
            dt-=active;
            if(Toxicity==3)
            {
                Arrest=true;
                strainDamage+=40;
                DeferAir=false;
                TimeLeft=BaseBlackout;
                Cause=Blackout.Cardiac;
                InterruptBreath();
                Pulse=0;
                return;
            }
            if(Toxicity==2) strainDamage+=20;
            Crash=Toxicity==2?35:20;
            pantDelay=0;
            if(!Down && DeferAir && SpO2<.75f) KnockOut(Blackout.Air,0,fractures,bleeding);
            DeferAir=false;
        }
        if(!Rebound) return;
        Crash=Math.Max(0,Crash-dt);
        if(!Rebound) Toxicity=0;
        else UpdatePulse();
        pantDelay-=dt;
        if(!Down && !Holding && !Inhaling && pantDelay<=0 && Rebound)
        {
            Emit(Breath.Pant,.74f);
            pantDelay=1.35f+pantDelay%1.35f;
        }
    }
}

internal enum TraceState { NoSignal, Normal, Fast, Critical, Arrhythmia, Flat }
internal static class Cardiac
{
    internal static TraceState Classify(Report flags,int value,StressStage stress,bool dead)
    {
        if(dead || (flags&Report.Down)!=0) return TraceState.Flat;
        if((flags&Report.Active)==0 || value==0 || (value&255)==0) return TraceState.NoSignal;
        if(TraumaState.DoseStage(value)>=2) return TraceState.Arrhythmia;
        if(((value>>8)&127)<=60 || ((value>>22)&127)<75) return TraceState.Critical;
        return stress==StressStage.Panic || (value&255)>=140?TraceState.Fast:TraceState.Normal;
    }
    internal static float Wave(TraceState state,double beat)
    {
        if(state==TraceState.Flat || state==TraceState.NoSignal) return 0;
        double phase=beat-Math.Floor(beat);
        double Peak(double centre,double w)=>Math.Max(0,1-Math.Abs(phase-centre)/w);
        double y=.13*Peak(.14,.055)-.24*Peak(.28,.03)+Peak(.33,.034)-.41*Peak(.38,.035)+.26*Peak(.62,.11);
        if(state==TraceState.Arrhythmia)
            y=y*(1+.48*Math.Sin(beat*4.73))+.19*Math.Sin(beat*69)*Math.Sin(beat*13)
                +.65*Peak(.72,.04)*Math.Sin(beat*8);
        if(state==TraceState.Fast) y+=.09*Math.Sin(beat*136);
        if(state==TraceState.Critical) y=.27*y+.05*Math.Sin(beat*83)*Math.Sin(beat*7);
        return (float)y;
    }
}
