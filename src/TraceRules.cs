using System;
namespace LethalTrauma;

internal enum Print { Drop, Pool, Palm, Boot, Tear }
internal static class TraceRules
{
    internal static int NextDepth(int occupied)
    {
        if((occupied&65535)==65535) return -1;
        int highest=15;
        while(highest>=0 && (occupied&(1<<highest))==0) highest--;
        int slot=(highest+1)%16;
        while((occupied&(1<<slot))!=0) slot=(slot+1)%16;
        return slot;
    }
    internal static float Offset(int layer)=>.0012f+Math.Clamp(layer,0,15)*.0004f;
    internal static float Gloss(int stage)=>stage switch {0=>.91f,1=>.69f,2=>.42f,_=>.23f};
    internal static bool CrawlVertex(Report region,Report missing,bool torso)=>
        region==Report.None?torso:(region&Report.Loss)!=0 && (region&missing)==0;
    internal const float Step=.18f;
    internal static int Samples(float distance)=>distance>=2 || distance<Step?0:(int)(distance/Step);
    internal static float JetSpeed(float pulse,bool detached)=>.42f+(detached?7:12)*pulse;
    internal static float Pressure(float age,float bpm)=>age>=1.8f?0:.53f+.47f*SeverRules.Pulse(age,bpm);
    internal const int Limit=1500;
    internal const float Lifetime=240;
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
    internal static float Age(float age,float dt,bool exposed,bool rain)=>age+Math.Max(0,dt)*(exposed && rain?12:1);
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
