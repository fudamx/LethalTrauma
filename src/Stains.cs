using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using GameNetcodeStuff;
using UnityEngine;
using Unity.Netcode;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

namespace LethalTrauma;

internal sealed partial class FieldSession
{
    partial void ReplayTraces(ulong id)
    {
        if(Plugin.Instance!=null) foreach(var trace in Plugin.Instance.trails.Recent()) Reply(id,trace);
    }
    partial void ReceiveTrace(Packet p)=>Plugin.Instance?.trails.Receive(p);
}

public sealed partial class Plugin
{
    internal readonly Trails trails=new();
    ConfigEntry<Key> wipeKey=null!;
    partial void SetupStains()
    {
        wipeKey=Config.Bind("Controls","WipeVisor",Key.H,"Hold to wipe the visor with a free hand.");
        trails.scale=Config.Bind("Comfort","BloodIntensity",1f,new ConfigDescription("Local stains and fabric damage. Zero hides them.",new AcceptableValueRange<float>(0,1))).Value;
        trails.scent=Config.Bind("Trauma","BloodScent",true,"Host allows idle Thumpers to investigate fresh blood.").Value;
    }
    partial void ClearStains()=>trails.Clear();
    partial void ReleaseStainAtlas()=>Trails.ReleaseAtlas();
    partial void UpdateStains(PlayerControllerB? player,FieldSession session)
    {
        bool wipe=player!=null && !Busy(player) && !grid.Open && !Body.Occupied && !Body.Carried &&
            KeyDown(Keyboard.current,wipeKey.Value,true) && TraceRules.CanWipe(Body.State(),player.isHoldingObject) &&
            !player.twoHanded && !player.isClimbingLadder && !player.inSpecialInteractAnimation;
        trails.Tick(player,Body,session,wipe);
        trails.React(rig,player,session);
        if(player!=null && trails.wiping>0 && !Native.Third)
            rig.Wipe(player,player.isHoldingObject || Body.Lost(Limb.RightArm)!=0,trails.wiping);
    }
}

internal sealed partial class Trails
{
    internal float scale=1,glass,wiping;
    internal bool LocalWear(PlayerControllerB player,out Anatomy damage,out float soil)
    {
        damage=default;soil=0;
        if(scale==0 || !crew.TryGetValue(player,out var w)) return false;
        damage=w.damage;soil=w.soil;
        return damage.Any || soil>0;
    }
    internal bool scent;
    sealed class Wear
    {
        internal Vector3 last,stamp;
        internal bool tracking,aboard;
        internal float next,distance,soil;
        internal readonly float[] gloves=new float[2];
        internal Transform?[]? hands;
        internal bool left,started;
        internal int steps;
        internal Report prior;
        internal Anatomy damage;
        internal readonly SuitMarks marks=new();
    }
    sealed class Spot
    {
        internal Packet packet;
        internal Print kind;
        internal Vector3 point,normal;
        internal Quaternion turn;
        internal float age,size;
        internal int layer,style;
        internal bool impact;
        internal bool ship,outdoors;
        internal Transform? anchor;
        internal Vector3 World(Transform deck)=>anchor!=null?anchor.TransformPoint(point):ship?deck.TransformPoint(point):point;
    }
    // Allocate depth only among neighbours on the same physical surface.
    static bool Overlap(Spot s,Spot other)
    {
        if(s.anchor!=other.anchor || s.ship!=other.ship || Vector3.Dot(s.normal,other.normal)<.97f) return false;
        var diff=s.point-other.point;
        float radius=.092f*(s.size+other.size);
        return diff.sqrMagnitude<=radius*radius && Mathf.Abs(Vector3.Dot(diff,s.normal))<=.012f;
    }
    void StackSpot(Spot s,bool vary=true)
    {
        if(vary) Vary(s);
        var pool=s.impact?splashes:paths;
        var marks=pool.active;
        int occupied=0,nearest=-1;
        float best=float.MaxValue;
        for(int i=marks.Count-2;i>=0;i--)
        {
            var other=marks[i];
            if(!Overlap(s,other)) continue;
            occupied|=1<<other.layer;
            float range=(other.point-s.point).sqrMagnitude;
            if(range<best){best=range;nearest=i;}
        }
        s.layer=TraceRules.NextDepth(occupied);
        if(s.layer>=0) return;
        // Saturated patch: refresh the closest existing mark of this stream.
        // Never retire neighbours just to open up a depth slot.
        var existing=marks[nearest];
        existing.age=Mathf.Min(existing.age,s.age);
        marks.RemoveAt(nearest);marks.Insert(marks.Count-1,existing);
        s.anchor=null;
        pool.Return(marks.Count-1);
    }
    readonly MarkPool<Spot> paths=new(TraceRules.TrailLimit),splashes=new(TraceRules.SprayLimit);
    int MarkCount=>paths.active.Count+splashes.active.Count;
    Spot Mark(int i)=>i<paths.active.Count?paths.active[i]:splashes.active[i-paths.active.Count];
    void Recycle(int i)
    {
        var pool=i<paths.active.Count?paths:splashes;
        if(pool==splashes) i-=paths.active.Count;
        pool.active[i].anchor=null;
        pool.Return(i);
    }
    readonly Dictionary<PlayerControllerB,Wear> crew=new();
    readonly List<PlayerControllerB> gone=new();
    readonly Dictionary<Print,Mesh> shapes=new();

    float nextScan,nextScent;
    bool leaving;
    internal void Clear()
    {
        ResetSpray();impactPhase=0;
        foreach(var shape in shapes.Values) Object.Destroy(shape);
        shapes.Clear();while(MarkCount>0) Recycle(MarkCount-1);warm=0;crew.Clear();gone.Clear();
        glass=wiping=nextScan=nextScent=0;
    }

    // One procedural mesh per print type, shared by every player.
    internal Mesh Shape(Print type)
    {
        if(shapes.TryGetValue(type,out var mesh)) return mesh;
        var vertices=new List<Vector3>();var indices=new List<int>();
        void Oval(float x,float z,float w,float h,float noise=0)
        {
            int start=vertices.Count;
            vertices.Add(new Vector3(x,0,z));
            for(int i=0;i<16;i++)
            {
                float a=i*Mathf.PI/8, r=1+noise*Mathf.Sin(7*a+.7f);
                vertices.Add(new Vector3(x+w*r*Mathf.Sin(a),0,z+h*r*Mathf.Cos(a)));
                indices.Add(start);indices.Add(start+1+i);indices.Add(start+1+(i+1)%16);
            }
        }
        switch(type)
        {
            case Print.Palm:
                Oval(0,-.024f,.046f,.049f,.12f);
                for(int i=0;i<4;i++) Oval((i-1.5f)*.023f,.048f,.0095f,.045f-.006f*Math.Abs(i-1),.1f);
                Oval(.052f,.004f,.013f,.028f);break;
            case Print.Boot:
                Oval(0,-.073f,.044f,.04f,.08f);
                for(int i=0;i<5;i++) Oval(0,.01f+i*.022f,.049f-.002f*i,.009f,.12f);
                break;
            case Print.Tear:
                // Raised, uneven cloth lips on either side of the slit.
                for(int i=0;i<=10;i++)
                {
                    float z=(i-5)*.009f,x=.004f*Mathf.Sin(i*2.7f);
                    float width=.002f+.011f*Mathf.Sin(i*Mathf.PI/10);
                    vertices.Add(new Vector3(x-width,.003f*(i%2),z));
                    vertices.Add(new Vector3(x,-.001f,z));
                    vertices.Add(new Vector3(x+width,.003f*((i+1)%2),z));
                    if(i==0) continue;
                    for(int j=0;j<2;j++)
                    {
                        int a=(i-1)*3+j;
                        indices.AddRange(new[]{a,a+3,a+1,a+1,a+3,a+4});
                    }
                }
                break;
            default:
                Oval(0,0,.048f,.055f,.26f);
                for(int i=0;i<7;i++) Oval(.069f*Mathf.Cos(i*4),.072f*Mathf.Sin(i*4),.004f+i*.0008f,.006f);
                break;
        }
        mesh=new Mesh {name="LT "+type};
        mesh.SetVertices(vertices);mesh.SetTriangles(indices,0);mesh.RecalculateNormals();
        if(type==Print.Palm || type==Print.Boot)
        {
            var uv=new Vector2[vertices.Count];
            for(int i=0;i<uv.Length;i++) uv[i]=new Vector2(.125f+vertices[i].x*.34f,.125f+vertices[i].z*.34f);
            mesh.uv=uv;mesh.RecalculateTangents();
        }
        return shapes[type]=mesh;
    }
    internal void Draw(Print type,Vector3 position,Quaternion rotation,float size,int tint,int layer=0,Camera? camera=null,int stage=-1,int style=-1)
    {
        if(scale<=0 || size<=0) return;
        var material=stage<0?World.Surface(tint):Film.Shared();
        if(material!=null) Graphics.DrawMesh(style>=0?Film.TileMesh(style*4+stage):Shape(type),Matrix4x4.TRS(position,rotation,Vector3.one*(size*Mathf.Sqrt(scale))),
            material,layer,camera,0,null,ShadowCastingMode.Off,false);
    }
    // Submit repeated puddle meshes in batches. Footprints and gloves keep their own materials.
    sealed class Batch
    {
        internal readonly Matrix4x4[] poses=new Matrix4x4[256];
        internal int count;
    }
    readonly Batch?[] batches=new Batch?[16];
    void Flush(int index)
    {
        var batch=batches[index];
        if(batch==null || batch.count==0) return;
        var mat=Film.Shared();
        if(mat!=null) Graphics.DrawMeshInstanced(Film.TileMesh(index),0,mat,batch.poses,batch.count,
            null,ShadowCastingMode.Off,false,0,null,LightProbeUsage.Off);
        batch.count=0;
    }
    internal IEnumerable<Packet> Recent()
    {
        foreach(var pool in new[]{paths,splashes})
        for(int i=Math.Max(0,pool.active.Count-48);i<pool.active.Count;i++)
        {
            var packet=pool.active[i].packet;
            packet.Peer=(ulong)(pool.active[i].age*100);
            yield return packet;
        }
    }
    internal void Receive(Packet p)
    {
        if(p.Stock==8){PalmHit(p);return;}
        if(p.Data<0 || p.Data>(int)Print.Boot || StartOfRound.Instance==null) return;
        var deck=StartOfRound.Instance.elevatorTransform;
        bool ship=(p.Stock&1)!=0;
        if((p.Stock&4)!=0){ImpactSpot(p);return;}
        var at=ship?deck.TransformPoint(p.Point):p.Point;
        if(!SolidSurface.Cast(at+Vector3.up*.4f,Vector3.down,out var hit,1.15f,true)) return;
        float coverage=SolidSurface.Footprint(hit,Vector3.up);
        if(coverage<=0) return;

        if(p.Data==(int)Print.Pool)
        {
            // Enlarge the last trail mark in place. Particle impacts have their
            // own collision packets and must never become a player's puddle.
            var spots=paths.active;
            for(int i=spots.Count-1;i>=0;i--)
            {
                var old=spots[i];
                if(old.packet.Actor!=p.Actor || (old.packet.Stock&4)!=0 || old.ship!=ship ||
                    (old.kind!=Print.Drop && old.kind!=Print.Pool)) continue;
                if((old.packet.Point-p.Point).sqrMagnitude>.0001f) break;
                old.kind=Print.Pool;old.packet=p;old.age=p.Peer*.01f;
                old.size=Mathf.Min(5.8f*coverage,old.size+.82f);
                old.style=TraceRules.Style(TraceRules.Seed(p.Point.x,p.Point.y,p.Point.z,p.Arg),false);
                spots.RemoveAt(i);spots.Add(old);StackSpot(old,false);
                return;
            }
        }
        var normal=ship?deck.InverseTransformDirection(hit.normal):hit.normal;
        var spot=paths.Rent();spot.impact=false;
        spot.packet=p;spot.age=p.Peer*.01f;spot.point=ship?deck.InverseTransformPoint(hit.point):hit.point;
        spot.normal=normal;spot.ship=ship;spot.outdoors=(p.Stock&2)!=0;spot.kind=(Print)p.Data;
        spot.turn=Quaternion.FromToRotation(Vector3.up,normal)*Quaternion.Euler(0,p.Arg,0);
        spot.size=coverage*(spot.kind==Print.Pool?5.8f:spot.kind==Print.Drop?3.95f:1);
        StackSpot(spot);
    }
    static void PrintAt(PlayerControllerB p,FieldSession link,Print type,Vector3 offset,Vector3? heading=null)
    {
        var deck=StartOfRound.Instance.elevatorTransform;
        bool ship=p.isInHangarShipRoom || p.isInElevator;
        var pos=p.transform.position+offset;
        var forward=heading??(ship?deck.InverseTransformDirection(p.transform.forward):p.transform.forward);
        link.EmitTrace(new Packet {Op=Op.Trace,Actor=p.actualClientId,Point=ship?deck.InverseTransformPoint(pos):pos,
            Data=(int)type,Stock=ship?1:p.isInsideFactory?0:2,Arg=Mathf.RoundToInt(Mathf.Atan2(forward.x,forward.z)*Mathf.Rad2Deg)});
    }
    void Sense(Transform deck)
    {
        if(!scent || MarkCount==0 || Time.time<nextScent) return;
        nextScent=Time.time+4;
        var enemies=RoundManager.Instance?.SpawnedEnemies;
        if(enemies==null) return;
        foreach(var enemy in enemies)
        {
            if(enemy is not CrawlerAI || enemy.isEnemyDead || !enemy.IsOwner || enemy.currentBehaviourStateIndex!=0 ||
                enemy.agent==null || !enemy.agent.isOnNavMesh) continue;
            for(int i=MarkCount-1;i>=0;i--)
            {
                var s=Mark(i);
                if(s.ship || s.outdoors!=enemy.isOutside || !TraceRules.Fresh(s.age,s.kind)) continue;
                var point=s.World(deck);
                if((point-enemy.transform.position).sqrMagnitude>64) continue;
                if(enemy.SetDestinationToPosition(point,true)) break;
            }
        }
    }
    void Track(PlayerControllerB p,Wear w,Report state,FieldSession link,bool wet,bool rain,bool local)
    {
        var deck=StartOfRound.Instance.elevatorTransform;
        var pos=p.isInElevator || p.isInHangarShipRoom?deck.InverseTransformPoint(p.transform.position):p.transform.position;
        float d=w.started?Vector3.Distance(w.last,pos):0;
        w.started=true;w.last=pos;
        if(d>2){w.distance=0;d=0;}
        bool bleed=(state&Report.Blood)!=0;
        bool crawl=TraceRules.Crawl(state);
        if(bleed && ((w.prior&Report.Blood)==0 || (state&~w.prior&Report.Loss)!=0))
        {
            w.soil=Mathf.Max(w.soil,.5f);
            if((state&Report.LostLegs)!=0) w.damage.Record(Site.Pelvis,Lesion.Fracture);
            if((state&Report.LostArms)!=0) w.damage.Record(Site.Chest,Lesion.Fracture);
            if(local) glass=Mathf.Min(1,glass+((state&Report.Heavy)!=0?.8f:.35f));
        }
        w.prior=state;
        float dt=Time.deltaTime;
        w.soil=TraceRules.Soil(w.soil,dt,wet,bleed,rain);
        Touch(p,w,state,wet,deck);
        if(wet || !bleed) w.tracking=false;
        if(wet){w.steps=0;if(local) glass=Mathf.Max(0,glass-dt*.6f);return;}
        if(!link.HostTraces) return;
        bool carried=link.Passenger(p.actualClientId,out _);
        if(bleed)
        {
            bool aboard=p.isInElevator || p.isInHangarShipRoom;
            var delta=pos-w.stamp;
            delta.y=0;
            float length=delta.magnitude;
            if(!w.tracking || aboard!=w.aboard || length>=2)
            {
                w.tracking=true;w.aboard=aboard;w.stamp=pos;
                PrintAt(p,link,Print.Drop,Vector3.zero);
                w.next=Time.time+.45f;
            }
            else if(length>=TraceRules.Step)
            {
                var step=delta.normalized*TraceRules.Step;
                int samples=TraceRules.Samples(length);
                for(int n=0;n<samples;n++)
                {
                    w.stamp+=step;
                    w.stamp.y=pos.y;
                    PrintAt(p,link,Print.Drop,aboard?deck.TransformPoint(w.stamp)-p.transform.position:w.stamp-pos,step);
                }
                w.next=Time.time+.45f;
            }
            else if(Time.time>=w.next)
            {
                PrintAt(p,link,Print.Pool,aboard?deck.TransformPoint(w.stamp)-p.transform.position:w.stamp-pos);
                w.next=Time.time+2f;
            }
        }
        if(carried || (state&(Report.Down|Report.Head))!=0 || !p.isInHangarShipRoom && p.thisController!=null && p.IsOwner && !p.thisController.isGrounded) return;
        w.distance+=d;
        if(w.distance<(crawl?.36f:.55f)) return;
        w.distance=0;w.left=!w.left;
        for(int i=MarkCount-1;i>=0;i--)
        {
            var s=Mark(i);
            if(!TraceRules.Fresh(s.age,s.kind) || (p.transform.position-s.World(deck)).sqrMagnitude>.16f) continue;
            if(!crawl) w.steps=4;
            break;
        }
        if(crawl && (state&Report.LostArms)!=Report.LostArms)
        {
            if(!TraceRules.HasHand(state,w.left)) w.left=!w.left;
            int side=w.left?0:1;
            var hand=w.hands?[side];
            if(w.gloves[side]>.12f && hand!=null && hand.position.y-p.transform.position.y<.22f)
            {
                PrintAt(p,link,Print.Palm,hand.position-p.transform.position);
                w.gloves[side]=Mathf.Max(0,w.gloves[side]-.13f);
            }
        }
        else if(!crawl && w.steps>0)
        {
            w.steps--;
            PrintAt(p,link,Print.Boot,p.transform.right*(w.left?-.105f:.105f));
        }
    }
    internal void Tick(PlayerControllerB? owner,TraumaState body,FieldSession link,bool wipe)
    {
        var round=StartOfRound.Instance;
        if(round==null) return;
        if(round.shipIsLeaving)
        {
            if(!leaving) Clear();
            leaving=true;return;
        }
        leaving=false;
        var deck=round.elevatorTransform;
        if(deck==null || round.allPlayerScripts==null) return;
        Warm(owner);
        bool rain=round.currentLevel?.currentWeather is LevelWeatherType.Rainy or LevelWeatherType.Stormy;
        for(int i=MarkCount-1;i>=0;i--)
        {
            var s=Mark(i);
            s.age=TraceRules.Age(s.age,Time.deltaTime,s.outdoors,rain);
            if(s.age>=TraceRules.Lifetime){Recycle(i);continue;}
            if(s.anchor is not null && s.anchor==null){Recycle(i);continue;}
            var center=s.World(deck);
            if(owner!=null && owner.gameplayCamera!=null && (center-owner.gameplayCamera.transform.position).sqrMagnitude>TraceRules.DrawDistance*TraceRules.DrawDistance) continue;
            var rot=s.anchor!=null?s.anchor.rotation*s.turn:s.ship?deck.rotation*s.turn:s.turn;
            if(scale<=0) continue;
            var at=center+rot*Vector3.up*TraceRules.Depth(s.layer,s.impact);
            float size=s.size*TraceRules.Fade(s.age);
            int stage=TraceRules.Dry(s.age);
            if(s.style<0 || !SystemInfo.supportsInstancing)
                Draw(s.kind,at,rot,size,0,stage:stage,style:s.style);
            else
            {
                int key=s.style*4+stage;
                var batch=batches[key]??=new Batch();
                batch.poses[batch.count++]=Matrix4x4.TRS(at,rot,Vector3.one*(size*Mathf.Sqrt(scale)));
                if(batch.count==batch.poses.Length) Flush(key);
            }
        }
        for(int i=0;i<batches.Length;i++) Flush(i);
        Spray(link,owner,body);
        if(link.HostTraces) Sense(deck);
        if(Time.time>=nextScan)
        {
            nextScan=Time.time+1;
            foreach(var pair in crew) if(pair.Key==null || pair.Key.isPlayerDead || !pair.Key.isPlayerControlled) gone.Add(pair.Key!);
            foreach(var old in gone) crew.Remove(old);
            gone.Clear();
        }
        if(owner==null) glass=wiping=0;
        foreach(var p in round.allPlayerScripts)
        {
            if(p==null || p.isPlayerDead || !p.isPlayerControlled || p.thisPlayerModel==null) continue;
            bool self=p==owner;
            var state=self?body.State():link.Read(p.actualClientId);
            if((state&Report.Active)==0) continue;
            if(!crew.TryGetValue(p,out var w)) crew[p]=w=new Wear();
            var chart=self?body.Details:link.Details(p.actualClientId);
            if((state&Report.Injured)==0 && (w.prior&Report.Injured)!=0 && !chart.Any)
                w.damage=default;
            bool outside=!p.isInsideFactory && !p.isInHangarShipRoom && !p.isInElevator;
            Track(p,w,state,link,p.isUnderwater,rain && outside,self);
            if(self)
            {
                if(wipe && glass>0)
                {
                    wiping=Mathf.Min(1,wiping+Time.deltaTime*1.35f);
                    if(wiping>=1){glass=wiping=0;w.gloves[p.isHoldingObject || body.Lost(Limb.RightArm)!=0?0:1]=1;}
                }
                else wiping=0;
            }
            if(scale<=0 || (state&Report.Head)!=0) continue;
            for(int i=0;i<(int)Site.None;i++) w.damage.Record((Site)i,chart[(Site)i]);
            if((state&Report.Down)!=0) continue;
            if(!w.damage.Any && w.soil==0 && w.gloves[0]==0 && w.gloves[1]==0) continue;
            w.marks.Draw(this,p,state,w.damage,w.soil,w.gloves,self && !Native.Third && !body.Crawling);
        }
    }
}

// Capture contact points on the posed suit once, then follow their closest joint.
// The first-person sleeve rig has independent bones and may lack readable weights.
internal sealed class SuitMarks
{
    readonly struct Anchor
    {
        internal readonly Transform joint;
        readonly Vector3 pos;
        readonly Quaternion rot;
        internal Anchor(Transform bone,Vector3 point,Vector3 normal)
        {
            joint=bone;pos=bone.InverseTransformPoint(point);
            rot=Quaternion.Inverse(bone.rotation)*Quaternion.FromToRotation(Vector3.up,normal);
        }
        internal void Paint(Trails t,Print type,float size,int color,int layer,Camera? camera,float lift)
        {
            if(joint==null) return;
            var turn=joint.rotation*rot;
            t.Draw(type,joint.TransformPoint(pos)+turn*Vector3.up*lift,turn,size,color,layer,camera);
        }
    }
    readonly Anchor[] anchors=new Anchor[(int)Site.None];
    Mesh? source;
    bool sleeves;
    void Bind(PlayerControllerB player,SkinnedMeshRenderer skin,bool arms)
    {
        source=skin.sharedMesh;sleeves=arms;
        Array.Clear(anchors,0,anchors.Length);
        var bones=skin.bones;
        var mesh=new Mesh();
        try
        {
            Rig.Bake(skin,mesh);
            var vertices=mesh.vertices;
            var normals=mesh.normals;
            var segments=Rig.Classify(skin,player.playerBodyAnimator,vertices);
            var weights=source.isReadable?source.boneWeights:null;
            var best=new float[anchors.Length];
            for(int i=0;i<best.Length;i++) best[i]=float.MaxValue;
            var matrix=skin.transform.localToWorldMatrix;
            var normalMatrix=matrix.inverse.transpose;
            var basis=player.transform;
            var names=Array.ConvertAll(bones,b=>b==null?"":b.name.ToLowerInvariant());
            for(int i=0;i<vertices.Length && i<normals.Length;i++)
            {
                var point=matrix.MultiplyPoint3x4(vertices[i]);
                int k=-1;
                if(weights!=null && weights.Length==vertices.Length) k=weights[i].boneIndex0;
                else
                {
                    float min=float.MaxValue;
                    for(int j=0;j<bones.Length;j++) if(bones[j]!=null)
                    {
                        float distance=(point-bones[j].position).sqrMagnitude;
                        if(distance<min){k=j;min=distance;}
                    }
                }
                if((uint)k>=(uint)bones.Length || bones[k]==null) continue;
                var normal=normalMatrix.MultiplyVector(normals[i]).normalized;
                if(normal.sqrMagnitude<.9f) continue;
                var local=basis.InverseTransformPoint(point);
                var name=names[k];
                Site site;
                if(segments[i]==Report.Head) site=Site.Head;
                else if(segments[i]==0)
                {
                    if(arms) continue;
                    site=local.y<.95f?Site.Pelvis:local.y<1.17f?Site.Abdomen:local.y<1.47f?Site.Chest:Site.Neck;
                }
                else
                {
                    var limb=segments[i] switch {Report.LostLeftLeg=>Limb.LeftLeg,Report.LostRightLeg=>Limb.RightLeg,
                        Report.LostLeftArm=>Limb.LeftArm,_=>Limb.RightArm};
                    int part=name.Contains("hand") || name.Contains("finger") || name.Contains("foot") || name.Contains("toe")?2:
                        name.Contains("lower") || name.Contains("forearm") || name.Contains("shin")?1:0;
                    site=Anatomy.Part(limb,part);
                }
                var facing=arms && player.gameplayCamera!=null?(player.gameplayCamera.transform.position-point).normalized:basis.forward;
                float score=1-Vector3.Dot(normal,facing)+.65f*(point-bones[k].position).sqrMagnitude;
                if(score>=best[(int)site]) continue;
                best[(int)site]=score;
                anchors[(int)site]=new Anchor(bones[k],point,normal);
            }
        }
        finally { Object.Destroy(mesh); }
    }

    internal void Draw(Trails t,PlayerControllerB p,Report state,Anatomy damage,float soil,float[] gloves,bool first)
    {
        var skin=first?p.thisPlayerModelArms:p.thisPlayerModel;
        if(skin==null || skin.sharedMesh==null) return;
        if(source!=skin.sharedMesh || sleeves!=first) Bind(p,skin,first);
        var camera=first?p.gameplayCamera:null;
        int layer=first?skin.gameObject.layer:0;
        for(int i=0;i<anchors.Length;i++)
        {
            var site=(Site)i;
            if(i<12 && (state&TraumaState.Flag((Limb)(i/3)))!=0) continue;
            var lesion=damage[site];
            bool glove=site==Site.LeftHand || site==Site.RightHand;
            bool spill=site==Site.Abdomen && !damage.Any;
            if(lesion==0 && !glove && !spill) continue;
            var anchor=anchors[(int)(site switch{Site.Eye or Site.Ear=>Site.Head,Site.Lung=>Site.Chest,_=>site})];
            float stain=glove?gloves[site==Site.LeftHand?0:1]:soil;
            if(stain>.03f) anchor.Paint(t,Print.Drop,(glove?.52f:.95f)*Mathf.Sqrt(stain),BloodArt.Shade(.85f),layer,camera,.004f);
            if(lesion!=0)
            {
                anchor.Paint(t,Print.Tear,.45f+.13f*(int)lesion,0x9E7354,layer,camera,.006f);
                if(lesion>=Lesion.Fracture) anchor.Paint(t,Print.Tear,.75f,0x241815,layer,camera,.008f);
            }
        }
    }
}

internal static class SolidSurface
{
    static readonly int mask=LayerMask.GetMask("Default","Room","Terrain","Props","Colliders","Walkable","Railing","Ship","Environment","Ground");
    static readonly int receivers=LayerMask.GetMask("Default","Room","Terrain");
    // A flat stamp must have support across its footprint. Reject the narrow
    // tops of cables and rails without projecting through them onto a wall.
    internal static float Footprint(RaycastHit hit,Vector3 axis)
    {
        float amount=TraceRules.Alignment(Vector3.Dot(hit.normal,axis));
        if(amount<=0) return 0;
        var u=Vector3.Cross(axis,Mathf.Abs(axis.y)>.9f?Vector3.right:Vector3.up).normalized;
        var v=Vector3.Cross(axis,u);
        float coverage=1;
        for(int i=0;i<4;i++)
        {
            var tangent=(i<2?u:v)*(i%2==0?.082f:-.082f);
            var from=hit.point+tangent+hit.normal*(TraceRules.ProjectionDepth*.5f);
            if(!Cast(from,-hit.normal,out var edge,TraceRules.ProjectionDepth,true) ||
                Mathf.Abs(Vector3.Dot(edge.point-hit.point,hit.normal))>.028f) coverage-=.25f;
            else coverage-=.25f*(1-TraceRules.Alignment(Vector3.Dot(hit.normal,edge.normal)));
        }
        return coverage<=.5f?0:amount*coverage;
    }
    static readonly RaycastHit[] hits=new RaycastHit[24];
    internal static bool Cast(Vector3 origin,Vector3 direction,out RaycastHit hit,float distance,bool blood=false)
    {
        hit=default;
        int n=Physics.RaycastNonAlloc(origin,direction,hits,distance,blood?receivers:mask,QueryTriggerInteraction.Ignore);
        float nearest=float.MaxValue;
        for(int i=0;i<n;i++)
        {
            var h=hits[i];
            if(h.distance>=nearest) continue;
            var c=h.collider;
            if(c==null || c.isTrigger || c is CharacterController ||
                c.GetComponentInParent<PlayerControllerB>()!=null || c.GetComponentInParent<EnemyAI>()!=null ||
                c.GetComponentInParent<DeadBodyInfo>()!=null || c.GetComponentInParent<ScanNodeProperties>()!=null ||
                c.GetComponent<InteractTrigger>()!=null) continue;
            if(blood && (c.GetComponentInParent<GrabbableObject>()!=null ||
                c.GetComponentInParent<SkinnedMeshRenderer>()!=null ||
                (c.attachedRigidbody!=null && !c.attachedRigidbody.isKinematic))) continue;
            // Do not accept bare default-layer gameplay volumes as walls.
            if(c.gameObject.layer==0 && !(c is TerrainCollider) && c.GetComponentInParent<GrabbableObject>()==null)
            {
                var renderer=c.GetComponentInParent<Renderer>();
                if(renderer==null || !renderer.enabled || renderer.forceRenderingOff) continue;
            }
            nearest=h.distance;hit=h;
        }
        return nearest<float.MaxValue;
    }
}

// One atlas shared across rounds, released on plugin unload.
internal sealed partial class Trails
{
    // Four silhouettes across, four drying stages down. UV transforms are
    // baked into four-vertex meshes so HDRP Lit needs no custom instance data.
    static class Film
    {
        const int Tile=128,Side=Tile*4;
        static readonly Mesh?[] tiles=new Mesh?[16];
        static Texture2D? colour,normal,mask;
        static Material? material;
        static int rows;
        static Texture2D Map(bool linear)=>new Texture2D(Side,Side,TextureFormat.RGBA32,true,linear)
            {wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear};
        internal static void Prepare()
        {
            if(colour==null || normal==null || mask==null)
            {
                Clear();
                colour=Map(false);normal=Map(true);mask=Map(true);
            }
            if(rows>=4) return;
            int style=rows++;
            bool smear=style>=2;
            var height=new float[Tile*Tile];
            var a=new Color32[height.Length];var n=new Color32[height.Length];var m=new Color32[height.Length];
            for(int i=0;i<height.Length;i++)
            {
                float x=(i%Tile-63.5f)/63.5f,y=(i/Tile-63.5f)/63.5f;
                float coarse=Mathf.PerlinNoise(x*3+13*style,y*3+9);
                float ripple=Mathf.PerlinNoise(x*9+style*3,y*9+17);
                float fine=Mathf.PerlinNoise(x*29+23,y*29+style);
                float lanes=smear?Mathf.PerlinNoise(x*22+style,y*2.7f+11):fine;
                float noise=.53f*coarse+.32f*ripple+.15f*fine-.5f;
                float streak=smear?Mathf.Clamp01((.55f-lanes)*2)*Mathf.Clamp01(.48f-y*.65f):0;
                float u=x+(smear?.10f*Mathf.Sin(4*y+style):.06f*(ripple-.5f));
                float r=Mathf.Sqrt(u*u+y*y);
                float radial=r+noise*.58f+(smear?(.5f-lanes)*.26f:0);
                if(!smear)
                {
                    float wave=Mathf.Sin(Mathf.Atan2(y,x)*(style==0?7:11)+4*coarse);
                    radial-=.19f*Mathf.Pow(Mathf.Max(0,wave),5);
                }
                float edge=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.36f,.81f,radial));
                float alpha=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.43f,.86f,radial));
                alpha=Mathf.Max(alpha,Mathf.Clamp01((fine+.25f*ripple-.87f)*8)*.72f);
                alpha*=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.79f,.95f,Mathf.Max(Mathf.Abs(x),Mathf.Abs(y))));
                alpha*=1-streak*.85f;
                float ridge=Mathf.Clamp01(1-Mathf.Abs(radial-.7f)*9);
                height[i]=alpha*(.17f+ridge*.16f+ripple*.09f+coarse*coarse*.18f+lanes*.06f);
                float value=Mathf.Clamp01(.81f+.16f*edge+.09f*noise);
                a[i]=new Color(value,value,value,alpha);
                m[i]=new Color(0,1,1,TraceRules.FilmGloss(edge,noise,streak));
            }
            for(int i=0;i<n.Length;i++)
            {
                int x=i%Tile;
                var dir=new Vector3(height[x==0?i:i-1]-height[x==Tile-1?i:i+1],
                    height[i<Tile?i:i-Tile]-height[i>=height.Length-Tile?i:i+Tile],1).normalized;
                n[i]=new Color(.5f+.5f*dir.x,.5f+.5f*dir.y,.5f+.5f*dir.z,1);
            }
            for(int stage=0;stage<4;stage++)
            {
                if(stage>0)
                {
                    float ratio=TraceRules.Gloss(stage)/TraceRules.Gloss(stage-1);
                    for(int i=0;i<a.Length;i++)
                    {
                        a[i].r=(byte)(a[i].r*.91f);a[i].g=(byte)(a[i].g*.94f);
                        m[i].a=(byte)(m[i].a*ratio);
                    }
                }
                colour.SetPixels32(style*Tile,stage*Tile,Tile,Tile,a);
                normal.SetPixels32(style*Tile,stage*Tile,Tile,Tile,n);
                mask.SetPixels32(style*Tile,stage*Tile,Tile,Tile,m);
                var mesh=tiles[style*4+stage]=new Mesh{name="LT atlas tile"};
                float w=smear?.062f:.096f,h=smear?.13f:.096f;
                mesh.vertices=new[]{new Vector3(-w,0,-h),new Vector3(-w,0,h),new Vector3(w,0,h),new Vector3(w,0,-h)};
                var uvBias=new Vector2(style*Tile+1,stage*Tile+1)/Side;
                const float uvScale=(Tile-2f)/Side;
                mesh.uv=new[]{uvBias,uvBias+Vector2.up*uvScale,uvBias+Vector2.one*uvScale,uvBias+Vector2.right*uvScale};
                mesh.triangles=new[]{0,1,2,0,2,3};mesh.RecalculateNormals();mesh.RecalculateTangents();
            }
            if(rows==4){colour.Apply(true,true);normal.Apply(true,true);mask.Apply(true,true);}
        }
        internal static Mesh TileMesh(int index)=>tiles[index]!;
        internal static Material? Shared()
        {
            if(material!=null && colour!=null) return material;
            Prepare();
            while(rows<4) Prepare();
            var source=World.Surface(0x4B0608);
            if(source==null) return null;
            var mat=new Material(source){name="LT venous film",enableInstancing=SystemInfo.supportsInstancing};
            void Set(string property,float value){if(mat.HasProperty(property)) mat.SetFloat(property,value);}
            Set("_Smoothness",.74f);Set("_Glossiness",.74f);Set("_Metallic",0);
            Set("_SmoothnessRemapMin",0);Set("_SmoothnessRemapMax",.74f);
            if(mat.HasProperty("_BaseColorMap")) mat.SetTexture("_BaseColorMap",colour);
            else mat.mainTexture=colour;
            if(mat.HasProperty("_NormalMap"))
            {
                mat.SetTexture("_NormalMap",normal);mat.EnableKeyword("_NORMALMAP");mat.EnableKeyword("_NORMALMAP_TANGENT_SPACE");
            }
            if(mat.HasProperty("_MaskMap")){mat.SetTexture("_MaskMap",mask);mat.EnableKeyword("_MASKMAP");}
            Set("_SurfaceType",1);Set("_AlphaCutoffEnable",0);Set("_BlendMode",0);
            Set("_EnableBlendModePreserveSpecularLighting",0);
            Set("_SrcBlend",(float)BlendMode.One);Set("_DstBlend",(float)BlendMode.OneMinusSrcAlpha);
            Set("_AlphaSrcBlend",(float)BlendMode.One);Set("_AlphaDstBlend",(float)BlendMode.OneMinusSrcAlpha);
            Set("_ZWrite",0);Set("_TransparentZWrite",0);Set("_ZTestTransparent",(float)CompareFunction.LessEqual);
            Set("_ZTestDepthEqualForOpaque",(float)CompareFunction.LessEqual);
            mat.SetShaderPassEnabled("TransparentDepthPrepass",false);
            mat.SetShaderPassEnabled("TransparentDepthPostpass",false);
            mat.DisableKeyword("_ALPHATEST_ON");mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.EnableKeyword("_BLENDMODE_ALPHA");mat.SetOverrideTag("RenderType","Transparent");
            mat.renderQueue=(int)RenderQueue.Transparent;
            return material=mat;
        }
        internal static void Clear()
        {
            foreach(var mesh in tiles) if(mesh!=null) Object.Destroy(mesh);
            if(material!=null) Object.Destroy(material);
            if(colour!=null) Object.Destroy(colour);
            if(normal!=null) Object.Destroy(normal);
            if(mask!=null) Object.Destroy(mask);
            material=null;colour=normal=mask=null;rows=0;
        }
    }
    internal static void ReleaseAtlas()=>Film.Clear();
    static void Vary(Spot s)
    {
        s.style=-1;
        if(s.kind!=Print.Drop && s.kind!=Print.Pool) return;
        var pt=s.packet.Point;
        int seed=TraceRules.Seed(pt.x,pt.y,pt.z,s.packet.Arg);
        bool smear=!s.impact && s.kind==Print.Drop;
        s.style=TraceRules.Style(seed,smear);
        s.size*=.94f+((seed>>8)&255)*.00075f;
        s.turn*=Quaternion.Euler(0,TraceRules.Spin(seed,smear),0);
    }
}
