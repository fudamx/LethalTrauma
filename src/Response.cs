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
    internal void Inject()
    {
        if(Stimulated || Rebound) return;
        Surge=35;DeferAir=false;
    }
    void ResetResponse()
    {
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
        if(Stimulated)
        {
            float active=Math.Min(Surge,dt);
            Surge-=active;
            if(Stimulated) return;
            dt-=active;
            Crash=22; pantDelay=0;
            if(!Down && DeferAir && SpO2<.75f) KnockOut(Blackout.Air,0,fractures,bleeding);
            DeferAir=false;
        }
        if(!Rebound) return;
        Crash=Math.Max(0,Crash-dt);
        Pulse=Math.Max(Pulse,174);
        pantDelay-=dt;
        if(!Down && !Holding && !Inhaling && pantDelay<=0 && Rebound)
        {
            Emit(Breath.Pant,.74f);
            pantDelay=1.35f;
        }
    }
}

internal enum TraceState { NoSignal, Normal, Fast, Critical, Flat }
internal static class Cardiac
{
    internal static TraceState Classify(Report flags,int value,StressStage stress,bool dead)
    {
        if(dead || (flags&Report.Down)!=0) return TraceState.Flat;
        if((flags&Report.Active)==0 || value==0 || (value&255)==0) return TraceState.NoSignal;
        if(((value>>8)&127)<=60 || ((value>>22)&127)<75) return TraceState.Critical;
        return stress==StressStage.Panic || (value&255)>=140?TraceState.Fast:TraceState.Normal;
    }
    internal static float Wave(TraceState state,double beat)
    {
        if(state==TraceState.Flat || state==TraceState.NoSignal) return 0;
        double phase=beat-Math.Floor(beat);
        double Peak(double centre,double w)=>Math.Max(0,1-Math.Abs(phase-centre)/w);
        double y=.13*Peak(.14,.055)-.24*Peak(.28,.03)+Peak(.33,.034)-.41*Peak(.38,.035)+.26*Peak(.62,.11);
        if(state==TraceState.Fast) y+=.09*Math.Sin(beat*136);
        if(state==TraceState.Critical) y=.27*y+.05*Math.Sin(beat*83)*Math.Sin(beat*7);
        return (float)y;
    }
}