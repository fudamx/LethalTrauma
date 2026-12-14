using System;
namespace LethalTrauma;

internal readonly struct DamageContext
{
    [ThreadStatic] internal static DamageContext Current;
    private readonly string? source;
    internal string Source=>source??"";
    internal readonly Limb? Zone;
    internal readonly UnityEngine.Vector3 Direction;
    private readonly Site? site;
    internal Site Location=>site??Site.None;
    internal DamageContext(string source,Limb? zone=null,Site? location=null,UnityEngine.Vector3 direction=default){Direction=direction;this.source=source;Zone=zone;site=location;}
}

internal static class InjuryRules
{
    internal static Limb? Pick(TraumaState body,CauseOfDeath cause,DamageContext hit,int loss,int threshold,Random rng)
    {
        if(loss<=0 || body.Terminal) return null;
        bool? legs=null;
        int minimum=threshold;
        switch(hit.Source)
        {
            case "Blade": case "Shot":
                return hit.Zone is Limb zone && zone!=Limb.Head && body.Lost(zone)==0 ? zone:null;
            case "CaveDwellerAI": case "ForestGiantAI": case "Blunt": case "RedLocustBees": case "ButlerBeesEnemyAI":
            case "CentipedeAI": case "PufferAI": case "HauntedMaskItem":
            case "DressGirlAI": case "SandWormAI": case "SpringManAI":
            case "StunGrenadeItem": case "OutOfBoundsTrigger": case "LassoManAI":
                return null;
            case "BaboonBirdAI": case "HoarderBugAI": legs=false; minimum+=10;break;
            case "ButlerEnemyAI": case "BushWolfEnemy": case "PumaAI":
                legs=false;minimum-=15;break;
            case "CadaverBloomAI": case "GiantKiwiAI": legs=false;break;
            case "ClaySurgeonAI": minimum=1;break;
            case "SandSpiderAI": case "CrawlerAI": legs=true;minimum-=10;break;
            case "BlobAI": legs=true;minimum+=10;break;
            case "NutcrackerEnemyAI": case "RadMechAI": case "VehicleCollisionTrigger":
                legs=true;break;
            case "SpikeRoofTrap": legs=false;break;
            case "ElevatorAnimationEvents": case "VehicleController": case "Landmine": case "Turret": break;
            default:
                if(cause!=CauseOfDeath.Snipping && cause!=CauseOfDeath.Fan &&
                   cause!=CauseOfDeath.Blast && cause!=CauseOfDeath.Crushing &&
                   cause!=CauseOfDeath.Mauling && cause!=CauseOfDeath.Stabbing) return null;
                break;
        }
        if(loss<Math.Max(1,minimum)) return null;
        return body.PickLoss(legs??(rng.Next(2)==0),rng.Next(2)==0);
    }
}
