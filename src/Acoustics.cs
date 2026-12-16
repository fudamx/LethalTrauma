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

    internal static float[] Suit(SuitCue cue)
    {
        const int rate=BreathSound.Rate;
        var samples=new float[(int)(rate*(cue==SuitCue.Pain?.52:.32))];
        var rng=new Random(710+(int)cue);
        double soft=0,phase=0;
        for(int i=0;i<samples.Length;i++)
        {
            double t=i/(double)rate,x=i/(double)samples.Length,a=2*Math.PI*t;
            double noise=2*rng.NextDouble()-1;
            soft+=.13*(noise-soft);
            phase+=2*Math.PI*(137+38*Math.Sin(Math.PI*x)+6*noise)/rate;
            double signal=cue switch
            {
                SuitCue.MetalStep => Math.Exp(-24*t)*(.45*Math.Sin(715*a)+.24*Math.Sin(1853*a)+.32*noise)
                    +.29*Math.Exp(-31*t)*Math.Sin(131*a),
                SuitCue.Tank => Math.Exp(-18*t)*(.44*Math.Sin(391*a)+.24*Math.Sin(987*a)+.19*noise),
                SuitCue.Limp => Math.Exp(-16*t)*(.64*Math.Sin((108-135*t)*a)+soft),
                SuitCue.Pain => Math.Sin(Math.PI*x)*(.31*Math.Sin(phase)+.16*Math.Sin(2*phase)+.3*soft),
                _ => (.38*noise-.26*soft)*Math.Sin(Math.PI*x)*(.7+.3*Math.Cos(17*a))
            };
            samples[i]=(float)(Math.Clamp(signal,-.94,.94)*Math.Min(1,t*260)*Math.Min(1,(1-x)*15));
        }
        return samples;
    }
}

// One instance per Dissonance playback stream. No Unity calls or allocations on the audio thread.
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
