using System;
namespace LethalTrauma;

public enum BloodPreset { Full, Balanced, Light }
internal enum Print { Drop, Pool, Palm, Boot, Tear }
internal static class TraceRules
{
    // Keep the breath plume entirely below the centre, even at peak distress.
    internal static float Condensation(float u,float v,float grain)
    {
        float x=(u-.5f)/.58f,y=(v-.12f)/.28f;
        float t=Math.Clamp(1-x*x-y*y,0,1);
        return t*t*(3-2*t)*(.31f+.008f*(grain-.5f));
    }

    internal static int NextDepth(int occupied)
    {
        if((occupied&65535)==65535) return -1;
        int highest=15;
        while(highest>=0 && (occupied&(1<<highest))==0) highest--;
        int slot=(highest+1)%16;
        while((occupied&(1<<slot))!=0) slot=(slot+1)%16;
        return slot;
    }
    internal static float FilmGloss(float edge,float noise,float streak)=>
        Math.Clamp(1-.66f*edge+.08f*noise-.23f*streak,0,1);
    internal const float MinGloss=.55f,MaxGloss=.65f;
    internal static float MaskWeight(int stage)=>stage switch {0=>1f,1=>.74f,2=>.46f,_=>.20f};
    // The last two cells hold hand and boot prints. Smears keep their third stage.
    internal static int Tile(Print kind,int style,float age)=>kind switch
    {
        Print.Palm=>14, Print.Boot=>15,
        _=>style+4*Math.Min(Dry(age),style>=2?2:3)
    };
    internal const float Step=.35f;
    internal const float DropDelay=.5f;
    internal static (int trails,int impacts) Limits(BloodPreset preset)=>preset switch
    {
        BloodPreset.Light=>(150,50),
        BloodPreset.Balanced=>(500,200),
        _=>(TrailLimit,SprayLimit)
    };
    internal static bool VisibleMark(int index,int trails,int impacts,BloodPreset preset)
    {
        var limit=Limits(preset);
        return index<trails ? index>=trails-limit.trails : index>=trails+impacts-limit.impacts;
    }
    internal static int Samples(float distance)=>distance>=2 || distance<Step?0:(int)(distance/Step);
    internal static float JetSpeed(float pulse,bool detached)=>.42f+(detached?7:12)*pulse;
    internal static float Pressure(float age,float bpm)=>age>=1.8f?0:.53f+.47f*SeverRules.Pulse(age,bpm);
    internal const int TrailLimit=1000,SprayLimit=800;
    internal const float DrawDistance=25f,ProjectionDepth=.20f;
    internal static float Alignment(float cosine)=>Math.Clamp((cosine-.5f)/.3f,0,1);
    internal static bool AdmitHit(ref int phase)
    {
        phase=(phase+1)%3;
        return phase==0;
    }
    internal static float SmearWidth(float age)
    {
        float t=Math.Clamp(age/120,0,1);
        return 1-.60f*t*t*(3-2*t);
    }
    internal const float Lifetime=294;
    internal static float Depth(int slot,bool spray)=>.0006f+Math.Clamp(slot,0,15)*.0005f+(spray?.00025f:0);
    internal static int Style(int seed,bool smear)=>smear?2+seed%2:seed%2;
    internal static float Spin(int seed,bool smear)=>smear?((seed>>16)%13)-6:(seed>>16)%360;
    internal static float Fade(float age)=>Math.Clamp((Lifetime-age)/24,0,1);
    internal static int Seed(float x,float y,float z,int angle)
    {
        unchecked
        {
            int n=(int)Math.Round(x*100)*73856093 ^ (int)Math.Round(y*100)*19349663 ^
                (int)Math.Round(z*100)*83492791 ^ angle*7919;
            n=(n^(n>>16))*0x45d9f3b;
            return (n^(n>>16))&int.MaxValue;
        }
    }
    internal static float Age(float age,float dt,bool exposed,bool rain)=>age+Math.Max(0,dt)*(exposed && rain?1.5f:1);
    internal static int Dry(float age)=>age<12?0:age<32?1:age<65?2:3;
    internal static bool Crawl(Report s)=>(s&(Report.LostLegs|Report.Prone))!=0;
    internal static bool HasHand(Report s,bool left)=> (s&(left?Report.LostLeftArm:Report.LostRightArm))==0;
    internal static bool CanWipe(Report s,bool holding)=>
        (s&(Report.Down|Report.Head|Report.Treating))==0 && (s&Report.LostArms)!=Report.LostArms &&
        (!holding || (s&Report.LostArms)==0);
    internal static float Interval(Report s,bool moving)=>((s&Report.Heavy)!=0?.28f:.68f)*(moving?1:2.4f);
    internal static float Soil(float value,float dt,bool water,bool bleeding,bool rain)=>
        Math.Clamp(value+Math.Max(0,dt)*(water?-.55f:bleeding?.22f:rain?-.035f:0),0,1);
    internal static bool Fresh(float age,Print kind)=>age<20 && kind!=Print.Boot;
}

internal static class SeverRules
{
    internal static bool Masked(int before,int after)=>after==1 && before-after>=2;
    internal static float Pulse(float age,float bpm)
    {
        if(age<0 || age>=1.8f) return 0;
        double cycle=age*Math.Clamp(bpm,90,185)/60;
        return (float)Math.Pow(Math.Max(0,Math.Cos(cycle*2*Math.PI)),4)*(1-age/2);
    }
    internal static float Drain(int missing,float age)=>missing<=0?0:
        Math.Min(3,missing)*(.0025f+.009f*Math.Max(0,1-age/1.8f));
    internal static float Contact(float old,bool touching,bool wet,float dt)=>
        wet?Math.Max(0,old-.7f*dt):touching?1:old;
    internal static int Component(float v)=>float.IsInfinity(v) || float.IsNaN(v)?0:
        (int)Math.Round(Math.Clamp(v,-100,100)*100);
    internal static ulong Encode(UnityEngine.Vector3 v)=>
        (ushort)Component(v.x)|((ulong)(ushort)Component(v.y)<<16)|((ulong)(ushort)Component(v.z)<<32);
    internal static UnityEngine.Vector3 Decode(ulong v)=>new UnityEngine.Vector3{
        x=(short)v*.01f,y=(short)(v>>16)*.01f,z=(short)(v>>32)*.01f};
}

// Capacity is per stream. Retiring one stream never borrows from the other.
internal sealed class MarkPool<T> where T:class,new()
{
    readonly int limit;
    readonly System.Collections.Generic.Stack<T> free;
    internal readonly System.Collections.Generic.List<T> active;
    internal MarkPool(int capacity)
    {
        limit=capacity;free=new(capacity);active=new(capacity);
    }
    internal void Warm()
    {
        while(active.Count+free.Count<limit) free.Push(new T());
    }
    internal T Rent()
    {
        if(active.Count==limit) Return(0);
        var mark=free.Count==0?new T():free.Pop();
        active.Add(mark);
        return mark;
    }
    internal void Return(int index)
    {
        free.Push(active[index]);active.RemoveAt(index);
    }
}
