using System;
using System.Runtime.CompilerServices;
using GameNetcodeStuff;
using HarmonyLib;
using UnityEngine;

namespace LethalTrauma;

public sealed partial class Plugin
{
    bool haunted;
    float nextScan;
    internal static Report ConditionOf(PlayerControllerB p)=>StateFor(p)?.State()??Instance?.field?.Read(p.actualClientId)??Report.None;
    internal static bool NarrowSight(PlayerControllerB p)=>StateFor(p) is TraumaState b
        ? b.Life.Scuffs>0 || b.Life.Stage>=StressStage.Terrified : Instance?.field?.Narrow(p.actualClientId)==true;

    partial void Creatures(PlayerControllerB p)
    {
        Body.AdvanceThreats(Time.deltaTime);
        if(Time.time<nextScan) return;
        nextScan=Time.time+.15f;
        bool flea=false,ghost=false;
        if(RoundManager.Instance!=null)
        foreach(var enemy in RoundManager.Instance.SpawnedEnemies)
        {
            if(enemy==null || enemy.isEnemyDead) continue;
            if(enemy is CentipedeAI f && f.clingingToPlayer==p) flea=true;
            if(enemy is DressGirlAI g && g.hauntingPlayer==p && (g.staringInHaunt || g.currentBehaviourStateIndex==1)) ghost=true;
            Imitate(enemy);
        }
        Body.Life.Obstructed=flea;
        if(ghost && !haunted) Body.Life.Apparition();
        haunted=ghost;
        foreach(var other in StartOfRound.Instance.allPlayerScripts)
        {
            if(other==null) continue;
            var silk=other.GetComponent<Silk>();
            if(!other.isPlayerDead && other.isPlayerControlled && (other==p?Body.Web>0:field?.Webbed(other.actualClientId)==true))
            {
                if(silk==null) other.gameObject.AddComponent<Silk>();
            }
            else if(silk!=null) Destroy(silk);
        }
    }

    partial void Snip(PlayerControllerB p,ref bool saved)=>saved=Maul(p,Predator.Barber);

    bool Maul(PlayerControllerB p,Predator kind)
    {
        if(!Landed() || !p.AllowPlayerDeath() || p.isPlayerDead || Body.Terminal) return false;
        if(Body.StrikeGrace>0 || (kind==Predator.Dog && Body.Escape>0 && Body.Life.Holding)) return true;
        if(!Body.CanSurvive(kind) || Body.PickLoss(random.Next(2)==0,random.Next(2)==0) is not Limb limb) return false;
        Body.Survived|=kind;
        Body.StrikeGrace=5;
        if(kind==Predator.Dog) Body.Escape=10;
        mauling=true;
        try
        {
            if(p.health>9) p.DamagePlayer(p.health-9,true,true,CauseOfDeath.Mauling);
            Body.Cancel();
            Body.Life.Stagger();
            RemoveLimb(limb);
            StainDamage(60);
        }
        finally { mauling=false; }
        return true;
    }

    internal static bool Bite(PlayerControllerB p,int damage)
    {
        var mod=Instance;
        if(mod==null || mod.mauling || StateFor(p)==null || !Landed() || !p.AllowPlayerDeath()) return false;
        switch(DamageContext.Current.Source)
        {
            case "CrawlerAI": return (damage>=40 || damage>=p.health) && mod.Maul(p,Predator.Thumper);
            case "SandSpiderAI": return mod.Body.Wrap(mod.random.Next(15,26),p.health<100);
            case "CentipedeAI": return mod.Body.Life.Obstructed && !mod.Body.Life.Down;
            default: return false;
        }
    }

    internal static bool Lunge(MouthDogAI dog,int id)
    {
        var p=ActivePlayer();
        if(p==null || p.playerClientId!=(ulong)id || p.inAnimationWithEnemy!=dog || Instance?.Maul(p,Predator.Dog)!=true) return false;
        p.inAnimationWithEnemy=null;
        p.externalForceAutoFade+=(p.transform.position-dog.transform.position).normalized*18+Vector3.up*4;
        return true;
    }

    internal static bool Rescue(PlayerControllerB victim,PlayerControllerB helper)
    {
        if(helper==null || victim==helper || !FieldSession.Tool(helper) || Instance?.field is not FieldSession link ||
            !(StateFor(victim)?.Web>0 || link.Webbed(victim.actualClientId))) return false;
        if(helper==ActivePlayer()) link.Cut(victim.actualClientId);
        return true;
    }
}

internal sealed partial class FieldSession
{
    internal static bool Tool(PlayerControllerB p)=>p.currentlyHeldObjectServer is Shovel || p.currentlyHeldObjectServer?.GetType().Name=="KnifeItem";
    partial void ValidateCut(PlayerControllerB? player,ulong target,ref bool allowed)
    {
        var victim=World.Player(target);
        allowed=player!=null && victim!=null && !player.isPlayerDead && player.isPlayerControlled && !victim.isPlayerDead &&
            Tool(player) && Vector3.Distance(victim.transform.position,player.transform.position)<=4 &&
            !Physics.Linecast(player.transform.position+Vector3.up,victim.transform.position+Vector3.up,StartOfRound.Instance.collidersAndRoomMask,QueryTriggerInteraction.Ignore);
    }
}

internal sealed class Silk:MonoBehaviour
{
    GameObject? wrap;
    Material? material;
    void Start()
    {
        wrap=new GameObject("LT cocoon");
        wrap.transform.SetParent(transform,false);
        var line=wrap.AddComponent<LineRenderer>();
        line.useWorldSpace=false;
        line.widthMultiplier=.035f;
        line.positionCount=180;
        for(int i=0;i<180;i++)
        {
            float a=i*.47f;
            line.SetPosition(i,new Vector3(.43f*Mathf.Cos(a),.12f+1.24f*i/180+.09f*Mathf.Sin(2*a),.4f*Mathf.Sin(a)));
        }
        var shader=Shader.Find("HDRP/Unlit");
        if(shader!=null) line.sharedMaterial=material=new Material(shader);
    }
    void OnDestroy()
    {
        if(wrap==null) return;
        if(material!=null) Destroy(material);
        Destroy(wrap);
    }
}

[HarmonyPatch(typeof(PlayerControllerB),"DamagePlayer")]
internal static class Bites
{
    [HarmonyPriority(Priority.First)]
    static bool Prefix(PlayerControllerB __instance,int __0)=>!Plugin.Bite(__instance,__0);
}
[HarmonyPatch(typeof(PlayerControllerB),"IHittable.Hit")]
internal static class CutSilk
{
    static bool Prefix(PlayerControllerB __instance,PlayerControllerB __2,ref bool __result)
    {
        if(!Plugin.Rescue(__instance,__2)) return true;
        __result=true;
        return false;
    }
}
[HarmonyPatch(typeof(MouthDogAI),"KillPlayerServerRpc")]
internal static class DogCatch
{
    static bool Prefix(MouthDogAI __instance,int __0)=>!Plugin.Lunge(__instance,__0);
}

[HarmonyPatch(typeof(FlowermanAI),"Update")]
internal static class Stalk
{
    static void Postfix(FlowermanAI __instance)
    {
        var e=__instance;
        if(e.targetPlayer==null || e.agent==null || e.agent.speed<=0 || !Plugin.NarrowSight(e.targetPlayer)) return;
        if(e.currentBehaviourStateIndex==0 && e.agent.speed>=6) e.agent.speed=7.5f;
        if(e.currentBehaviourStateIndex==1) e.agent.speed=Mathf.Min(4,e.agent.speed);
    }
}

// Re-run vanilla selection under a scoped filter so the same path, fog and LOS rules apply.
internal static class Prey
{
    sealed class Attack { internal PlayerControllerB? player; internal float until; }
    static readonly ConditionalWeakTable<EnemyAI,Attack> attacks=new();
    [ThreadStatic] internal static EnemyAI? choosing;
    internal static void Record(EnemyAI e,PlayerControllerB p)
    {
        if(p==null) return;
        var hit=attacks.GetOrCreateValue(e);
        hit.player=p; hit.until=Time.time+8;
    }
    internal static bool Spare(EnemyAI e,PlayerControllerB p)=>p!=null &&
        TraumaState.Vulnerable(Plugin.ConditionOf(p),p.health) && (p.transform.position-e.transform.position).sqrMagnitude>2.25f &&
        !(attacks.TryGetValue(e,out var hit) && hit.player==p && hit.until>Time.time);
}

[HarmonyPatch(typeof(EnemyAI),"HitEnemyOnLocalClient")]
internal static class Provoked
{
    static void Prefix(EnemyAI __instance,PlayerControllerB __2)=>Prey.Record(__instance,__2);
}
[HarmonyPatch(typeof(EnemyAI),"HitEnemyClientRpc")]
internal static class ProvokedRemote
{
    static void Prefix(EnemyAI __instance,int __1)
    {
        var players=StartOfRound.Instance.allPlayerScripts;
        if((uint)__1<players.Length) Prey.Record(__instance,players[__1]);
    }
}
[HarmonyPatch(typeof(EnemyAI),"PlayerIsTargetable")]
internal static class PreferStanding
{
    static void Postfix(EnemyAI __instance,PlayerControllerB __0,ref bool __result)
    {
        if(__result && ReferenceEquals(Prey.choosing,__instance) && Prey.Spare(__instance,__0)) __result=false;
    }
}

[HarmonyPatch(typeof(EnemyAI),"CheckLineOfSightForPlayer")]
internal static class SightChoice
{
    static void Postfix(EnemyAI __instance,float __0,int __1,int __2,ref PlayerControllerB __result)
    {
        if(Prey.choosing!=null || !Prey.Spare(__instance,__result)) return;
        Prey.choosing=__instance;
        try { __result=__instance.CheckLineOfSightForPlayer(__0,__1,__2)??__result; }
        finally { Prey.choosing=null; }
    }
}
[HarmonyPatch(typeof(EnemyAI),"CheckLineOfSightForClosestPlayer")]
internal static class CloseChoice
{
    static void Postfix(EnemyAI __instance,float __0,int __1,int __2,ref PlayerControllerB __result)
    {
        if(Prey.choosing!=null || !Prey.Spare(__instance,__result)) return;
        Prey.choosing=__instance;
        try { __result=__instance.CheckLineOfSightForClosestPlayer(__0,__1,__2,0)??__result; }
        finally { Prey.choosing=null; }
    }
}
[HarmonyPatch(typeof(EnemyAI),"TargetClosestPlayer")]
internal static class PathChoice
{
    static void Postfix(EnemyAI __instance,bool __1,float __2,bool __3,bool __4,bool __5,bool __result)
    {
        var e=__instance;
        if(!__result || Prey.choosing!=null || !Prey.Spare(e,e.targetPlayer)) return;
        var previous=e.targetPlayer;
        float distance=e.mostOptimalDistance;
        Prey.choosing=e;
        try
        {
            if(!e.TargetClosestPlayer(0,__1,__2,__3,__4,__5))
            { e.targetPlayer=previous; e.mostOptimalDistance=distance; }
        }
        finally { Prey.choosing=null; }
    }
}
