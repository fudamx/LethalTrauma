using System;
namespace LethalTrauma;

internal static class MotionRules
{
    internal static void Stagger(ref float x,ref float y,float tilt)
    {
        if(tilt<=0 || y==0) return;
        // A positive helmet roll leans to the left. Never move an idle player.
        float angle=.22f*tilt*tilt*Math.Sign(y);
        float c=(float)Math.Cos(angle),s=(float)Math.Sin(angle);
        float old=x;
        x=old*c-y*s;
        y=old*s+y*c;
    }

    internal static float Approach(float current,float target,float rate,float dt) =>
        current+(target-current)*(1f-(float)Math.Exp(-rate*Math.Max(0,dt)));
    internal static float Limp(Report state)
    {
        float Severity(Limb side)=>(state&TraumaState.FractureBit(side))!=0?1:
            (state&TraumaState.SupportBit(side))!=0?.42f:0;
        return Severity(Limb.LeftLeg)-Severity(Limb.RightLeg);
    }
    internal static float Plant(float lift)=>1-Math.Clamp((lift-.035f)/.15f,0,1);
    internal static bool Gear(string key)=>key.Contains("backpack") || key.Contains("tank") ||
        key.Contains("oxygen") || key.Contains("airpack") || key.Contains("collar") ||
        key.Contains("neck") || key.Contains("helmet") || key.Contains("visorrim");
    internal static bool CrawlBody(string key)=>!BoneNames.Match(key,Limb.Head) && !Gear(key);

    // Normalised hip-to-neck coordinates. The centre of the collar and the
    // rear equipment are part of the torso submesh on the standard suit.
    internal static bool ObstructsView(float height,float side,float front,bool crawling=true)=>
        (!crawling && height>.5f) ||
        (height>.81f && Math.Abs(side)<.31f) ||
        (height>.12f && front<-.055f && Math.Abs(side)<.56f);

    internal static float Downhill(float alignment,float normalY)=>
        alignment<=.1f || normalY<=.55f?1:1+.45f*Math.Clamp(alignment,0,1)*
            (float)Math.Acos(Math.Clamp(normalY,0,1));

    internal const float ThighCut=.32f;

    internal static float StandingLead(float pitch)
    {
        float t=Math.Clamp((pitch-30f)/60f,0,1);
        return .10f*t*t*(3-2*t);
    }

    internal static bool LowerTorso(string bone)=>bone is "spine" or "hips" or "pelvis"
        or "spine.001" or "mixamorig:hips" or "mixamorig:spine";

    internal const float EyeLead=.25f;
    internal static float CrawlReach(float chest,float previous)=>
        Math.Max(previous,Math.Clamp(chest,0,.4f)+EyeLead);
    internal static float CrawlPitch(float degrees)=>Math.Clamp(degrees,-85f,78f);

    internal static bool Torso(string bone)=>bone is "spine" or "hips" or "pelvis" or "mixamorig:hips"
        or "spine.001" or "spine.002" or "spine.003" or "chest" or "upperchest"
        or "mixamorig:spine" or "mixamorig:spine1" or "mixamorig:spine2";
}
