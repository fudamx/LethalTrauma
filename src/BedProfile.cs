using System;

namespace LethalTrauma;

// Metres above the deck. Preserve the pivot used by existing ship saves.
internal static class BedProfile
{
    internal const float Pivot=.91f, Surface=.69f, BackAngle=28, Hip=-.11f, Seat=.11f, Knee=.55f;
    internal const float Rise=.09f, FootDrop=.122f;
    internal static float Height(float x)
    {
        if(x<Hip) return Surface+(Hip-x)*(float)Math.Tan(BackAngle*Math.PI/180);
        if(x<Seat) return Surface;
        if(x<Knee) return Surface+Rise*(x-Seat)/(Knee-Seat);
        return Surface+Rise-FootDrop*(x-Knee)/(1.14f-Knee);
    }
}