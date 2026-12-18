using System.Threading.Tasks;
using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using GameNetcodeStuff;
using UnityEngine;
using Unity.Netcode;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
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
        wipeKey=Config.Bind(Sections.Group("Controls","WipeVisor"),"WipeVisor",Key.H,"Hold to wipe the visor with a free hand.");
        var preset=Config.Bind(Sections.Group("Comfort","BloodPreset"),"BloodPreset",BloodPreset.Full,
            "Visible trail/puddle and spray limits. Full 1000+800, Balanced 500+200, Light 150+50. Local visuals only.");
        trails.preset=preset.Value;
        preset.SettingChanged+=(_,_)=>trails.preset=preset.Value;
        var intensity=Config.Bind(Sections.Group("Comfort","BloodIntensity"),"BloodIntensity",1f,new ConfigDescription("Local stains and fabric damage. Zero hides them.",new AcceptableValueRange<float>(0,1)));
        trails.scale=intensity.Value;
        intensity.SettingChanged+=(_,_)=>trails.scale=intensity.Value;
        trails.scent=Config.Bind(Sections.Group("Trauma","BloodScent"),"BloodScent",true,"Host allows idle Thumpers to investigate fresh blood.").Value;
    }
    partial void StainDamage(int loss)=>trails.Damage(loss);
    partial void ClearStains()=>trails.Clear();
    partial void ReleaseStainAtlas()=>Trails.ReleaseAtlas();
    partial void CheckRest(ref bool idle)
    {
        idle=field!=null && owner!=null && !grid.Open && !showPanel && !KeyDown(Keyboard.current,breatheKey.Value,true)
            && !KeyDown(Keyboard.current,wipeKey.Value,true) && TraumaWorld.Empty && trails.Clean(owner,Body)
            && rig.Resting(owner,Body,field);
    }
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
    internal BloodPreset preset;
    internal float scale=1,wiping;
    ContactBlood contact;
    internal ulong LocalStains=>contact.Packed;
    internal void Damage(int loss)=>contact.Injury(loss,0);
    internal float wash;
    internal float glass=>contact.Visor;
    internal Vector2 splash;
    float sampleDue;
    Matrix4x4 lastDeck;
    BloodBatch batch=new();
    readonly Spot[] targets=new Spot[BloodBatch.Capacity];
    readonly int[] revisions=new int[BloodBatch.Capacity];
    Task? pendingMarks;
    float nextBatch;
    bool serial;
    void Flush(Transform deck)
    {
        for(int i=0;i<batch.count;i++)
        {
            var s=targets[i];
            if(s.revision!=revisions[i]) continue;
            var v=batch.output[i];
            // HDRP culls each camera independently. Defer distant updates only
            // for static, already projected marks outside their fade window.
            if(s.projector is not null && s.anchor is null &&
                s.tile==v.tile && s.last.fade==v.fade && s.last.height==v.height &&
                (s.last.width==v.width || v.distant)) continue;
            var rotation=s.anchor!=null?s.anchor.rotation*s.turn:s.ship?deck.rotation*s.turn:s.turn;
            Project(s,s.World(deck),rotation,v);
            s.last=v;
        }
    }
    bool sampling;
    // Snapshot while updating the projector pools. Indices never reference recycled spots.
    readonly Dictionary<Vector3Int,int> cells=new();
    readonly (Vector3 point,float fresh,float radius,bool floor,int next)[] samples=
        new (Vector3,float,float,bool,int)[TraceRules.TrailLimit+TraceRules.SprayLimit];
    int used;
    static Vector3Int Cell(Vector3 point)=>Vector3Int.FloorToInt(point/.4f);
    void Index(Spot s,Vector3 point,Transform deck)
    {
        float fresh=ContactBlood.Freshness(Time.time-s.spawnTime);
        if(fresh<=0 || s.kind==Print.Boot) return;
        var normal=s.anchor!=null?s.anchor.TransformDirection(s.normal):s.ship?deck.TransformDirection(s.normal):s.normal;
        var cell=Cell(point);
        cells.TryGetValue(cell,out int prior);
        samples[used]=(point,fresh,.05f+.05f*s.size,normal.y>.65f,prior);
        cells[cell]=++used;
    }
    float Nearby(Vector3 point,float radius,bool hand=false)
    {
        var c=Cell(point);
        float best=0;
        for(int x=-1;x<=1;x++)
        for(int y=-1;y<=1;y++)
        for(int z=-1;z<=1;z++)
        {
            if(!cells.TryGetValue(new Vector3Int(c.x+x,c.y+y,c.z+z),out int i)) continue;
            while(i>0)
            {
                var item=samples[i-1];i=item.next;
                if(!hand && !item.floor) continue;
                float r=hand?Mathf.Min(item.radius,radius):radius;
                if((point-item.point).sqrMagnitude<=r*r) best=Mathf.Max(best,item.fresh);
            }
        }
        return best;
    }
    Transform? skull,skullRoot;
    Vector3 HeadPoint(PlayerControllerB p,bool down)
    {
        var skin=p.thisPlayerModel;
        if(!down || skin==null) return p.gameplayCamera.transform.position;
        if(skullRoot!=skin.rootBone)
        {
            skullRoot=skin.rootBone;skull=null;
            foreach(var bone in skin.bones)
                if(bone!=null && BoneNames.Match(bone.name,Limb.Head)){skull=bone;break;}
        }
        return skull!=null?skull.position:p.gameplayCamera.transform.position;
    }
    void SampleSuit(PlayerControllerB p,Report state,bool crawl)
    {
        bool down=(state&Report.Down)!=0;
        if((state&Report.Blood)!=0 && (state&Report.Loss)!=0)
            contact.Stain(ref contact.Torso,.065f,1);
        if(!crawl && !down) return;
        var camera=p.gameplayCamera;
        if(camera==null) return;
        var head=camera.transform;
        var headPoint=HeadPoint(p,down);
        var belly=Vector3.Lerp(p.transform.position,headPoint,.45f);
        float floor=Mathf.Max(Nearby(belly,.35f),Nearby(p.transform.position,.4f));
        contact.Stain(ref contact.Torso,.18f,floor);
        contact.Stain(ref contact.Left,.10f,Nearby(belly-p.transform.right*.21f,.35f));
        contact.Stain(ref contact.Right,.10f,Nearby(belly+p.transform.right*.21f,.35f));
        contact.Stain(ref contact.Legs,.10f,Nearby(p.transform.position,.35f));
        if(!ContactBlood.Ground(crawl,down,-head.forward.y)) return;
        // The crawling camera is 44.5 cm above a level floor. Sample the glass,
        // not the optical centre. The collapsed pose already gives a skull point.
        var lip=down?headPoint:headPoint-Vector3.up*ContactBlood.GlassDrop(-head.forward.y);
        float smear=Mathf.Max(Nearby(headPoint,.35f),Nearby(lip,.35f));
        if(smear>0)
        {
            contact.Stain(ref contact.Visor,.32f,smear);
            splash=new Vector2(0,-.12f);
        }
    }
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
        internal SuitAlbedo? albedo;
        internal readonly SuitMarks marks=new();
    }
    sealed class Spot
    {
        internal Packet packet;
        internal Print kind;
        internal Vector3 point,normal;
        internal Quaternion turn;
        internal float age,size,spawnTime,lastAge;
        internal int revision;
        internal BloodBatch.Output last;
        internal int layer,style;
        internal DecalProjector? projector;
        internal int tile=-1;
        internal void Hide()
        {
            if(projector!=null && projector.enabled) projector.enabled=false;
        }
        internal bool impact;
        internal bool ship,outdoors;
        internal Transform? anchor;
        internal Vector3 World(Transform deck)=>anchor!=null?anchor.TransformPoint(point):ship?deck.TransformPoint(point):point;
    }
    // Bound density on each surface without offsetting projector origins.
    static bool Overlap(Spot s,Spot other)
    {
        if(s.anchor!=other.anchor || s.ship!=other.ship || Vector3.Dot(s.normal,other.normal)<.97f) return false;
        var diff=s.point-other.point;
        float radius=.092f*(s.size+other.size);
        return diff.sqrMagnitude<=radius*radius && Mathf.Abs(Vector3.Dot(diff,s.normal))<=.012f;
    }
    void StackSpot(Spot s,bool vary=true)
    {
        s.revision++;s.lastAge=Time.time;s.tile=-1;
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
        existing.revision++;
        existing.age=Mathf.Min(existing.age,s.age);
        existing.spawnTime=Mathf.Max(existing.spawnTime,s.spawnTime);
        marks.RemoveAt(nearest);marks.Insert(marks.Count-1,existing);
        Release(s);s.anchor=null;
        pool.Return(marks.Count-1);
    }
    readonly MarkPool<Spot> paths=new(TraceRules.TrailLimit),splashes=new(TraceRules.SprayLimit);
    int MarkCount=>paths.active.Count+splashes.active.Count;
    Spot Mark(int i)=>i<paths.active.Count?paths.active[i]:splashes.active[i-paths.active.Count];
    void Recycle(int i)
    {
        var pool=i<paths.active.Count?paths:splashes;
        if(pool==splashes) i-=paths.active.Count;
        Release(pool.active[i]);pool.active[i].anchor=null;
        pool.Return(i);
    }
    readonly Dictionary<PlayerControllerB,Wear> crew=new();
    readonly List<PlayerControllerB> gone=new();
    readonly Dictionary<Print,Mesh> shapes=new();

    float nextScan,nextScent;
    bool leaving;
    internal void Clear()
    {
        if(pendingMarks!=null){batch=new();pendingMarks=null;}
        Array.Clear(targets,0,targets.Length);nextBatch=0;
        foreach(var decal in projectors) if(decal!=null) Object.Destroy(decal.gameObject);
        projectors.Clear();available.Clear();
        RestoreLayers();
        ResetSpray();impactPhase=0;
        foreach(var shape in shapes.Values) Object.Destroy(shape);
        foreach(var w in crew.Values) w.albedo?.Close();
        shapes.Clear();while(MarkCount>0) Recycle(MarkCount-1);warm=0;crew.Clear();gone.Clear();
        contact=default;wash=0;splash=default;cells.Clear();sampleDue=wiping=nextScan=nextScent=0;
    }

    // Suit damage follows the skeleton independently of world decals.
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
        return shapes[type]=mesh;
    }
    internal void Draw(Print type,Vector3 position,Quaternion rotation,float size,int tint,int layer=0,Camera? camera=null)
    {
        if(scale<=0 || size<=0) return;
        var material=World.Surface(tint);
        if(material!=null) Graphics.DrawMesh(Shape(type),Matrix4x4.TRS(position,rotation,Vector3.one*(size*Mathf.Sqrt(scale))),
            material,layer,camera,0,null,ShadowCastingMode.Off,false);
    }

    readonly List<DecalProjector> projectors=new();
    readonly Dictionary<Renderer,bool> originalLayers=new();
    readonly Dictionary<Terrain,bool> originalTerrain=new();
    // HDRP stores decal layers in bits 8..15, separately from light layers.
    const uint BloodBit=(uint)DecalLayerEnum.DecalLayer7<<8;
    int scenes=-1;
    void RestoreLayers()
    {
        foreach(var pair in originalLayers)
            if(pair.Key!=null) pair.Key.renderingLayerMask=WithBlood(pair.Key.renderingLayerMask,pair.Value);
        foreach(var pair in originalTerrain)
            if(pair.Key!=null) pair.Key.renderingLayerMask=WithBlood(pair.Key.renderingLayerMask,pair.Value);
        originalLayers.Clear();originalTerrain.Clear();held.Clear();scenes=-1;
    }
    static uint WithBlood(uint mask,bool receive)=>receive?mask|BloodBit:mask&~BloodBit;
    readonly Dictionary<PlayerControllerB,GrabbableObject?> held=new();
    readonly List<Renderer> parts=new();
    void Exclude(Component root)
    {
        root.GetComponentsInChildren(true,parts);
        foreach(var r in parts) SetReceiver(r,false);
        parts.Clear();
    }
    void SetReceiver(Renderer r,bool receive)
    {
        uint mask=r.renderingLayerMask;
        if(WithBlood(mask,receive)==mask) return;
        originalLayers.TryAdd(r,(mask&BloodBit)!=0);
        r.renderingLayerMask=WithBlood(mask,receive);
    }
    internal void TouchReceiver(Collider collider)
    {
        var r=collider.GetComponentInParent<MeshRenderer>()??collider.GetComponentInChildren<MeshRenderer>();
        if(r!=null && SolidSurface.Environment(r)) SetReceiver(r,true);
        if(collider is TerrainCollider && collider.TryGetComponent<Terrain>(out var t) && SolidSurface.Environment(t))
        {
            uint mask=t.renderingLayerMask;
            originalTerrain.TryAdd(t,(mask&BloodBit)!=0);
            t.renderingLayerMask=WithBlood(mask,true);
        }
    }
    void PrepareLayers(PlayerControllerB[] players)
    {
        foreach(var player in players)
        {
            if(player==null) continue;
            var item=player.currentlyHeldObjectServer;
            if(!held.TryGetValue(player,out var previous)) Exclude(player);
            else if(previous==item) continue;
            held[player]=item;
            if(item!=null) Exclude(item);
        }
        int count=UnityEngine.SceneManagement.SceneManager.sceneCount;
        int signature=count;
        for(int i=0;i<count;i++) signature=unchecked(signature*31+UnityEngine.SceneManagement.SceneManager.GetSceneAt(i).handle);
        if(signature==scenes) return;
        scenes=signature;
        foreach(var r in Object.FindObjectsOfType<Renderer>(true))
        {
            SetReceiver(r,r is MeshRenderer && SolidSurface.Environment(r));
        }
        foreach(var t in Terrain.activeTerrains)
        {
            uint mask=t.renderingLayerMask;
            originalTerrain.TryAdd(t,(mask&BloodBit)!=0);
            t.renderingLayerMask=WithBlood(mask,SolidSurface.Environment(t));
        }
    }
    readonly Stack<DecalProjector> available=new();
    void Release(Spot mark)
    {
        mark.revision++;
        if(mark.projector is null || mark.projector==null) return;
        mark.Hide();
        available.Push(mark.projector);
        mark.projector=null;mark.tile=-1;
    }
    void Project(Spot s,Vector3 center,Quaternion rotation,BloodBatch.Output visual)
    {
        var d=s.projector;
        while(d==null && available.Count>0)
        {
            s.projector=d=available.Pop();
            s.tile=-1;
        }
        if(d==null)
        {
            var material=Film.Shared();
            if(material==null) return;
            var go=new GameObject("LT blood decal");
            go.SetActive(false);
            s.projector=d=go.AddComponent<DecalProjector>();
            projectors.Add(d);
            d.material=material;
            d.decalLayerMask=DecalLayerEnum.DecalLayer7;
            d.pivot=Vector3.zero;
            d.startAngleFade=35f;d.endAngleFade=70f;
            d.drawDistance=TraceRules.DrawDistance;d.fadeScale=.9f;
            d.affectsTransparency=false;
            d.uvScale=Vector2.one*Film.Scale;
            s.tile=-1;
        }
        int tile=visual.tile;
        if(tile!=s.tile)
        {
            d.uvBias=Film.Bias(tile);
            s.tile=tile;
        }
        var dimensions=new Vector3(visual.width,visual.height,TraceRules.ProjectionDepth);
        if(d.size!=dimensions) d.size=dimensions;
        float fade=visual.fade;
        if(d.fadeFactor!=fade) d.fadeFactor=fade;
        var turn=rotation*Quaternion.Euler(90,0,0);
        var transform=d.transform;
        if(transform.position!=center || transform.rotation!=turn) transform.SetPositionAndRotation(center,turn);
        if(!d.gameObject.activeSelf) d.gameObject.SetActive(true);
        if(!d.enabled) d.enabled=true;
    }
    internal IEnumerable<Packet> Recent()
    {
        foreach(var pool in new[]{paths,splashes})
        for(int i=Math.Max(0,pool.active.Count-48);i<pool.active.Count;i++)
        {
            var packet=pool.active[i].packet;
            packet.Peer=(ulong)(pool.active[i].age*100);
            packet.Data|=(1+Mathf.Clamp((int)((Time.time-pool.active[i].spawnTime)*100),0,30000))<<8;
            yield return packet;
        }
    }
    internal void Receive(Packet p)
    {
        if(p.Stock==8){PalmHit(p);return;}
        int elapsed=p.Data>>8;
        p.Data &= 255;
        float spawned=Time.time-(elapsed>0?elapsed-1:(float)p.Peer)*.01f;
        if(p.Data<0 || p.Data>(int)Print.Boot || StartOfRound.Instance==null) return;
        var deck=StartOfRound.Instance.elevatorTransform;
        bool ship=(p.Stock&1)!=0;
        if((p.Stock&4)!=0){ImpactSpot(p,spawned);return;}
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
                old.spawnTime=spawned;old.kind=Print.Pool;old.packet=p;old.age=p.Peer*.01f;
                old.size=Mathf.Min(5.8f*coverage,old.size+.82f);
                old.style=TraceRules.Style(TraceRules.Seed(p.Point.x,p.Point.y,p.Point.z,p.Arg),false);
                spots.RemoveAt(i);spots.Add(old);StackSpot(old,false);
                return;
            }
        }
        var normal=ship?deck.InverseTransformDirection(hit.normal):hit.normal;
        var spot=paths.Rent();spot.spawnTime=spawned;spot.impact=false;
        spot.packet=p;spot.age=p.Peer*.01f;spot.point=ship?deck.InverseTransformPoint(hit.point):hit.point;
        spot.normal=normal;spot.ship=ship;spot.outdoors=(p.Stock&2)!=0;spot.kind=(Print)p.Data;
        spot.turn=Quaternion.LookRotation(Vector3.ProjectOnPlane(Quaternion.Euler(0,p.Arg,0)*Vector3.forward,normal),normal);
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

        }
        var missing=state&~w.prior&Report.Loss;
        if(local && !wet && missing!=0) contact.Injury(0,missing);
        w.prior=state;
        float dt=Time.deltaTime;
        w.soil=TraceRules.Soil(w.soil,dt,wet,bleed,rain);
        Touch(p,w,state,wet,local);
        if(local && sampling && !wet && !link.Passenger(p.actualClientId,out _)) SampleSuit(p,state,crawl);
        if(wet || !bleed) w.tracking=false;
        if(wet){w.steps=0;return;}
        if(!link.HostTraces) return;
        bool carried=link.Passenger(p.actualClientId,out _);
        if(bleed)
        {
            bool aboard=p.isInElevator || p.isInHangarShipRoom;
            var delta=pos-w.stamp;
            delta.y=0;
            float length=delta.magnitude;
            float spacing=TraceRules.Step;
            if(!w.tracking || aboard!=w.aboard || length>=2)
            {
                w.tracking=true;w.aboard=aboard;w.stamp=pos;
                PrintAt(p,link,Print.Drop,Vector3.zero);
                w.next=Time.time+TraceRules.DropDelay;
            }
            else if(TraceRules.Samples(length)>0)
            {
                var step=(pos-w.stamp)*(spacing/length);
                w.stamp+=step;
                PrintAt(p,link,Print.Drop,aboard?deck.TransformPoint(w.stamp)-p.transform.position:w.stamp-pos,step);
                w.next=Time.time+TraceRules.DropDelay;
            }
            else if(Time.time>=w.next)
            {
                PrintAt(p,link,Print.Pool,aboard?deck.TransformPoint(w.stamp)-p.transform.position:w.stamp-pos);
                w.next=Time.time+TraceRules.DropDelay;
            }
        }
        if(carried || (state&(Report.Down|Report.Head))!=0 || !p.isInHangarShipRoom && p.thisController!=null && p.IsOwner && !p.thisController.isGrounded) return;
        w.distance+=d;
        if(w.distance<(crawl?.36f:.55f)) return;
        w.distance=0;w.left=!w.left;
        if(!crawl && Nearby(p.transform.position,.4f)>.83f) w.steps=4;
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
    void AdvanceMarks(PlayerControllerB? owner,Transform deck,bool rain)
    {
        if(pendingMarks!=null && pendingMarks.IsCompleted)
        {
            if(pendingMarks.IsFaulted){_=pendingMarks.Exception;serial=true;batch.RunSerial();}
            pendingMarks=null;
            Flush(deck);
        }
        if(MarkCount==0) return;
        float now=Time.time;
        bool render=scale>0 && Film.Shared()!=null;
        if(render) PrepareLayers(StartOfRound.Instance.allPlayerScripts);
        var matrix=deck.localToWorldMatrix;
        bool moved=matrix!=lastDeck;
        lastDeck=matrix;
        bool refresh=pendingMarks==null && now>=nextBatch;
        if(!refresh && !sampling && !moved) return;
        var limit=render?TraceRules.Limits(preset):(trails:0,impacts:0);
        int trails=paths.active.Count,impacts=splashes.active.Count;
        if(refresh)
        {
            nextBatch=now+.10f;batch.count=0;
            for(int i=0;i<trails-limit.trails;i++) Release(paths.active[i]);
            for(int i=0;i<impacts-limit.impacts;i++) Release(splashes.active[i]);
        }
        var eye=owner!=null && owner.gameplayCamera!=null?owner.gameplayCamera.transform.position:Vector3.zero;
        float factor=Mathf.Sqrt(Mathf.Max(0,scale));
        for(int i=MarkCount-1;i>=0;i--)
        {
            var s=Mark(i);
            if(!refresh && !sampling && !s.ship) continue;
            s.age=TraceRules.Age(s.age,s.lastAge==0?0:now-s.lastAge,s.outdoors,rain);s.lastAge=now;
            if(s.age>=TraceRules.Lifetime || s.anchor is not null && s.anchor==null){Recycle(i);continue;}
            var center=s.World(deck);
            if(sampling) Index(s,center,deck);
            if(moved && s.ship && s.projector!=null)
                s.projector.transform.SetPositionAndRotation(center,deck.rotation*s.turn*Quaternion.Euler(90,0,0));
            if(!refresh || !render || !TraceRules.VisibleMark(i,trails,impacts,preset)) continue;
            int k=batch.count++;
            targets[k]=s;revisions[k]=s.revision;
            var delta=center-eye;
            batch.input[k]=new BloodBatch.Input {age=s.age,size=s.size*factor,kind=s.kind,
                style=s.style,x=delta.x,y=delta.y,z=delta.z};
        }
        if(!refresh || batch.count==0) return;
        if(!serial && batch.count>=128) pendingMarks=Task.Run(batch.Run);
        else {batch.RunSerial();Flush(deck);}
    }

    internal bool Clean(PlayerControllerB? owner,TraumaState body)
    {
        var round=StartOfRound.Instance;
        return round!=null && warm>=20 && owner!=null && round.connectedPlayersAmount==0 && !body.Injured &&
           !body.Carried && !body.Occupied && !body.Prone && !body.Life.Down && !body.Terminal &&
           wiping==0 && !owner.isUnderwater && !Visor.RainingGlass && glass==0 &&
           MarkCount==0 && jets.Count==0 && spray.Count==0 && contact.Packed==0 &&
           (crew.Count==0 || crew.Count==1 && crew.TryGetValue(owner,out var clean) &&
            clean.soil==0 && clean.steps==0 && clean.albedo==null && clean.prior==body.State() &&
            clean.gloves[0]==0 && clean.gloves[1]==0 && !clean.tracking);
    }

    internal void Tick(PlayerControllerB? owner,TraumaState body,FieldSession link,bool wipe)
    {
        var round=StartOfRound.Instance;
        if(round==null) return;
        if(round.shipIsLeaving)
        {
            if(!leaving) Clear();
            link.PublishStains(0);
            leaving=true;return;
        }
        leaving=false;
        var deck=round.elevatorTransform;
        if(deck==null || round.allPlayerScripts==null) return;
        Warm(owner);
        if(!wipe && Clean(owner,body))
            return;
        sampling=Time.time>=sampleDue;
        if(sampling){sampleDue=Time.time+.25f;cells.Clear();used=0;}
        if(owner==null || owner.isPlayerDead){contact=default;wash=0;splash=default;}
        else contact.Age(Time.deltaTime,owner.isUnderwater);
        bool rain=round.currentLevel?.currentWeather is LevelWeatherType.Rainy or LevelWeatherType.Stormy;
        AdvanceMarks(owner,deck,rain);
        Spray(link,owner,body);
        if(link.HostTraces) Sense(deck);
        if(Time.time>=nextScan)
        {
            nextScan=Time.time+1;
            foreach(var pair in crew) if(pair.Key==null || pair.Key.isPlayerDead || !pair.Key.isPlayerControlled) gone.Add(pair.Key!);
            foreach(var old in gone){crew[old].albedo?.Close();crew.Remove(old);}
            gone.Clear();
        }
        if(owner==null) wiping=0;
        foreach(var p in round.allPlayerScripts)
        {
            if(p==null || p.isPlayerDead || !p.isPlayerControlled || p.thisPlayerModel==null) continue;
            bool self=p==owner;
            var state=self?body.State():link.Read(p.actualClientId);
            if((state&Report.Active)==0)
            {
                if(crew.TryGetValue(p,out var inactive)) {inactive.albedo?.Close();inactive.albedo=null;}
                continue;
            }
            if(!crew.TryGetValue(p,out var w)) crew[p]=w=new Wear();
            var chart=self?body.Details:link.Details(p.actualClientId);
            if((state&Report.Injured)==0 && (w.prior&Report.Injured)!=0 && !chart.Any)
                w.damage=default;
            bool outside=!p.isInsideFactory && !p.isInHangarShipRoom && !p.isInElevator;
            Track(p,w,state,link,p.isUnderwater,rain && outside,self);
            if(self)
            {
                if(rain && outside && glass>0)
                {
                    wash=Mathf.Min(.25f,wash+Time.deltaTime*.02f);
                    contact.Visor=Mathf.Max(0,glass-Time.deltaTime*.06f);
                }
                else if(glass<=0) wash=0;
                if(wipe && (glass>0 || Visor.RainingGlass || wiping>0))
                {
                    wiping=Mathf.Min(1,wiping+Time.deltaTime*1.35f);
                    if(wiping>=1)
                    {
                        if(glass>0)
                        {
                            int hand=p.isHoldingObject || body.Lost(Limb.RightArm)!=0?0:1;
                            w.gloves[hand]=Mathf.Max(w.gloves[hand],glass);
                            if(hand==0) contact.Left=Mathf.Min(1,contact.Left+glass);
                            else contact.Right=Mathf.Min(1,contact.Right+glass);
                        }
                        contact.Visor=wiping=0;splash=default;
                        body.Life.WipeGlass();
                Visor.ClearRain();wash=0;
                    }
                }
                else wiping=0;
                link.PublishStains(contact.Packed);
            }
            ulong levels=self?contact.Packed:link.Stains(p.actualClientId);
            if(levels!=0 && scale>0 && (state&Report.Head)==0)
                (w.albedo??=new SuitAlbedo()).ShowSkin(p.transform,p.playerBodyAnimator,p.thisPlayerModel,levels,state);
            else { w.albedo?.Close(); w.albedo=null; }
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
    internal static bool Environment(Component c)=>
        (receivers&(1<<c.gameObject.layer))!=0 && c.GetComponentInParent<PlayerControllerB>()==null &&
        c.GetComponentInParent<GrabbableObject>()==null && c.GetComponentInParent<EnemyAI>()==null &&
        c.GetComponentInParent<DeadBodyInfo>()==null;
    internal static float Footprint(RaycastHit hit,Vector3 axis)=>TraceRules.Alignment(Vector3.Dot(hit.normal,axis));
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
        if(blood && nearest<float.MaxValue) Plugin.Instance?.trails.TouchReceiver(hit.collider);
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
        internal const float Scale=(Tile-2f)/Side;
        internal static Vector2 Bias(int tile)=>new Vector2(tile%4*Tile+1,tile/4*Tile+1)/Side;
        static bool warned;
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
                float radial=r+noise*.82f+.09f*(fine-.5f)+(smear?(.5f-lanes)*.26f:0);
                if(!smear)
                {
                    float wave=Mathf.Sin(Mathf.Atan2(y,x)*(style==0?7:11)+4*coarse);
                    radial-=.19f*Mathf.Pow(Mathf.Max(0,wave),5);
                }
                float edge=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.36f,.81f,radial));
                float alpha=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.35f,.90f,radial));
                alpha=Mathf.Max(alpha,Mathf.Clamp01((fine+.25f*ripple-.87f)*8)*.72f);
                alpha*=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.79f,.95f,Mathf.Max(Mathf.Abs(x),Mathf.Abs(y))));
                alpha*=1-streak*.85f;
                if(smear)
                {
                    float core=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.08f,.75f,Mathf.Abs(u)));
                    float end=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.45f,.97f,Mathf.Abs(y)));
                    alpha=Mathf.Max(alpha*.68f,core*end*(.45f+.35f*lanes));
                }
                float ridge=Mathf.Clamp01(1-Mathf.Abs(radial-.7f)*9);
                height[i]=alpha*(.17f+ridge*.16f+ripple*.09f+coarse*coarse*.18f+lanes*.06f);
                float value=Mathf.Clamp01(.81f+.16f*edge+.09f*noise);
                a[i]=new Color(value,value,value,alpha);
                m[i]=new Color(0,1,alpha,TraceRules.FilmGloss(edge,noise,streak));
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
                    float ratio=TraceRules.MaskWeight(stage)/TraceRules.MaskWeight(stage-1);
                    for(int i=0;i<a.Length;i++)
                    {
                        a[i].r=(byte)(a[i].r*.91f);a[i].g=(byte)(a[i].g*.94f);
                        m[i].a=(byte)(m[i].a*ratio);
                    }
                }
                if(stage==3 && smear)
                {
                    for(int i=0;i<a.Length;i++)
                    {
                        float x=(i%Tile-63.5f)/63.5f,y=(i/Tile-63.5f)/63.5f;
                        float D(float u,float v)=>Mathf.Sqrt(u*u+v*v);
                        float dist;
                        if(style==2)
                        {
                            float px=x+.05f-.08f*y,py=y+.28f;
                            dist=D(px*1.94f,py*1.92f);
                            dist=Mathf.Min(dist,D((px+.04f)*2.1f,(py-.26f)*3.95f));
                            float gap=D((px+.055f+.38f*py)*3.9f,(py-.01f)*6.8f);
                            dist=Mathf.Max(dist,1.48f-gap+.22f*Mathf.Sin(16*px+6*py));
                            dist=Mathf.Min(dist,D((px+.13f)*2.95f,(py+.37f)*4.7f));
                            dist=Mathf.Min(dist,D((px-.27f+.32f*py)*4.4f,(py+.10f)*2.8f));
                            for(int finger=0;finger<4;finger++)
                            {
                                float len=finger==0?.58f:finger==2?.86f:.74f;
                                float dx=x+.075f-(finger-1.5f)*(.218f+.067f*y);
                                float baseY=finger==0?.015f:.075f;
                                for(int joint=0;joint<3;joint++)
                                {
                                    float dy=y-baseY-len*(joint+.5f)/3;
                                    float radius=.115f-joint*.007f-(finger==0?.014f:0);
                                    float cap=Mathf.Max(0,Mathf.Abs(dy)-len*.076f);
                                    dist=Mathf.Min(dist,D(dx/radius,cap/(len*.115f)));
                                }
                            }
                            float thumb=x-.51f-.56f*y;
                            dist=Mathf.Min(dist,D(thumb*6.8f,(y+.14f)*3.25f));
                            dist=Mathf.Min(dist,D(thumb*8.6f,(y-.16f)*5.45f));
                            dist+=.18f*(Mathf.PerlinNoise(37*x+42,39*y+43)-.5f);
                        }
                        else
                        {
                            dist=D(x*2,(y+.61f)*3);
                            for(int tread=0;tread<5;tread++)
                                dist=Mathf.Min(dist,D(x*1.9f,(y-.18f*tread)*12));
                        }
                        float opacity=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.54f,1.02f,dist+.22f*Mathf.PerlinNoise(x*14,y*17)));
                        a[i]=new Color(.92f,.92f,.92f,opacity);
                        m[i]=new Color(0,1,opacity,.6f);
                        n[i]=new Color(.5f,.5f,1,1);
                    }
                }
                colour.SetPixels32(style*Tile,stage*Tile,Tile,Tile,a);
                normal.SetPixels32(style*Tile,stage*Tile,Tile,Tile,n);
                mask.SetPixels32(style*Tile,stage*Tile,Tile,Tile,m);
            }
            if(rows==4){colour.Apply(true,true);normal.Apply(true,true);mask.Apply(true,true);}
        }
        internal static Material? Shared()
        {
            if(material!=null && colour!=null) return material;
            if(warned) return null;
            var shader=Shader.Find("HDRP/Decal");
            if(shader==null || !shader.isSupported || !(GraphicsSettings.currentRenderPipeline is HDRenderPipelineAsset asset) ||
                !asset.currentPlatformRenderPipelineSettings.supportDecalLayers)
            {
                Debug.LogWarning("LethalTrauma: HDRP/Decal or Decal Layers unavailable. World blood disabled to protect character models.");
                warned=true;
                return null;
            }
            Prepare();
            while(rows<4) Prepare();
            var mat=new Material(shader){name="LT venous film",enableInstancing=true};
            mat.SetColor("_BaseColor",new Color32(61,4,6,255));
            mat.SetTexture("_BaseColorMap",colour);
            mat.SetTexture("_NormalMap",normal);
            mat.SetTexture("_MaskMap",mask);
            mat.SetFloat("_DecalBlend",1);
            mat.SetFloat("_NormalBlendSrc",0);
            mat.SetFloat("_MaskBlendSrc",0);
            mat.SetFloat("_Smoothness",.60f);
            mat.SetFloat("_SmoothnessRemapMin",TraceRules.MinGloss);
            mat.SetFloat("_SmoothnessRemapMax",TraceRules.MaxGloss);
            HDMaterial.ValidateMaterial(mat);
            return material=mat;
        }
        internal static void Clear()
        {
            warned=false;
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

// The local view and limb proxies inherit the body material. Never submit
// another copy of the skinned geometry at the same depth.
internal sealed class SuitAlbedo
{
    static readonly int BaseMap=Shader.PropertyToID("_BaseColorMap");
    const int N=128;
    static readonly float[] pattern=Pattern();
    static float[] Pattern()
    {
        var noise=new float[N*N];
        for(int i=0;i<noise.Length;i++) noise[i]=Mathf.PerlinNoise(i%N*.21f+1.3f,i/N*.21f+2.7f);
        return noise;
    }
    byte[] zones=new byte[N*N];
    Task<Color32[]>? baking;
    ulong requested;
    Report requestedLoss;
    Color32[] pixels=new Color32[N*N];
    SkinnedMeshRenderer? target;
    Material? original,surface,blend;
    Texture? clean;
    RenderTexture? composite;
    Texture2D? mask;
    Mesh? bound;
    Transform? root;
    ulong previous;
    Report removed;
    float next;
    static float Cross(Vector2 u,Vector2 v)=>u.x*v.y-u.y*v.x;
    void Triangle(Vector2 a,Vector2 b,Vector2 c,byte zone)
    {
        a*=N;b*=N;c*=N;
        int x0=Mathf.Max(0,Mathf.FloorToInt(Mathf.Min(a.x,Mathf.Min(b.x,c.x))));
        int y0=Mathf.Max(0,Mathf.FloorToInt(Mathf.Min(a.y,Mathf.Min(b.y,c.y))));
        int x1=Mathf.Min(N-1,Mathf.CeilToInt(Mathf.Max(a.x,Mathf.Max(b.x,c.x))));
        int y1=Mathf.Min(N-1,Mathf.CeilToInt(Mathf.Max(a.y,Mathf.Max(b.y,c.y))));
        float area=Cross(b-a,c-a);
        if(Mathf.Abs(area)<.00001f) return;
        for(int y=y0;y<=y1;y++)
        for(int x=x0;x<=x1;x++)
        {
            var d=new Vector2(x+.5f,y+.5f)-a;
            float u=Cross(d,c-a)/area,v=Cross(b-a,d)/area;
            if(u>=0 && v>=0 && u+v<=1) zones[y*N+x]=zone;
        }
    }
    void Bind(Transform basis,Animator animator,SkinnedMeshRenderer skin)
    {
        Close();
        bound=skin.sharedMesh;root=skin.rootBone;
        target=skin;
        original=skin.sharedMaterial;
        if(original==null || !original.HasProperty(BaseMap)) return;
        clean=original.GetTexture(BaseMap);
        var shader=Shader.Find("UI/Default");
        if(clean==null || shader==null || !shader.isSupported) return;
        var baked=new Mesh();
        try
        {
            Rig.Bake(skin,baked);
            var vertices=baked.vertices;
            var uv=baked.uv;
            if(uv.Length!=vertices.Length) return;
            var labels=Rig.Classify(skin,animator,vertices);
            var triangles=baked.triangles;
            var normals=baked.normals;
            var forward=skin.transform.InverseTransformDirection(basis.forward);
            zones=new byte[N*N];
            for(int i=0;i<triangles.Length;i+=3)
            {
                int a=triangles[i],b=triangles[i+1],c=triangles[i+2];
                var region=labels[b]==labels[c]?labels[b]:labels[a];
                byte zone=region switch {
                    Report.Head=>1,Report.LostLeftArm=>3,Report.LostRightArm=>4,
                    Report.LostLeftLeg=>5,Report.LostRightLeg=>6,_=>2
                };
                if(zone==1 && normals.Length==vertices.Length && Vector3.Dot(normals[a],forward)<.25f) continue;
                Triangle(uv[a],uv[b],uv[c],zone);
            }
        }
        finally { Object.Destroy(baked); }
        mask=new Texture2D(N,N,TextureFormat.RGBA32,false){wrapMode=TextureWrapMode.Clamp};
        blend=new Material(shader){name="LT stain blend"};
        blend.SetInt("_ColorMask",(int)(ColorWriteMask.Red|ColorWriteMask.Green|ColorWriteMask.Blue));
        composite=new RenderTexture(clean.width,clean.height,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB)
        {
            name="LT stained albedo",useMipMap=true,autoGenerateMips=false,
            wrapMode=clean.wrapMode,filterMode=clean.filterMode,anisoLevel=clean.anisoLevel
        };
        surface=new Material(original){name=original.name+" (LT stained)"};
        surface.SetTexture(BaseMap,composite);
        cleanMaterials[surface]=original;
        previous=0;next=0;
    }

    static readonly Dictionary<Material,Material> cleanMaterials=new();
    internal static Material Permanent(Material value)=>value!=null && cleanMaterials.TryGetValue(value,out var clean)?clean:value!;
    internal void Hide()=>Close();

    static Color32[] BlendPixels(byte[] zones,float[] pattern,ulong packed,Report loss,Color32[] pixels)
    {
        var stain=ContactBlood.From(packed);
        for(int i=0;i<pixels.Length;i++)
        {
            float amount=zones[i] switch {
                1=>stain.Visor,2=>stain.Torso,
                3 when (loss&Report.LostLeftArm)==0=>stain.Left,
                4 when (loss&Report.LostRightArm)==0=>stain.Right,
                5 when (loss&Report.LostLeftLeg)==0=>stain.Legs,
                6 when (loss&Report.LostRightLeg)==0=>stain.Legs,_=>0
            };
            if(amount<=0){pixels[i]=default;continue;}
            float noise=pattern[i];
            float alpha=Math.Clamp((noise-.57f+.38f*amount)*6,0,1)*(float)Math.Sqrt(amount);
            pixels[i]=new Color32(61,4,6,(byte)(252*alpha));
        }
        return pixels;
    }

    internal void ShowSkin(Transform basis,Animator animator,SkinnedMeshRenderer? skin,ulong packed,Report loss)
    {
        if(packed==0 || skin==null || skin.sharedMesh==null){Hide();return;}
        if(target!=skin || bound!=skin.sharedMesh || root!=skin.rootBone ||
            (skin.sharedMaterial!=original && skin.sharedMaterial!=surface) ||
            (original!=null && original.HasProperty(BaseMap) && original.GetTexture(BaseMap)!=clean))
            Bind(basis,animator,skin);
        if(surface==null || mask==null || composite==null || blend==null || clean==null) return;
        // The high byte tracks freshness, not coverage. Never regenerate just for age.
        packed=ContactBlood.Coverage(packed);
        loss&=Report.Loss;
        if(baking==null)
        {
        if(composite.IsCreated() && removed==loss && (previous==packed || Time.time<next)) return;
        next=Time.time+.25f;
        var region=zones;
        var grain=pattern;
        var buffer=pixels;
        requested=packed;requestedLoss=loss;
        baking=Task.Run(()=>BlendPixels(region,grain,packed,loss,buffer));
        return;
        }
        if(!baking.IsCompleted) return;
        if(baking.IsFaulted){_=baking.Exception;baking=null;return;}
        baking=null;
        if(loss!=requestedLoss){next=0;return;}
        packed=requested;
        mask.SetPixels32(pixels);mask.Apply(false,false);
        // Rebuild from clean pixels, never from the previous wash. The UI shader
        // supplies straight-alpha blending into the RGB channels only.
        var active=RenderTexture.active;
        bool srgb=GL.sRGBWrite;
        try
        {
            GL.sRGBWrite=composite.sRGB;
            Graphics.Blit(clean,composite);
            Graphics.Blit(mask,composite,blend);
            composite.GenerateMips();
        }
        finally { RenderTexture.active=active;GL.sRGBWrite=srgb; }
        skin.sharedMaterial=surface;
        previous=packed;removed=loss;
    }

    internal void Close()
    {
        if(baking!=null){baking=null;pixels=new Color32[N*N];}
        // A wardrobe swap may already have replaced our material.
        if(target!=null && surface!=null && target.sharedMaterial==surface) target.sharedMaterial=original;
        if(surface!=null) {cleanMaterials.Remove(surface);Object.Destroy(surface);}
        if(blend!=null) Object.Destroy(blend);
        if(mask!=null) Object.Destroy(mask);
        if(composite!=null) { composite.Release(); Object.Destroy(composite); }
        bound=null;root=null;target=null;surface=null;mask=null;
        original=null;clean=null;blend=null;composite=null;
    }
}
