using System;

namespace LethalTrauma;

internal struct ContactBlood
{
    internal float Visor,Torso,Left,Right,Legs,Fresh;
    internal static float Freshness(float age)=>Math.Clamp(1-age/120f,0,1);
    internal static float Transfer(float fresh)=>fresh*fresh;
    internal static bool Hit(float distanceSquared,float facing,float approach)=>
        distanceSquared<=.55f*.55f && facing<-.25f && approach>0;
    // The lower lip is below the eye even when the player looks straight ahead.
    internal static float GlassDrop(float downward)=>.14f+.10f*Math.Clamp(downward,0,1);
    internal static bool Ground(bool crawling,bool down,float downward)=>down || crawling && downward>.57357644f;
    internal void Stain(ref float zone,float amount,float fresh)
    {
        if(amount<=0 || fresh<=0) return;
        zone=Math.Min(1,zone+amount*Transfer(fresh));
        Fresh=Math.Max(Fresh,fresh);
    }
    internal void Injury(int loss,Report missing)
    {
        Stain(ref Torso,Math.Clamp(loss*.013f,0,.7f)+(missing!=0?.43f:0),1);
        if((missing&Report.LostLeftArm)!=0) Stain(ref Left,.6f,1);
        if((missing&Report.LostRightArm)!=0) Stain(ref Right,.6f,1);
        if((missing&Report.LostLegs)!=0) Stain(ref Legs,.6f,1);
    }
    internal void Age(float dt,bool water)
    {
        Fresh=Math.Max(0,Fresh-dt/120);
        if(!water) return;
        float wash=dt*.6f;
        Visor=Math.Max(0,Visor-wash);
        Torso=Math.Max(0,Torso-wash);
        Left=Math.Max(0,Left-wash);
        Right=Math.Max(0,Right-wash);
        Legs=Math.Max(0,Legs-wash);
    }
    internal static ulong Coverage(ulong packed)=>packed&0xFFFFFFFFFFUL;
    static ulong Q(float x)=>(ulong)Math.Round(255*Math.Clamp(x,0,1));
    internal ulong Packed
    {
        get
        {
            ulong levels=Q(Visor)|Q(Torso)<<8|Q(Left)<<16|Q(Right)<<24|Q(Legs)<<32;
            return levels==0?0:levels|Q(Fresh)<<40;
        }
    }
    internal static ContactBlood From(ulong data)=>new ContactBlood {
        Visor=(byte)data/255f,Torso=(byte)(data>>8)/255f,Left=(byte)(data>>16)/255f,
        Right=(byte)(data>>24)/255f,Legs=(byte)(data>>32)/255f,Fresh=(byte)(data>>40)/255f
    };
}
