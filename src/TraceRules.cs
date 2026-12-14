using System;
namespace LethalTrauma;

internal enum Print { Drop, Pool, Palm, Boot, Tear }
internal static class TraceRules
{
    internal const int Limit=128;
    internal static float Age(float age,float dt,bool exposed,bool rain)=>age+Math.Max(0,dt)*(exposed && rain?12:1);
    internal static int Dry(float age)=>age<12?0:age<32?1:age<65?2:3;
    internal static bool Crawl(Report s)=>(s&(Report.LostLegs|Report.Prone))!=0;
    internal static bool HasHand(Report s,bool left)=> (s&(left?Report.LostLeftArm:Report.LostRightArm))==0;
    internal static bool CanWipe(Report s,bool holding)=>
        (s&(Report.Down|Report.Head|Report.Treating))==0 && (s&Report.LostArms)!=Report.LostArms &&
        (!holding || (s&Report.LostArms)==0);
    internal static float Interval(Report s,bool moving)=>((s&Report.Heavy)!=0?.48f:1.15f)*(moving?1:2.4f);
    internal static float Soil(float value,float dt,bool water,bool bleeding,bool rain)=>
        Math.Clamp(value+Math.Max(0,dt)*(water?-.55f:bleeding?.22f:rain?-.035f:0),0,1);
    internal static bool Fresh(float age,Print kind)=>age<20 && kind!=Print.Boot;
}
