using System;
namespace LethalTrauma;

internal static class MotionRules
{
    internal static float Approach(float current,float target,float rate,float dt) =>
        current+(target-current)*(1f-(float)Math.Exp(-rate*Math.Max(0,dt)));
    internal static float Limp(Report state)
    {
        float Severity(Limb side)=>(state&TraumaState.FractureBit(side))!=0?1:
            (state&TraumaState.SupportBit(side))!=0?.42f:0;
        return Severity(Limb.LeftLeg)-Severity(Limb.RightLeg);
    }
    internal static float Plant(float lift)=>1-Math.Clamp((lift-.035f)/.15f,0,1);
    internal static bool Torso(string bone)=>bone is "spine" or "hips" or "pelvis" or "mixamorig:hips"
        or "spine.001" or "spine.002" or "spine.003" or "chest" or "upperchest"
        or "mixamorig:spine" or "mixamorig:spine1" or "mixamorig:spine2";
}
