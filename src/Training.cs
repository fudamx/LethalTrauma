using GameNetcodeStuff;
using UnityEngine;
using UnityEngine.InputSystem;

namespace LethalTrauma;

// Local training target. Never register a fake NetworkObject or reserve a player slot.
internal static class Training
{
    internal const ulong Id=ulong.MaxValue-7;
    internal static readonly TraumaState Patient=new();
    internal static bool Active {get;private set;}
    internal static int Health {get;private set;}
    internal static void Clear()
    {
        if(!Active) return;
        Active=false;
        Patient.Reset();
        World.RemoveDummy();
    }
    internal static bool Aim(PlayerControllerB p)=>Active && World.AimDummy(p);
    internal static bool Input(PlayerControllerB p,Keyboard keys,System.Action<string> notify)
    {
        bool alt=keys[Key.LeftAlt].isPressed;
        if(alt && keys[Key.T].wasPressedThisFrame)
        {
            if(Active){Clear();notify("Training ended");return true;}
            if(!World.CreateDummy(p)){notify("Find clear ground");return true;}
            Active=true;
            Reset();
            notify("Training / aim to inspect / F5-F9 / Alt 1-0");
            return true;
        }
        if(!Active) return false;
        if(!Aim(p)) return false;
        if(alt)
            for(int i=0;i<5;i++)
                if(keys[(Key)((int)Key.Digit1+i)].wasPressedThisFrame)
                {
                    if(Patient.Sever((Limb)i)) Health=i==4?0:System.Math.Max(1,Health-18);
                    World.PoseDummy(Patient);
                    return true;
                }
        if(keys.f9Key.wasPressedThisFrame) Reset();
        else if(alt && keys.f8Key.wasPressedThisFrame) Patient.Life.SyncWater(.2f);
        else if(Patient.Terminal) return keys.f5Key.wasPressedThisFrame || keys.f6Key.wasPressedThisFrame ||
            keys.f7Key.wasPressedThisFrame || keys.f8Key.wasPressedThisFrame;
        else if(keys.f5Key.wasPressedThisFrame) Patient.Life.KnockOut(Blackout.Hit,40,0,0);
        else if(keys.f6Key.wasPressedThisFrame) {var limb=Patient.Hit(Impact.Fall,30,true,1,1,1); if(limb.HasValue) Patient.Detail(Anatomy.Part(limb.Value,1),Lesion.Fracture);}
        else if(keys.f7Key.wasPressedThisFrame) {var limb=Patient.Hit(Impact.Blow,30,true,1,1,1); if(limb.HasValue) Patient.Detail(Anatomy.Part(limb.Value,1),Lesion.Fracture);}
        else if(keys.f8Key.wasPressedThisFrame) Patient.Hit(Impact.Wound,30,true,1,1,1);
        else return false;
        World.PoseDummy(Patient);
        return true;
    }
    static void Reset()
    {
        Health=100;
        Patient.Reset();
        World.PoseDummy(Patient);
    }
}
