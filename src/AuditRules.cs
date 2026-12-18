using System;

namespace LethalTrauma;

internal static class AuditRules
{
    internal static bool Optional(Type type)=>type!=typeof(DamageHook);
    internal static bool Stock(float actual,float expected)=>Math.Abs(actual-expected)<=0.000001f;
    internal static bool Unique(int count)=>count==1;
    internal static bool Visible(bool active,float opacity)=>active && opacity>.001f;
    internal static bool NeedWarm(int count)=>count<5;
    internal static bool Live(GrabbableObject? g,ulong id)=>g!=null && g.IsSpawned && g.NetworkObjectId==id;
}
