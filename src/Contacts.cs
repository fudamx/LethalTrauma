using System.Collections.Generic;
using System.Reflection;
using GameNetcodeStuff;
using HarmonyLib;
using UnityEngine;
using Object=UnityEngine.Object;

namespace LethalTrauma;

[HarmonyPatch]
internal static class Contacts
{
    static IEnumerable<MethodBase> TargetMethods()
    {
        var asm=typeof(PlayerControllerB).Assembly;
        foreach(var name in new[]{"BaboonBirdAI","BushWolfEnemy","ButlerBeesEnemyAI","ButlerEnemyAI","CadaverBloomAI",
            "ClaySurgeonAI","LassoManAI","PufferAI","PumaAI","SandSpiderAI","BlobAI","CrawlerAI","RedLocustBees",
            "DressGirlAI","HoarderBugAI","SpringManAI"})
        {
            var method=asm.GetType(name)?.GetMethod("OnCollideWithPlayer",BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.DeclaredOnly);
            if(method!=null) yield return method;
        }
        foreach(string pair in new[]{"CentipedeAI.DamagePlayerOnIntervals","GiantKiwiAI.AnimationEventB","CadaverBloomAI.BurstForth",
            "NutcrackerEnemyAI.LegKickPlayer","RadMechAI.Stomp","SandWormAI.EatPlayer","Landmine.SpawnExplosion",
            "CaveDwellerAI.KillPlayerAnimationClientRpc","HauntedMaskItem.FinishAttaching","OutOfBoundsTrigger.OnTriggerEnter",
            "RedLocustBees.BeeKillPlayerOnLocalClient","ForestGiantAI.AnimationEventA","ElevatorAnimationEvents.ElevatorFullyRunning",
            "Turret.Update","SpikeRoofTrap.OnTriggerStay","StunGrenadeItem.StunExplosion","VehicleCollisionTrigger.OnTriggerEnter",
            "VehicleController.DamagePlayerInVehicle","VehicleController.DestroyCar","ShotgunItem.ShootGun"})
        {
            var elements=pair.Split('.');
            var type=asm.GetType(elements[0]);
            if(type==null) continue;
            foreach(var method in AccessTools.GetDeclaredMethods(type))
                if(method.Name==elements[1] && method.GetMethodBody()!=null) yield return method;
        }
        yield return AccessTools.Method(typeof(PlayerControllerB),"DamagePlayerFromOtherClientClientRpc");
    }

    private static void Prefix(MethodBase __originalMethod,object[] __args,out DamageContext __state)
    {
        __state=DamageContext.Current;
        var source=__originalMethod.DeclaringType!.Name;
        DamageContext.Current=new DamageContext(source);
        if(source!="ShotgunItem" && source!="PlayerControllerB") return;
        try
        {
            var victim=GameNetworkManager.Instance?.localPlayerController;
            if(victim==null || victim.isPlayerDead) return;
            if(source=="ShotgunItem")
            {
                SetHit(Region("Shot",victim,(Vector3)__args[0],(Vector3)__args[1]),(Vector3)__args[1]);
                return;
            }
            DamageContext.Current=new DamageContext("Blunt");
            int id=(int)__args[2];
            var round=StartOfRound.Instance;
            if(round==null) return;
            var players=round.allPlayerScripts;
            if(players==null || id<0 || id>=players.Length) return;
            var actor=players[id];
            if(actor==null || actor==victim || actor.currentlyHeldObjectServer==null ||
                actor.currentlyHeldObjectServer.GetType().Name!="KnifeItem") return;
            if(actor.playerEye==null && actor.gameplayCamera==null) return;
            Vector3 eye=actor.playerEye!=null?actor.playerEye.position:actor.gameplayCamera.transform.position;
            SetHit(Region("Blade",victim,eye,(Vector3)__args[1]),(Vector3)__args[1]);
        }
        catch(System.Exception ex){Debug.LogWarning("[LT contact] "+ex.Message);}
    }
    static void SetHit(DamageContext c,Vector3 direction)=>DamageContext.Current=new DamageContext(c.Source,c.Zone,c.Location,direction);
    private static void Finalizer(DamageContext __state)=>DamageContext.Current=__state;

    // Intersect the actual animated suit. A closer torso triangle occludes a limb behind it.
    internal static DamageContext Region(string source,PlayerControllerB p,Vector3 origin,Vector3 direction)
    {
        var skin=p.thisPlayerModel;
        if(skin==null || skin.sharedMesh==null || direction.sqrMagnitude<.00001f) return new DamageContext(source);
        var mesh=new Mesh();
        try
        {
            Rig.Bake(skin,mesh);
            var vertices=mesh.vertices;
            var labels=Rig.Classify(skin,p.playerBodyAnimator,vertices);
            var indices=mesh.triangles;
            var matrix=skin.transform.worldToLocalMatrix;
            var start=matrix.MultiplyPoint3x4(origin);
            var dir=matrix.MultiplyVector(direction.normalized);
            float nearest=float.MaxValue;
            int vertex=-1;
            for(int j=0;j<indices.Length;j+=3)
            {
                int i=indices[j],k=indices[j+1],l=indices[j+2];
                var a=vertices[i]; var u=vertices[k]-a; var v=vertices[l]-a;
                var h=Vector3.Cross(dir,v);
                float det=Vector3.Dot(u,h);
                if(Mathf.Abs(det)<1e-10f) continue;
                var ray=start-a;
                float b=Vector3.Dot(ray,h)/det;
                if(b<0 || b>1) continue;
                var q=Vector3.Cross(ray,u);
                float c=Vector3.Dot(dir,q)/det;
                if(c<0 || b+c>1) continue;
                float distance=Vector3.Dot(v,q)/det;
                if(distance<=0 || distance>=nearest) continue;
                nearest=distance;
                vertex=b>1-b-c && b>=c?k:c>1-b-c?l:i;
            }
            if(vertex<0) return new DamageContext(source);
            var hit=labels[vertex];
            var point=p.transform.InverseTransformPoint(skin.transform.TransformPoint(vertices[vertex]));
            string name="";
            if(skin.sharedMesh.isReadable)
            {
                var weights=skin.sharedMesh.boneWeights;
                var bones=skin.bones;
                if(vertex<weights.Length && weights[vertex].boneIndex0<bones.Length)
                    name=bones[weights[vertex].boneIndex0]?.name.ToLowerInvariant()??"";
            }
            for(int j=0;j<4;j++) if(TraumaState.Flag((Limb)j)==hit)
            {
                int segment=name.Contains("foot") || name.Contains("toe") || name.Contains("hand") || name.Contains("finger")?2:
                    name.Contains("shin") || name.Contains("lower") || name.Contains("forearm")?1:0;
                return new DamageContext(source,(Limb)j,Anatomy.Part((Limb)j,segment));
            }
            if(hit==Report.Head)
                return new DamageContext(source,Limb.Head,Mathf.Abs(point.x)>.12f?Site.Ear:point.z>.07f?Site.Eye:Site.Head);
            var site=name.Contains("neck") || name=="spine.004"?Site.Neck:
                name=="spine.001"?Site.Abdomen:name=="spine" || name.Contains("hips")?Site.Pelvis:
                name.StartsWith("spine.")?Site.Chest:point.y<.96f?Site.Pelvis:point.y<1.17f?Site.Abdomen:Site.Chest;
            return new DamageContext(source,null,site);
        }
        finally { Object.Destroy(mesh); }
    }
}
