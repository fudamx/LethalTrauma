using UnityEngine.Rendering;
using System;
using System.Collections.Generic;
using GameNetcodeStuff;
using UnityEngine;
using Unity.Netcode;
using Object=UnityEngine.Object;

namespace LethalTrauma;

internal sealed partial class FieldSession
{
    partial void FreshCut(Packet msg)=>Plugin.Instance?.trails.Begin(msg);
}

internal sealed partial class Trails
{
    sealed class Jet
    {
        internal PlayerControllerB player=null!;
        internal bool flowing=true;
        internal Transform? joint,part;
        internal MaskedPlayerEnemy? enemy;
        internal JointMotion? bend;
        internal Transform? hand;
        internal Vector3 end,impulse;
        internal Limb limb;
        internal float age,next,nextPart;
        internal int seed;
        internal Vector3 Stump=>joint!=null?joint.position:player==null?(enemy==null?Vector3.zero:enemy.transform.position+Vector3.up):player.transform.position+Vector3.up*(limb==Limb.Head?1.55f:(int)limb<2?.92f:1.32f);
        internal Vector3 Outlet=>part!=null?part.TransformPoint(end):Stump;
        internal float Noise()
        {
            seed=unchecked(seed*1664525+1013904223);
            return ((seed>>8)&65535)/32768f-1;
        }
    }
    struct Drop
    {
        internal Vector3 pos,velocity,origin;
        internal bool touchedGlass;
        internal float age,width;
        internal bool outside;
    }
    readonly List<Jet> jets=new();
    readonly Matrix4x4[] drops=new Matrix4x4[384];
    MaterialPropertyBlock? properties;
    bool singleDraw;
    readonly List<Drop> spray=new(384);
    Mesh? bead;

    internal static Vector3 Socket(GameObject model)
    {
        var filter=model.GetComponent<MeshFilter>();
        if(filter==null || filter.sharedMesh==null) return Vector3.up*.12f;
        var mesh=filter.sharedMesh;
        var v=mesh.vertices;
        var tris=mesh.GetTriangles(mesh.subMeshCount-1);
        // The last vertex of each cap triangle is its individual loop centre.
        var centre=mesh.bounds.center;float best=0;
        for(int i=2;i<tris.Length;i+=3)
        {
            var a=v[tris[i-2]];var b=v[tris[i-1]];var c=v[tris[i]];
            float area=Vector3.Cross(a-c,b-c).sqrMagnitude;
            if(area>best){best=area;centre=c;}
        }
        return centre;
    }
    internal void Begin(Packet p)
    {
        var player=World.Player(p.Actor);
        if(player==null) return;
        var part=TraumaWorld.Model(p.Arg);
        var j=new Jet{player=player,limb=(Limb)p.Data,part=part?.transform,
            impulse=SeverRules.Decode(p.Detail.Low).normalized,seed=p.Arg+71};
        if(part!=null) j.end=Socket(part);
        if(player.thisPlayerModel!=null)
            foreach(var bone in player.thisPlayerModel.bones)
                if(bone!=null && BoneNames.Match(bone.name,j.limb)){j.joint=bone;break;}
        jets.Add(j);
        SoundAt(j.Stump,j.limb!=Limb.Head);
    }
    void SoundAt(Vector3 pos,bool voice)
    {
        SoundBank.At("Break",pos,.8f*Plugin.InhaleGain);
        var gore=StartOfRound.Instance.bloodGoreSFX;
        if(gore!=null) AudioSource.PlayClipAtPoint(gore,pos,.72f*Plugin.InhaleGain);
        if(!voice) return;
        SoundBank.At("Pain",pos,.62f*Plugin.InhaleGain);
    }
    internal void Forget(Transform model)
    {
        foreach(var jet in jets) if(jet.part==model) jet.part=null;
    }
    void ResetSpray()
    {
        foreach(var j in jets) RemoveEnemyPart(j);
        jets.Clear();spray.Clear();
        if(bead!=null) Object.Destroy(bead);
    }
    static Transform?[] Hands(SkinnedMeshRenderer skin)
    {
        var result=new Transform?[2];
        foreach(var b in skin.bones)
        {
            if(b==null) continue;
            var key=b.name.ToLowerInvariant().Replace("mixamorig:","").Replace("_","").Replace(".","");
            if(key=="handl" || key=="lefthand") result[0]=b;
            if(key=="handr" || key=="righthand") result[1]=b;
        }
        return result;
    }
    void PalmHit(Packet packet)
    {
        var p=World.Player(packet.Actor);
        if(p==null || packet.Arg<0 || packet.Arg>1 || p.isUnderwater) return;
        if(!crew.TryGetValue(p,out var w)) crew[p]=w=new Wear();
        w.gloves[packet.Arg]=1;
        if(p.IsOwner)
        {
            if(packet.Arg==0) contact.Stain(ref contact.Left,.35f,1);
            else contact.Stain(ref contact.Right,.35f,1);
        }
    }
    void Touch(PlayerControllerB p,Wear w,Report state,bool wet,bool local)
    {
        w.hands??=Hands(p.thisPlayerModel);
        for(int k=0;k<2;k++)
        {
            if(!TraceRules.HasHand(state,k==0)){w.gloves[k]=0;continue;}
            var hand=w.hands[k];
            bool touch=false;
            if(sampling && !wet && hand!=null)
            {
                var point=hand.position;
                foreach(var j in jets)
                {
                    if(j.player==null && j.enemy==null) continue;
                    if(j.flowing && (point-j.Stump).sqrMagnitude<.0121f ||
                        j.part!=null && j.age<9 && (point-j.Outlet).sqrMagnitude<.0121f){touch=true;break;}
                }
                float fresh=touch?1:Nearby(point,.13f,true);
                w.gloves[k]=Mathf.Max(w.gloves[k],ContactBlood.Transfer(fresh));
                if(local)
                {
                    if(k==0) contact.Stain(ref contact.Left,.25f,fresh);
                    else contact.Stain(ref contact.Right,.25f,fresh);
                }
            }
            w.gloves[k]=SeverRules.Contact(w.gloves[k],touch,wet,Time.deltaTime);
        }
    }
    bool HitHand(Vector3 start,Vector3 path,FieldSession link)
    {
        float length=path.sqrMagnitude;
        if(length<.0000001f) return false;
        foreach(var pair in crew)
        {
            var wear=pair.Value;
            if(pair.Key==null || wear.hands==null || pair.Key.isUnderwater) continue;
            for(int i=0;i<2;i++)
            {
                var hand=wear.hands[i];
                if(hand==null || !TraceRules.HasHand(wear.prior,i==0)) continue;
                var to=hand.position-start;
                if((to-path*Mathf.Clamp01(Vector3.Dot(to,path)/length)).sqrMagnitude>.0056f) continue;
                if(wear.gloves[i]<1) link.EmitTrace(new Packet{Op=Op.Trace,Actor=pair.Key.actualClientId,Stock=8,Arg=i});
                return true;
            }
        }
        return false;
    }

    void ImpactSpot(Packet p,float spawned)
    {
        var encoded=SeverRules.Decode(p.Detail.Low);
        float coverage=Mathf.Clamp01(encoded.magnitude);
        if(coverage<.01f || p.CaseId!=Cases.NoId) return;
        var normal=encoded.normalized;

        var spot=splashes.Rent();spot.spawnTime=spawned;spot.impact=true;
        spot.packet=p;spot.kind=Print.Drop;spot.point=p.Point;spot.normal=normal;spot.anchor=null;
        spot.age=p.Peer*.01f;spot.turn=Quaternion.FromToRotation(Vector3.up,normal)*Quaternion.Euler(0,p.Arg,0);
        spot.ship=(p.Stock&1)!=0;spot.outdoors=(p.Stock&2)!=0;spot.size=(1.75f+(p.Arg%8)*.21f)*coverage;
        StackSpot(spot);
    }
    int impactPhase;
    void Strike(RaycastHit hit,FieldSession link,bool outside)
    {
        if(!TraceRules.AdmitHit(ref impactPhase)) return;
        float coverage=SolidSurface.Footprint(hit,hit.normal);
        if(coverage<=0) return;
        var deck=StartOfRound.Instance.elevatorTransform;
        bool ship=hit.transform.IsChildOf(deck);
        var normal=ship?deck.InverseTransformDirection(hit.normal):hit.normal;
        var local=ship?deck.InverseTransformPoint(hit.point):hit.point;
        link.EmitTrace(new Packet{Op=Op.Trace,Stock=4|(ship?1:0)|(outside && !ship?2:0),
            CaseId=Cases.NoId,Point=local,Arg=Time.frameCount%360,
            Detail=new Anatomy{Low=SeverRules.Encode(normal*coverage)}});
    }
    void Emit(Jet j,bool part,float pressure)
    {
        if(spray.Count>=384) return;
        var source=part?j.Outlet:j.Stump;
        var p=j.player;
        var root=j.enemy!=null?j.enemy.transform:p.transform;
        var outward=part?j.part!.TransformDirection(j.end.normalized):
            j.limb==Limb.Head?Vector3.up:(int)j.limb<2?Vector3.down:
            root.right*(j.limb==Limb.LeftArm?-1:1);
        var jitter=new Vector3(j.Noise(),j.Noise(),j.Noise());
        float speed=TraceRules.JetSpeed(pressure,part);
        var dir=(outward+jitter*(pressure>.5f?.115f:.33f)+j.impulse*(part?.38f:.18f)).normalized;
        spray.Add(new Drop{origin=source,pos=source+dir*.035f,velocity=dir*speed+Vector3.up*pressure,
            width=.023f+.009f*(1+j.Noise()),outside=j.enemy!=null?j.enemy.isOutside:!p.isInsideFactory && !p.isInHangarShipRoom});
    }
    int warm;
    void Warm(PlayerControllerB? owner)
    {
        if(warm==0)
            {paths.Warm();splashes.Warm();}
        else if(warm<=5)
        {
            if(warm==1) Shape(Print.Drop);
            if(warm==5) Shape(Print.Tear);
        }
        else if(warm==6) PrepareBead();
        else if(warm==9) BloodArt.Cap();
        else if(warm>=10 && warm<15)
        {
            if(owner==null || owner.thisPlayerModel==null) return;
            TraumaWorld.Prepare(owner,(Limb)(warm-10));
        }
        else if(warm>=15 && warm<19) Film.Prepare();
        else if(warm==19) Film.Shared();
        else if(warm>=20) return;
        warm++;
    }
    void PrepareBead()
    {
        if(bead==null)
        {
            bead=new Mesh{name="LT droplet",vertices=new[]{Vector3.up,Vector3.down,Vector3.left,Vector3.right,Vector3.forward,Vector3.back},
                triangles=new[]{0,4,3,0,3,5,0,5,2,0,2,4,1,3,4,1,5,3,1,2,5,1,4,2}};
            bead.RecalculateNormals();
        }
    }
    void Spray(FieldSession link,PlayerControllerB? owner,TraumaState body)
    {
        float dt=Mathf.Min(.1f,Time.deltaTime);
        for(int i=jets.Count-1;i>=0;i--)
        {
            var j=jets[i];
            if(j.enemy!=null)
            {
                j.age+=dt;
                if(j.enemy.isEnemyDead) {RemoveEnemyPart(j);jets.RemoveAt(i);continue;}
                if(j.part!=null && j.age>10) RemoveEnemyPart(j);
                if(j.age<4) j.bend?.Step(Vector3.zero);
                j.flowing=j.age<18;
                if(j.age>=18) {jets.RemoveAt(i);continue;}
                if(j.age<18 && j.age>=j.next)
                {
                    float pressure=TraceRules.Pressure(j.age,135);
                    Emit(j,false,pressure);
                    if(j.part!=null && j.age<7) Emit(j,true,pressure);
                    j.next=j.age+(j.age<1.8f?.021f:.23f+.028f*j.age);
                }
                continue;
            }
            if(j.player==null){RemoveEnemyPart(j);jets.RemoveAt(i);continue;}
            var state=j.player==owner?body.State():link.Read(j.player.actualClientId);
            bool active=(state&Report.Blood)!=0 && (state&TraumaState.Flag(j.limb))!=0;
            j.flowing=active || j.age<.15f;
            if(!active && j.age>10){jets.RemoveAt(i);continue;}
            j.age+=dt;
            int m=j.player==owner?body.Monitor:link.Reading(j.player.actualClientId);
            float pulse=TraceRules.Pressure(j.age,m&255);
            if(!active && j.age>=.15f) j.next=j.age;
            if(!j.player.isUnderwater && (active || j.age<.15f || j.limb==Limb.Head && j.age<2.8f))
            {
                while(j.age>=j.next)
                {
                    Emit(j,false,pulse);
                    j.next+=j.age<1.8f?1/(78+110*pulse):.32f;
                }
            }
            else j.next=j.age;
            if(j.part!=null && j.age<9)
                while(j.age>=j.nextPart)
                {
                    Emit(j,true,pulse);
                    j.nextPart+=j.age<1.8f?1/(35+50*pulse):.53f;
                }
        }
        if(spray.Count==0) return;
        var eye=owner!=null && !owner.isPlayerDead && !owner.isUnderwater && owner.gameplayCamera!=null?
            owner.gameplayCamera.transform:null;
        var headPoint=eye!=null?HeadPoint(owner!,body.Life.Down):Vector3.zero;
        PrepareBead();
        var mat=World.Surface(0x4B0608);
        int count=0;
        for(int i=spray.Count-1;i>=0;i--)
        {
            var d=spray[i];d.age+=dt;
            d.velocity+=Physics.gravity*dt;
            var path=d.velocity*dt;
            bool hit=SolidSurface.Cast(d.pos,path.normalized,out var contact,path.magnitude,true);
            if(link.HostTraces && HitHand(d.pos,hit?contact.point-d.pos:path,link)){spray[i]=spray[spray.Count-1];spray.RemoveAt(spray.Count-1);continue;}
            if(!d.touchedGlass && eye!=null)
            {
                var segment=hit?contact.point-d.pos:path;
                var to=headPoint-d.pos;
                float approach=Vector3.Dot(to,segment);
                var miss=to-segment*Mathf.Clamp01(approach/Mathf.Max(1e-8f,segment.sqrMagnitude));
                var incoming=(headPoint-d.origin).normalized;
                if(ContactBlood.Hit(miss.sqrMagnitude,Vector3.Dot(eye.forward,incoming),approach))
                {
                    d.touchedGlass=true;
                    this.contact.Stain(ref this.contact.Visor,.22f,1);
                    splash=new Vector2(-Vector3.Dot(incoming,eye.right),-Vector3.Dot(incoming,eye.up))*.18f;
                }
            }
            if(hit || d.age>1.8f)
            {
                if(hit && link.HostTraces) Strike(contact,link,d.outside);
                spray[i]=spray[spray.Count-1];spray.RemoveAt(spray.Count-1);continue;
            }
            d.pos+=path;spray[i]=d;
            if(scale>0 && mat!=null)
            {
                var tail=d.velocity*Mathf.Min(.048f,d.age);
                float radius=d.width*scale;
                drops[count++]=Matrix4x4.TRS(d.pos-tail*.5f,Quaternion.FromToRotation(Vector3.up,d.velocity),
                    new Vector3(radius,radius+tail.magnitude*.5f,radius));
            }
        }
        if(count==0 || mat==null) return;
        if(!singleDraw && SystemInfo.supportsInstancing)
        {
            try
            {
                if(!mat.enableInstancing) mat.enableInstancing=true;
                properties??=new MaterialPropertyBlock();
                Graphics.DrawMeshInstanced(bead,0,mat,drops,count,properties,ShadowCastingMode.Off,
                    false,0,null,LightProbeUsage.Off,null);
                return;
            }
            catch(System.Exception){singleDraw=true;}
        }
        for(int i=0;i<count;i++)
            Graphics.DrawMesh(bead,drops[i],mat,0,null,0,null,ShadowCastingMode.Off,false);
    }
    internal void React(Rig rig,PlayerControllerB? owner,FieldSession link)
    {
        foreach(var j in jets)
        {
            if(j.enemy!=null && j.age<1.6f && j.hand!=null && j.hand.parent!=null && j.hand.parent.parent!=null)
            {
                float amount=Mathf.Clamp01(Mathf.Min(j.age*6,(1.6f-j.age)*3));
                rig.Reach(j.hand.parent.parent,j.hand.parent,j.hand,Vector3.Lerp(j.hand.position,j.Stump,amount),
                    j.enemy.transform.right*(j.limb==Limb.LeftArm?1:-1)-Vector3.up);
                continue;
            }
            var p=j.player;
            if(j.age>1.35f || p==null || j.limb==Limb.Head || !crew.TryGetValue(p,out var w) ||
                (w.prior&(Report.Down|Report.Head|Report.Treating))!=0 || p.twoHanded) continue;
            bool left=j.limb==Limb.RightArm || j.limb==Limb.RightLeg;
            rig.Flinch(p,j.age,left?1:-1);
            if(!TraceRules.HasHand(w.prior,left)) left=!left;
            if(!TraceRules.HasHand(w.prior,left) || p.isHoldingObject && (!left || (w.prior&Report.LostRightArm)!=0)) continue;
            float t=Mathf.Clamp01(Mathf.Min(j.age*5,(1.35f-j.age)*3));
            var hand=w.hands?[left?0:1];
            if(hand!=null && hand.parent!=null && hand.parent.parent!=null)
                rig.Reach(hand.parent.parent,hand.parent,hand,Vector3.Lerp(hand.position,j.Stump,t),
                    p.transform.right*(left?-1:1)-Vector3.up);
            if(p==owner && !Native.Third) rig.Wipe(p,left,t,j.Stump);
        }
    }
}

[HarmonyLib.HarmonyPatch(typeof(MaskedPlayerEnemy),"HitEnemy")]
internal static class MaskedTrauma
{
    static void Prefix(MaskedPlayerEnemy __instance,out int __state)=>__state=__instance.enemyHP;
    static void Postfix(MaskedPlayerEnemy __instance,int __state,PlayerControllerB? __1)
    {
        if(!__instance.IsServer || __instance.isEnemyDead ||
            !SeverRules.Masked(__state,__instance.enemyHP)) return;
        var hit=__1==null?__instance.transform.forward:__instance.transform.position-__1.transform.position;
        Plugin.Instance?.MaskedHit(__instance,hit);
    }
}
public sealed partial class Plugin
{
    internal void MaskedHit(MaskedPlayerEnemy enemy,Vector3 hit)
    {
        if(field==null || !field.ScheduleDeath(enemy)) return;
        field.EmitTrace(new Packet{Op=Op.MaskedCut,Actor=enemy.NetworkObjectId,Point=hit.normalized,
            Data=(int)(Vector3.Dot(enemy.transform.right,hit)>0?Limb.LeftArm:Limb.RightArm)});
    }
}
internal sealed partial class FieldSession
{
    readonly Dictionary<ulong,(MaskedPlayerEnemy enemy,float due)> masked=new();
    readonly List<ulong> expired=new();
    internal bool ScheduleDeath(MaskedPlayerEnemy enemy)=>wire.Server && enemy.IsSpawned &&
        masked.TryAdd(enemy.NetworkObjectId,(enemy,Time.time+18f));
    partial void TickMasked()
    {
        if(!wire.Server || masked.Count==0) return;
        expired.Clear();
        foreach(var pair in masked)
        {
            var (enemy,due)=pair.Value;
            if(enemy!=null && enemy.IsSpawned && enemy.NetworkObjectId==pair.Key && !enemy.isEnemyDead)
            {
                if(Time.time<due) continue;
                enemy.KillEnemyClientRpc(false);
            }
            expired.Add(pair.Key);
        }
        foreach(var id in expired) masked.Remove(id);
    }
    partial void ReceiveMasked(Packet p)=>Plugin.Instance?.trails.Masked(p);
}
internal sealed partial class Trails
{
    internal void Masked(Packet p)
    {
        if(NetworkManager.Singleton==null ||
            !NetworkManager.Singleton.SpawnManager.SpawnedObjects.TryGetValue(p.Actor,out var net) ||
            !net.TryGetComponent<MaskedPlayerEnemy>(out var enemy) || enemy.isEnemyDead || enemy.rendererLOD0==null) return;
        foreach(var active in jets) if(active.enemy==enemy) return;
        var skin=enemy.rendererLOD0;
        var limb=(Limb)p.Data;
        var j=new Jet{enemy=enemy,limb=limb,impulse=p.Point,seed=941,hand=Hands(skin)[limb==Limb.LeftArm?1:0]};
        foreach(var b in skin.bones) if(b!=null && BoneNames.Match(b.name,limb)){j.joint=b;break;}
        if(j.joint==null) return;
        var obj=new GameObject("LT masked arm");
        if(!TraumaWorld.Extract(obj,enemy.transform,enemy.creatureAnimator,limb,skin,false))
        {Object.Destroy(obj);return;}
        j.part=obj.transform;
        j.end=Socket(obj);
        var col=obj.AddComponent<CapsuleCollider>();
        col.radius=.085f;
        col.height=.44f;
        var ball=obj.AddComponent<Rigidbody>();
        ball.mass=2;
        ball.velocity=p.Point*3+Vector3.up*.7f;
        ball.angularVelocity=enemy.transform.forward*5;
        foreach(var c in enemy.GetComponentsInChildren<Collider>()) Physics.IgnoreCollision(col,c);
        j.bend=new JointMotion(obj.GetComponent<MeshFilter>().sharedMesh,ball,col,j.end,true);
        jets.Add(j);
        SoundAt(j.Stump,true);
    }
    static void RemoveEnemyPart(Jet j)
    {
        if(j.enemy is null || j.part==null) return;
        j.bend?.End();j.bend=null;
        TraumaWorld.DisposeModel(j.part.gameObject);
        j.part=null;
    }
    internal void MaskEnemies(Rig rig)
    {
        foreach(var j in jets)
        {
            var enemy=j.enemy;
            if(enemy==null) continue;
            var lost=TraumaState.Flag(j.limb);
            if(enemy.TryGetComponent<Imitation>(out var copy)) lost|=copy.state&Report.Loss;
            void Mask(SkinnedMeshRenderer skin)
            {
                if(skin!=null && skin.enabled && skin.gameObject.activeInHierarchy)
                    rig.Mask(skin,enemy.creatureAnimator,lost);
            }
            Mask(enemy.rendererLOD0);Mask(enemy.rendererLOD1);Mask(enemy.rendererLOD2);
        }
    }
}

internal sealed partial class Rig
{
    internal void Flinch(PlayerControllerB player,float age,float side)
    {
        if(age>=.42f || player.thisPlayerModel==null) return;
        var root=player.thisPlayerModel.rootBone;
        var chest=root==null?null:root.Find("spine.001/spine.002");
        if(chest==null) return;
        Save(chest);
        float weight=Mathf.Sin(Mathf.PI*Mathf.Sqrt(age/.42f));
        chest.rotation=Quaternion.AngleAxis(weight*10,player.transform.right+side*player.transform.forward)*chest.rotation;
    }
}
