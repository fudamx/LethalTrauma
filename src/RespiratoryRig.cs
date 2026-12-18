using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using GameNetcodeStuff;
using HarmonyLib;
using UnityEngine;

namespace LethalTrauma;

public sealed partial class Plugin
{
    partial void RestoreChest()=>RespiratoryRig.Restore();
    partial void ClearChest()
    {
        RespiratoryRig.Clear();
        effects.ClearBreaths();
    }
}

internal sealed class RespiratoryRig
{
    sealed class Bone
    {
        readonly Transform bone;
        readonly bool shoulder;
        Vector3 position,scale;
        Quaternion rotation;
        bool applied;
        internal Bone(Transform bone,bool shoulder)
        {
            this.bone=bone;
            this.shoulder=shoulder;
        }
        internal void Apply(float lift)
        {
            if(bone==null) return;
            Restore();
            position=bone.localPosition;
            rotation=bone.localRotation;
            scale=bone.localScale;
            applied=true;
            if(shoulder)
                bone.position+=Vector3.up*(lift*.014f);
            else
            {
                bone.localRotation=rotation*Quaternion.Euler(-1.35f*lift,0,0);
                bone.localScale=Vector3.Scale(scale,new Vector3(1+.012f*lift,1,1+.023f*lift));
            }
        }
        internal void Restore()
        {
            if(!applied || bone==null) return;
            bone.localPosition=position;
            bone.localRotation=rotation;
            bone.localScale=scale;
            applied=false;
        }
    }

    static readonly Dictionary<PlayerControllerB,RespiratoryRig> rigs=new();
    readonly List<Bone> bones=new();
    Transform? body,arms;
    float last,volume,force,lift;
    Breath kind;
    bool Sealed=>kind==Breath.Hold && Time.time-last<Vitals.RestHoldSeconds+1;
    static RespiratoryRig For(PlayerControllerB p)
    {
        if(!rigs.TryGetValue(p,out var rig)) rigs.Add(p,rig=new RespiratoryRig());
        return rig;
    }
    internal static void Receive(PlayerControllerB p,int data)
    {
        var rig=For(p);
        rig.kind=BreathEvent.Kind(data);
        rig.volume=BreathEvent.Volume(data);
        rig.force=BreathEvent.Force(data);
        rig.last=Time.time;
    }
    internal static float StepGain(PlayerControllerB player)=>
        (Plugin.StateFor(player)?.Life.Holding ?? (rigs.TryGetValue(player,out var rig) && rig.Sealed))?.4f:1;

    float Remote()
    {
        if(Sealed) return lift;
        float age=Time.time-last;
        bool outflow=kind==Breath.Exhale || kind==Breath.Pant || kind==Breath.Cough || kind==Breath.Choke;
        float target=.62f*(Mathf.Max(0,volume-age/18)-.55f)
            +force*(outflow?-.34f:1)*Mathf.Clamp01(1.7f-age*2.5f);
        if(age>18) target=0;
        return lift=Mathf.Lerp(lift,target,Time.deltaTime*(outflow?6:15));
    }
    void Bind(Transform? root)
    {
        if(root==null) return;
        foreach(var t in root.GetComponentsInChildren<Transform>(true))
        {
            switch(t.name)
            {
                case "spine.002": case "spine.003": bones.Add(new Bone(t,false)); break;
                case "clavicle.L": case "clavicle.R": case "shoulder.L": case "shoulder.R":
                    bones.Add(new Bone(t,true)); break;
            }
        }
    }
    internal void Pose(PlayerControllerB p,bool local,float amplitude)
    {
        var root=p.thisPlayerModel!=null?p.thisPlayerModel.rootBone:null;
        var view=local && p.thisPlayerModelArms!=null?p.thisPlayerModelArms.rootBone:null;
        if(view==root) view=null;
        if(root!=body || view!=arms)
        {
            foreach(var bone in bones) bone.Restore();
            bones.Clear();
            Bind(body=root);
            Bind(arms=view);
        }
        foreach(var bone in bones) bone.Apply(amplitude);
    }
    internal static void ApplyFrame()
    {
        var players=StartOfRound.Instance?.allPlayerScripts;
        if(players==null) return;
        foreach(var player in players) if(player!=null) ApplyPlayer(player);
    }
    static void ApplyPlayer(PlayerControllerB p)
    {
        if(!p.isPlayerControlled || p.isPlayerDead) return;
        var life=Plugin.StateFor(p)?.Life;
        if(life!=null) For(p).Pose(p,true,life.Down?0:life.Chest);
        else if(rigs.TryGetValue(p,out var remote)) remote.Pose(p,false,remote.Remote());
    }
    internal static void Restore()
    {
        foreach(var rig in rigs.Values)
            foreach(var bone in rig.bones) bone.Restore();
    }
    internal static void Clear()
    {
        Restore();
        rigs.Clear();
        steamUntil=nextGas=0;
        gas=false;
    }

    internal static bool InSteam=>Time.time<steamUntil;
    static float steamUntil,nextGas;
    static bool gas;
    static readonly Collider[] triggers=new Collider[48];
    [HarmonyPatch(typeof(SteamValveHazard),"Update")]
    static class Steam
    {
        [HarmonyPostfix]
        static void Postfix(SteamValveHazard __instance,float ___currentFogSize)
        {
            var p=StartOfRound.Instance?.localPlayerController;
            if(p==null || ___currentFogSize<.1f || !__instance.valveSteamParticle.isPlaying) return;
            if(Vector3.Distance(p.playerEye.position,__instance.valveSteamParticle.transform.position)<___currentFogSize)
                steamUntil=Time.time+.2f;
        }
    }
    internal static bool Irritant(PlayerControllerB p)
    {
        if(Time.time>=nextGas)
        {
            nextGas=Time.time+.3f;
            gas=false;
            int n=Physics.OverlapSphereNonAlloc(p.playerEye.position,.2f,triggers,~0,QueryTriggerInteraction.Collide);
            for(int i=0;i<n;i++)
            {
                var c=triggers[i];
                triggers[i]=null!;
                if(!c.isTrigger) continue;
                string name=c.name.ToLowerInvariant();
                gas|=name.Contains("toxic") || name.Contains("poison") || name.Contains("gascloud") || name.Contains("gas cloud") || name.Contains("dust") || name.Contains("sandstorm") || name.Contains("steam");
            }
        }
        return gas || Time.time<steamUntil;
    }
}

// Change the event's gain/radius only. Other effects share the movement AudioSource.
[HarmonyPatch]
internal static class QuietSteps
{
    static IEnumerable<MethodBase> TargetMethods()
    {
        foreach(string name in new[]{"PlayFootstepSound","PlayFootstepLocal","PlayFootstepServer"})
            yield return AccessTools.Method(typeof(PlayerControllerB),name);
    }
    static float Quiet(float value,PlayerControllerB player)=>value*RespiratoryRig.StepGain(player);
    [HarmonyTranspiler]
    static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions,MethodBase original)
    {
        bool sound=original.Name=="PlayFootstepSound";
        foreach(var code in instructions)
        {
            yield return code;
            if(code.opcode!=OpCodes.Ldc_R4 || !(code.operand is float value)) continue;
            if(sound ? value==.9f || value==.6f : value==17 || value==22)
            {
                yield return new CodeInstruction(OpCodes.Ldarg_0);
                yield return new CodeInstruction(OpCodes.Call,AccessTools.Method(typeof(QuietSteps),nameof(Quiet)));
            }
        }
    }
}
