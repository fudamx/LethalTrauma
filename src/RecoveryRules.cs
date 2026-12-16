using System;

namespace LethalTrauma;

internal static class RecoveryRules
{
    internal static int Sensitivity(int value) => value > 0 ? value : 10;

    internal static float Gain(float previous,float distress,float dt)
    {
        if (!float.IsFinite(dt) || dt<=0 || !float.IsFinite(distress) || distress<=0) return 1;
        if (!float.IsFinite(previous)) previous=1;
        float target=1-.85f*Math.Min(1,distress);
        return Math.Clamp(target+(previous-target)*(float)Math.Exp(-dt/.08f),.15f,1);
    }

    internal static float Volume(float current,float saved,int sensitivity,bool muted)
    {
        if (float.IsFinite(current) && current>0) return current;
        if (!float.IsFinite(saved)) return .5f;
        if (saved==0 && sensitivity<=0 && !muted) return .5f;
        return Math.Clamp(saved,0,1);
    }

    internal static float Mix(float current,float target,float dt,bool reset)
    {
        if (reset || !float.IsFinite(target) || target<=0) return 0;
        return Acoustics.Hearing(float.IsFinite(current)?current:0,target,dt);
    }

    internal static float Cutoff(float mix) => 480+21520*(1-mix)*(1-mix);
}
