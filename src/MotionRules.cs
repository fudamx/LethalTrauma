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
    // The local crawl mesh keeps the waist and distal arms. Upper sleeves,
    // collar and chest can intersect the near plane when looking down.
    internal static bool CrawlBody(string key)=>
        key is "hips" or "pelvis" or "spine" or "mixamorig:hips" or "mixamorig:spine" ||
        key.Contains("forearm") || key.Contains("lowerarm") || key.Contains("arm.l_lower") ||
        key.Contains("arm.r_lower") || key.Contains("hand") || key.Contains("finger") ||
        key.Contains("thumb") || key.Contains("wrist") || key.Contains("pinky") ||
        key.Contains("index") || key.Contains("middle") || key.Contains("ring");
    internal static bool Torso(string bone)=>bone is "spine" or "hips" or "pelvis" or "mixamorig:hips"
        or "spine.001" or "spine.002" or "spine.003" or "chest" or "upperchest"
        or "mixamorig:spine" or "mixamorig:spine1" or "mixamorig:spine2";
}
