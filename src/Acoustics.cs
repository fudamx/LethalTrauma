using System;

namespace LethalTrauma;

internal enum SuitCue { Fabric, Tank, Limp, Pain, MetalStep }

internal static class Acoustics
{
    internal static bool Audible(int data,bool sealedMask) =>
        BreathEvent.Valid(data) && BreathEvent.Kind(data) switch
        {
            Breath.Cough or Breath.Choke or Breath.Gasp or Breath.Panic => true,
            Breath.Pant => !sealedMask && BreathEvent.Force(data)>=.8f,
            _ => false
        };

    // The top bit travels with the stage even when there is no change in injury flags.
    internal static byte Status(StressStage stage,float blood,float oxygen) =>
        (byte)((int)stage | (blood<=.6f || oxygen<.75f ? 128 : 0));
    internal static StressStage Stage(byte status)=>(StressStage)(status&31);
    internal static float Voice(Report report,byte status)
    {
        if((report&Report.Active)==0) return 0;
        if((report&Report.Down)!=0) return 1;
        return status>=128 || Stage(status)==StressStage.Panic ? .65f : 0;
    }

    internal static float Hearing(float mix,float target,float dt)
    {
        float step=dt*(target>mix?3f:.32f);
        return mix+Math.Clamp(target-mix,-step,step);
    }

    internal static string Cue(SuitCue cue)=>cue switch
    {
        SuitCue.Fabric=>"Fabric",SuitCue.Tank=>"Tank",SuitCue.Limp=>"Limp",
        SuitCue.Pain=>"Pain",SuitCue.MetalStep=>"MetalStep",_=>""
    };
}

internal sealed class VoiceFilter
{
    internal volatile float Severity;
    readonly float[] history=new float[8];
    float mix;
    internal void Process(float[] samples,int channels)
    {
        float target=Severity;
        if(target>=1)
        {
            Array.Clear(samples,0,samples.Length);
            Array.Clear(history,0,history.Length);
            mix=1;
            return;
        }
        if(channels<1 || channels>history.Length || (mix==0 && target==0)) return;
        for(int i=0;i<samples.Length;i++)
        {
            int c=i%channels;
            if(c==0) mix+=Math.Clamp(target-mix,-.001f,.001f);
            float dry=samples[i];
            float low=history[c]+=.24f*(dry-history[c]);
            float rough=low/(1+.85f*Math.Abs(low));
            samples[i]=(dry+mix*(rough-dry))*(1-.82f*mix);
        }
    }
}
