using System;

namespace LethalTrauma;

internal static class GlassRules
{
    internal static float ViewFov(float current,float extra) =>
        Math.Clamp(float.IsFinite(current)?current+extra:66f,66f,71f);

    internal static float HorizontalProjection(float vertical,int width,int height) =>
        vertical*height/width;

    internal static float CameraHeight(float worldY,float playerY)
    {
        float floor=playerY+.15f;
        return float.IsFinite(worldY)?Math.Max(floor,worldY):floor;
    }

    // Screen coordinates are centred on the reticle, with each axis in [-1,1].
    internal static float PeripheralAlpha(float x,float y)
    {
        float t=Math.Clamp((x*x+y*y-.09f)/.91f,0,1);
        return t*t*(3-2*t);
    }

    internal static float Opening(float x,float y)
    {
        float r=x*x/(.95f*.95f)+y*y/(.86f*.86f);
        return Math.Clamp((.96f-r)*16,0,1);
    }

    // The texture peaks at 31.4% alpha. Cap visible mist at 4.4% even at peak exertion.
    internal static float FogOpacity(float fog)=>float.IsFinite(fog)?Math.Clamp(fog,0,1)*.14f:0;

    internal static float BlackoutStep(float value,bool down,float dt) =>
        Math.Clamp(value+(down?3.2f:-1.9f)*Math.Clamp(dt,0,.1f),0,1);

    internal static float Exposure(float adapt,float flash,float closure)
    {
        if (!float.IsFinite(adapt) || !float.IsFinite(flash)) return 0;
        float ev=Math.Clamp(adapt,-.42f,.9f)+Math.Clamp(flash,0,1)*1.6f;
        return ev*(1-closure)-9*closure;
    }

    // Inverse mapping stays inside the texture even at the four corners.
    internal static float Dome(float x,float y)=>1-.065f*(x*x+y*y);
    internal static float Arc(float u,float v,bool left)
    {
        float y=2*v-1;
        return (.075f+(left?u:1-u)+.11f*y*y-.055f*y)/1.29f;
    }
    internal static float Coverage(float arc,float progress)
    {
        if(progress<=0) return 1;
        if(progress>=1) return 0;
        float t=Math.Clamp((arc-progress)*22+.5f,0,1);
        return t*t*(3-2*t);
    }
    internal static float Streak(float arc,float v,float progress,float dry)
    {
        if(progress<=0 && dry<=0) return 0;
        float swept=dry>0?1:1-Coverage(arc,progress);
        float bands=(float)Math.Sin(98*v+arc*7);
        return swept*(dry>0?Math.Clamp(dry/2,0,1):1)*(.018f+.02f*bands*bands);
    }
}
