using System;
namespace LethalTrauma;

internal static class BreathSound
{
    internal static float BeatVolume(float pulse,float gain)=>
        .24f*Math.Clamp((pulse-105)/70,0,1)*Math.Clamp(gain,0,1);
    internal const int Rate=24000;
    internal static float[] Regulator(bool outward,bool low)
    {
        var samples=new float[(int)(Rate*(outward?.47:.36))];
        var rng=new Random(outward?522:528);
        double mid=0,bass=0,phase=0;
        for(int i=0;i<samples.Length;i++)
        {
            double t=i/(double)samples.Length,x=rng.NextDouble()*2-1;
            mid+=(x-mid)*(outward?.38:.73);
            bass+=(mid-bass)*.19;
            double air=(mid-bass)*(.54+.46*Math.Exp(-16*t));
            phase+=2*Math.PI*(outward?1150:1570)*(1-.05*t)/Rate;
            if(low) air+=.39*Math.Sin(phase);
            double env=Math.Min(1,t*48)*Math.Min(1,(1-t)*5);
            samples[i]=(float)Math.Clamp(air*env,-1,1);
        }
        return samples;
    }
    internal static float[] Airflow(Breath kind,float effort=1)
    {
        if(kind==Breath.Gasp) return Make(4);
        if(kind==Breath.Deep) return Make(2);
        bool cough=kind==Breath.Cough || kind==Breath.Choke;
        bool outward=kind==Breath.Exhale || kind==Breath.Pant;
        float duration=cough?.55f:outward?Vitals.ExhaleSeconds(effort):
            kind==Breath.Inhale?Vitals.FillSeconds:.15f;
        var samples=new float[(int)(Rate*duration)];
        var rng=new Random(416+(int)kind);
        double smooth=0,slow=0,phase=0;
        for(int i=0;i<samples.Length;i++)
        {
            double t=i/(double)samples.Length,noise=rng.NextDouble()*2-1;
            smooth+=(outward?.14:.43)*(noise-smooth);
            slow+=.07*(smooth-slow);
            double voice=0,env=Math.Sin(Math.PI*t);
            if(kind==Breath.Inhale || outward)
                env=Math.Min(1,i/(.012*Rate))*Math.Min(1,(1-t)*7)*(outward?1-.6*t:.72+.28*env);
            if(cough)
            {
                double burst=t<.51?t:t-.51;
                env=Math.Min(1,burst*64)*Math.Exp(-7*burst)*Math.Min(1,(1-t)*30);
                phase+=2*Math.PI*(kind==Breath.Choke?95:154)*(1+.3*noise-burst)/Rate;
                voice=.32*Math.Sin(phase)+.12*Math.Sin(3*phase);
            }
            if(kind==Breath.Panic) env*=.6+.4*Math.Cos(4*Math.PI*t);
            samples[i]=(float)Math.Clamp((smooth-.72*slow+voice)*env,-.86,.86);
        }
        return samples;
    }

    internal static float[] Sever(bool voice)
    {
        var samples=new float[voice?Rate*8/10:Rate/4];
        var rng=new Random(911);
        double phase=0,air=0;
        for(int i=0;i<samples.Length;i++)
        {
            double t=i/(double)Rate,noise=rng.NextDouble()*2-1;
            air+=.24*(noise-air);
            double f=155+128*Math.Sin(Math.PI*Math.Pow(t/.8,.54))+6*Math.Sin(t*54)+noise*5;
            phase+=2*Math.PI*f/Rate;
            double y=voice?(.22*Math.Sin(phase)+.19*Math.Sin(phase*3)+.09*Math.Sin(phase*5)+.2*air)
                *Math.Min(1,t*20)*Math.Pow(1-t/.8,.7):
                .44*noise*Math.Exp(-t*99)+.4*Math.Sin(t*604)*Math.Exp(-t*26)
                +.42*air*Math.Exp(-Math.Abs(t-.058)*52);
            samples[i]=(float)Math.Clamp(y,-1,1);
        }
        return samples;
    }
    // A close double thump, or filtered cloth noise with a buckle transient.
    internal static float[] Foley(int surface)
    {
        var samples=new float[Rate*4/10];
        var random=new Random(731+surface);
        double filtered=0;
        for(int i=0;i<samples.Length;i++)
        {
            double t=i/(double)Rate;
            if(surface<0)
            {
                double Beat(double v)=>v<0?0:Math.Sin(400*v)*Math.Exp(-26*v);
                samples[i]=(float)(Beat(t)+.62*Beat(t-.125));
                continue;
            }
            double env=Math.Sin(Math.PI*t/.4);
            filtered+=(random.NextDouble()*2-1-filtered)*(.11+.09*surface);
            double buckle=t<.21?0:Math.Sin((surface==2?8200:3200)*(t-.21))*Math.Exp(-90*(t-.21));
            samples[i]=(float)(env*(.76*filtered+(surface==2?.32:.09)*buckle));
        }
        return samples;
    }
    internal static float[] Fall()
    {
        var samples=new float[Rate/2];
        var random=new Random(416);
        double cloth=0;
        for(int i=0;i<samples.Length;i++)
        {
            double t=i/(double)Rate;
            cloth+=.28*(random.NextDouble()*2-1-cloth);
            double thud=Math.Sin(t*(530-310*t))*Math.Exp(-19*t);
            double buckle=t<.115?0:Math.Sin(2950*(t-.115))*Math.Exp(-42*(t-.115));
            samples[i]=(float)((.72*thud+.22*buckle+.48*cloth*Math.Exp(-9*t))*Math.Min(1,t*360));
        }
        return samples;
    }
    // Turbulent airflow shaped by a few broad vocal tract resonances.
    internal static float[] Make(int variant)
    {
        var random=new Random(2347+variant*173);
        double length=variant==4?.31:.78+.055*variant;
        var data=new float[(int)(Rate*length)];
        double[] a=new double[3],b=new double[3],x=new double[3],y=new double[3];
        double[] hz={325,870,1750},width={160,360,660};
        for(int j=0;j<3;j++)
        {
            double r=Math.Exp(-Math.PI*width[j]/Rate);
            a[j]=2*r*Math.Cos(2*Math.PI*hz[j]*(.94+random.NextDouble()*.12)/Rate);
            b[j]=r*r;
        }
        double prev=0,peak=.001,flutter=0;
        for(int i=0;i<data.Length;i++)
        {
            double t=i/(data.Length-1.0),n=random.NextDouble()*2-1;
            double air=n-prev;
            prev=n;
            flutter=.998*flutter+.002*n;
            for(int j=0;j<3;j++)
            {
                double z=air+a[j]*x[j]-b[j]*y[j];
                y[j]=x[j];x[j]=z;
            }
            double env=Math.Pow(Math.Sin(Math.PI*t),1.35)*(1.36-t)*(.93+.07*Math.Sin(t*19+variant)+flutter*2);
            // Short internal reflection and a low regulator resonance.
            double reflected=i>=144?data[i-144]*.24:0;
            double sample=(x[0]*.86+x[1]*(.52-.26*t)+x[2]*.08+reflected)*env;
            if(variant==4) sample=sample*(.55+.4*Math.Sin(t*27))+.22*env*Math.Sin(1150*t-230*t*t);
            peak=Math.Max(peak,Math.Abs(sample));
            data[i]=(float)sample;
        }
        for(int i=0;i<data.Length;i++) data[i]*=(float)(.84/peak);
        return data;
    }
}
