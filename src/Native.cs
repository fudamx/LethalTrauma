using System.Threading.Tasks;
using UnityEngine;
using Unity.Netcode;
using GameNetcodeStuff;
using System.Collections.Generic;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

namespace LethalTrauma;

internal static partial class Native
{
    private sealed class Entry
    {
        internal Packet packet;
        internal GameObject model=null!;
        internal bool part, bound, flying;
        internal Renderer[] visuals=System.Array.Empty<Renderer>();
        internal bool? visible;
        internal Vector3[]? vertices;
        internal bool grounded;
        internal Quaternion gripRotation;
        internal GrabbableObject? prop;
        internal Rigidbody? ball;
        internal JointMotion? joint;
        internal Transform? deck;
        internal Vector3 launch,landing,previousDeck;
        internal Quaternion initial,rest;
        internal float start, next;
        internal Item? item,original;
        internal bool enemies,grab;
        internal (Renderer renderer,bool off)[] renderers=System.Array.Empty<(Renderer,bool)>();
        internal (Collider collider,bool enabled)[] collisions=System.Array.Empty<(Collider,bool)>();
        internal ScanNodeProperties? scan;
        internal string title="",description="";
        internal int scrap;
    }
    private static readonly Dictionary<ulong,Entry> table=new();
    private static readonly List<ulong> dead=new();
    private static bool third;
    private static readonly List<Renderer> hidden=new();
    internal static void HideCrawlSleeves(PlayerControllerB player)=>Hide(player.thisPlayerModelArms);
    private static void Hide(Renderer? r)
    {
        if(r==null || r.forceRenderingOff)return;
        hidden.Add(r);r.forceRenderingOff=true;
    }
    private static readonly List<Renderer> headMeshes=new();
    private static Transform? currentVisor;
    private static readonly List<SkinnedMeshRenderer> offscreen=new();
    private static void TrackVisor(Transform? root)
    {
        if(ReferenceEquals(root,currentVisor)) return;
        foreach(var skin in offscreen)
            if(skin!=null) skin.updateWhenOffscreen=false;
        offscreen.Clear();
        currentVisor=root;
        gearSkin=null;
        gear.Clear();
        if(root==null) return;
        foreach(var skin in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            if(skin.updateWhenOffscreen) continue;
            skin.updateWhenOffscreen=true;
            offscreen.Add(skin);
        }
    }

    // Some replacement suits supply the tanks and helmet ring as separate
    // renderers. Only collect equipment on this avatar, never held props.
    static SkinnedMeshRenderer? gearSkin;
    static readonly List<Renderer> gear=new();
    static void HideGear(PlayerControllerB owner)
    {
        var skin=owner.thisPlayerModel;
        if(skin==null) return;
        if(gearSkin!=skin)
        {
            gearSkin=skin;
            gear.Clear();
            owner.GetComponentsInChildren(true,headMeshes);
            foreach(var r in headMeshes)
            {
                if(r==skin || r==owner.thisPlayerModelArms || r.transform==owner.localVisor) continue;
                string key=r.name.ToLowerInvariant();
                if(owner.localVisor!=null && r.transform.IsChildOf(owner.localVisor)) continue;
                if(MotionRules.Gear(key) && r.GetComponentInParent<GrabbableObject>()==null) gear.Add(r);
            }
            headMeshes.Clear();
        }
        foreach(var r in gear) Hide(r);
    }

    sealed class HeadSet
    {
        internal readonly List<Renderer> items=new();
        internal int count,frame;
    }
    static readonly Dictionary<Transform,HeadSet> heads=new();
    private static void HideHead(Transform? root,Transform? keep=null)
    {
        if(root==null) return;
        if(!heads.TryGetValue(root,out var cache) || cache.count!=root.childCount || Time.frameCount-cache.frame>=12)
        {
            if(cache==null) heads[root]=cache=new HeadSet();
            cache.count=root.childCount;cache.frame=Time.frameCount;
            root.GetComponentsInChildren(true,cache.items);
        }
        foreach(var r in cache.items)
            if(r!=null && r!=gearSkin && (keep==null || !r.transform.IsChildOf(keep)) &&
               r.GetComponentInParent<GrabbableObject>()==null) Hide(r);
        headMeshes.Clear();
    }
    static readonly FirstPersonSuit firstPerson=new();
    internal static string BodyStatus=>third?"F3":firstPerson.Status;
    private static Transform? view;
    private static Vector3 oldPos;
    private static SkinnedMeshRenderer? player,arms;
    private static ShadowCastingMode shadows;
    private static bool enabled,off;
    internal static bool Part(GrabbableObject? g)=>g!=null && table.TryGetValue(Cases.Id(g),out var e) && e.part;
    internal static bool Matches(PlayerControllerB p,ulong id)
    {
        int i=p.currentItemSlot;
        return p.ItemSlots!=null && (uint)i<(uint)p.ItemSlots.Length && AuditRules.Live(p.ItemSlots[i],id)
            && p.currentlyHeldObjectServer==p.ItemSlots[i];
    }
    internal static void Consume(PlayerControllerB p,ulong id)
    {
        if(Matches(p,id)) p.DestroyItemInSlot(p.currentItemSlot);
        else if(p.ItemSlots!=null)
            for(int i=0;i<p.ItemSlots.Length;i++)
                if(i!=p.currentItemSlot && AuditRules.Live(p.ItemSlots[i],id)) { p.DestroyItemInSlot(i); break; }
    }
    internal static bool Third=>third;
    internal static void Toggle()=>third=!third;
    internal static int LegacyAim(PlayerControllerB p)=>0;
    internal static bool Owns(GameObject model)=>model.GetComponentInParent<GrabbableObject>()!=null || model.GetComponent<Rigidbody>()!=null;
    internal static bool Free(GameObject model)
    {
        var g=model.GetComponentInParent<GrabbableObject>();
        return g!=null && !g.isHeld && !g.isPocketed && !g.isHeldByEnemy;
    }
    internal static ulong Create(Vector3 at)
    {
        var round=StartOfRound.Instance;
        foreach(var item in round.allItemsList.itemsList)
        {
            if(item==null || item.twoHanded || item.spawnPrefab==null) continue;
            var prefab=item.spawnPrefab;
            var prop=prefab.GetComponent<GrabbableObject>();
            if(prop==null || prop.GetType()!=typeof(PhysicsProp) || prefab.GetComponent<NetworkObject>()==null) continue;
            var clone=Object.Instantiate(prefab,at,Quaternion.identity,round.propsContainer);
            var net=clone.GetComponent<NetworkObject>();
            try
            {
                clone.GetComponent<GrabbableObject>().SetScrapValue(0);
                net.Spawn(true);
                return net.NetworkObjectId;
            }
            catch(System.Exception ex) { Debug.LogWarning(ex.Message); Object.Destroy(clone); }
        }
        return Cases.NoId;
    }
    internal static bool Reachable(ulong id,ulong number,Vector3 ignored)
    {
        var g=World.ObjectById(number);
        return g!=null && !g.isHeld && !g.heldByPlayerOnServer && !g.isHeldByEnemy && !g.isPocketed &&
            World.WithinReach(id,g.transform.position);
    }
    internal static void Remove(ulong number)
    {
        var g=World.ObjectById(number);
        if(g!=null && g.IsServer) g.NetworkObject.Despawn();
    }
    // CaseId is unused for Part messages. A set bit marks ship-local coordinates.
    internal static Packet PackLanding(Packet p)
    {
        var a=World.Player(p.Actor);
        var deck=StartOfRound.Instance.elevatorTransform;
        if(a!=null && deck!=null && (a.isInElevator || a.isInHangarShipRoom))
        {
            p.CaseId=1;
            p.Point=deck.InverseTransformPoint(p.Point);
        }
        return p;
    }
    internal static Packet UnpackLanding(Packet p)
    {
        var deck=StartOfRound.Instance.elevatorTransform;
        if(p.CaseId==1 && deck!=null) p.Point=deck.TransformPoint(p.Point);
        return p;
    }
    internal static void Register(Packet p,bool part)
    {
        var model=part?TraumaWorld.Model(p.Arg):World.Model(p.Arg);
        if(p.Peer==Cases.NoId) return;
        if(model==null) return;
        var e=new Entry {model=model,part=part,packet=p,start=Time.time};
        if(part && p.CaseId==1 && p.Stock==0)
        {
            e.deck=StartOfRound.Instance.elevatorTransform;
            if(e.deck!=null)
            {
                e.landing=e.deck.InverseTransformPoint(p.Point);
                e.launch=e.deck.InverseTransformPoint(model.transform.position);
                if((e.launch-e.landing).sqrMagnitude>9f || e.launch.y<e.landing.y+.14f)
                    e.launch=e.landing+Vector3.up*.48f;
                e.initial=Quaternion.Inverse(e.deck.rotation)*model.transform.rotation;
                var mesh=model.GetComponent<MeshFilter>();
                var axis=Vector3.up;
                float height=p.Data==4?.18f:.105f;
                var bounds=mesh!=null?mesh.sharedMesh.bounds:new Bounds();
                if(mesh!=null)
                {
                    var size=bounds.size;
                    axis=size.x>size.y && size.x>size.z?Vector3.right:size.z>size.y?Vector3.forward:Vector3.up;
                }
                e.rest=Quaternion.FromToRotation(e.initial*axis,p.Data%2==0?Vector3.left:Vector3.right)*e.initial;
                if(mesh!=null)
                {
                    float lowest=0;
                    foreach(var vertex in mesh.sharedMesh.vertices) lowest=Mathf.Min(lowest,(e.rest*vertex).y);
                    height=Mathf.Clamp(.012f-lowest,.09f,.35f);
                }
                e.landing.y+=height-(p.Data==4?.18f:.092f);
            }
        }
        table[p.Peer]=e;
        Bind(e);
    }
    private static void Bind(Entry e)
    {
        var p=e.packet;
        var g=World.ObjectById(p.Peer);
        if(g==null || g.itemProperties==null) return;
        e.prop=g; e.bound=true;
        e.visuals=e.model.GetComponentsInChildren<Renderer>(true);
        if(e.part && p.Data<4)
        {
            var filter=e.model.GetComponent<MeshFilter>();
            if(filter!=null)
            {
                var vertices=filter.sharedMesh.vertices;
                // Extract zeroes unused suit vertices. Skip them during all 41 settling passes.
                int count=0;
                foreach(var v in vertices) if(v.sqrMagnitude>0) vertices[count++]=v;
                System.Array.Resize(ref vertices,count);
                e.vertices=vertices;
            }
        }
        var item=Object.Instantiate(g.itemProperties);
        e.item=item;
        e.original=g.itemProperties;
        item.itemName=e.part?PanelLayout.Name((Limb)p.Data):MedicalKit.Name((Supply)p.Data);
        if(!e.part) item.itemIcon=SupplyImages.Get((Supply)p.Data);
        item.weight=1f+(e.part?5f:MedicalKit.BasePounds((Supply)p.Data))/105f;
        item.isScrap=false;
        item.twoHanded=false;
        item.disallowUtilitySlot=true;
        item.verticalOffset=e.part && p.Data==4?.18f:.09f;
        item.toolTips=e.part?System.Array.Empty<string>():new[]{MedicalKit.Name((Supply)p.Data)+" : [LMB]"};
        if(!e.part){item.positionOffset=Vector3.zero;item.rotationOffset=Vector3.zero;}
        g.itemProperties=item;
        e.enemies=g.grabbableToEnemies;
        e.grab=g.grabbable;
        e.collisions=System.Array.ConvertAll(g.GetComponentsInChildren<Collider>(true),c=>(c,c.enabled));
        e.renderers=System.Array.ConvertAll(g.GetComponentsInChildren<Renderer>(true),r=>(r,r.forceRenderingOff));
        g.grabbableToEnemies=false;
        foreach(var m in g.GetComponentsInChildren<Renderer>(true)) m.forceRenderingOff=true;
        var scan=g.GetComponentInChildren<ScanNodeProperties>(true);
        if(scan!=null) { e.scan=scan;e.title=scan.headerText;e.description=scan.subText;e.scrap=scan.scrapValue;scan.headerText=item.itemName; scan.subText=""; scan.scrapValue=0;}
        if(e.part && p.Stock==0 && !g.isHeld)
        {
            e.flying=true;
            g.grabbable=false;
            g.EnablePhysics(false);
            if(e.deck!=null)
            {
                e.previousDeck=e.deck.position;
                e.model.transform.position=e.deck.TransformPoint(e.launch);
            }
            var ball=e.model.AddComponent<Rigidbody>();
            e.ball=ball;
            Collider sphere;
            if(p.Data==4)
            {
                var helmet=e.model.AddComponent<SphereCollider>();
                helmet.radius=.176f;
                sphere=helmet;
            }
            else
            {
                var capsule=e.model.AddComponent<CapsuleCollider>();
                capsule.radius=.09f;
                capsule.height=p.Data<2?.83f:.68f;
                var mesh=e.model.GetComponent<MeshFilter>();
                if(mesh!=null)
                {
                    var bounds=mesh.sharedMesh.bounds;
                    capsule.center=bounds.center;
                    var size=bounds.size;
                    capsule.direction=size.y>=size.x && size.y>=size.z ? 1 : size.x>=size.z ? 0 : 2;
                    capsule.height=Mathf.Max(size.x,size.y,size.z);
                }
                sphere=capsule;
            }
            ball.mass=p.Data==4?3.5f:p.Data<2?5f:2.5f;
            ball.isKinematic=!g.IsServer;
            sphere.enabled=g.IsServer;
            if(rubber==null) rubber=new PhysicMaterial("LT rubber") {bounciness=.16f,dynamicFriction=.52f,staticFriction=.55f};
            sphere.sharedMaterial=rubber;
            e.model.layer=0;
            if(g.IsServer)
            {
                ball.collisionDetectionMode=CollisionDetectionMode.ContinuousDynamic;
                foreach(var other in StartOfRound.Instance.allPlayerScripts)
                    if(other!=null && other.thisController!=null) Physics.IgnoreCollision(sphere,other.thisController);
                var a=World.Player(p.Actor);
                if(a!=null)
                {
                    foreach(var col in a.GetComponentsInChildren<Collider>()) Physics.IgnoreCollision(sphere,col);

                    ball.angularDrag=.75f;
                    ball.maxAngularVelocity=22f;
                    ball.interpolation=RigidbodyInterpolation.Interpolate;
                    ball.velocity=Vector3.ClampMagnitude(a.thisController!=null?a.thisController.velocity:Vector3.zero,4f)
                        +a.transform.forward*.68f+a.transform.right*.33f+Vector3.up*.48f;
                    ball.angularVelocity=a.transform.right*2.1f+a.transform.forward*1.25f;
                    if(p.Data!=4)
                    {
                        float side=p.Data%2==0?-1f:1f;
                        ball.velocity=Vector3.ClampMagnitude(a.thisController!=null?a.thisController.velocity:Vector3.zero,e.deck!=null?1.5f:5f)+a.transform.right*side*1.65f+Vector3.up*.62f;
                        ball.angularVelocity=a.transform.forward*side*6f+a.transform.right*2f;
                    }
                }
            }
            if(g.IsServer)
            {
                var force=SeverRules.Decode(p.Detail.Low);
                if(force.sqrMagnitude>.0001f)
                    ball.velocity=force.normalized*Mathf.Clamp(2.4f+force.magnitude*.15f,2.4f,6f)+Vector3.up*.45f;
            }
            if(sphere is CapsuleCollider main && e.model.TryGetComponent<MeshFilter>(out var filter))
                e.joint=new JointMotion(filter.sharedMesh,ball,main,Trails.Socket(e.model),g.IsServer);
        }
        else Attach(e);
    }
    private static void Attach(Entry e)
    {
        var g=e.prop!;
        var t=e.model.transform;
        if(e.flying)
        {
            e.flying=false; e.joint?.End();e.joint=null;
            if(e.ball!=null) { e.ball.collisionDetectionMode=CollisionDetectionMode.Discrete; e.ball.isKinematic=true; Object.Destroy(e.ball); }
            var sphere=e.model.GetComponent<Collider>();
            if(sphere!=null){sphere.enabled=false;Object.Destroy(sphere);}
            if(e.deck!=null)
            {
                g.transform.SetParent(e.deck,true);
                g.isInElevator=true;
                g.isInShipRoom=true;
            }
            g.transform.position=t.position;
            g.reachedFloorTarget=true;
            g.startFallingPosition=g.targetFloorPosition=g.transform.localPosition;
            g.fallTime=1f;
            g.hasHitGround=true;
            g.EnablePhysics(true);
        }
        g.grabbable=true;
        t.SetParent(g.transform,true);
        t.localPosition=Vector3.zero;
        if(!e.part) t.localRotation=Quaternion.identity;
        e.gripRotation=t.localRotation;
        e.grounded=false;
    }
    internal static void Motion(Packet p)
    {
        if(!table.TryGetValue(p.Peer,out var e) || !e.flying || e.model==null || e.prop==null) return;
        var point=p.CaseId==1 && e.deck!=null?e.deck.TransformPoint(p.Point):p.Point;
        e.model.transform.SetPositionAndRotation(point,Quaternion.Euler(p.Data/10f,p.Arg/10f,(int)p.Actor/10f));
        e.joint?.Bend(p.Stock>>1);
        if((p.Stock&1)!=0) Attach(e);
    }
    internal static void Restore()
    {
        HeadMotion.UndoGuard();
        firstPerson.Restore();
        foreach(var r in hidden)if(r!=null)r.forceRenderingOff=false;
        hidden.Clear();
        if(view!=null) view.localPosition=oldPos;
        if(player!=null){ player.shadowCastingMode=shadows; player.enabled=enabled; }
        if(arms!=null) arms.forceRenderingOff=off;
        view=null; player=arms=null;
    }
    // The game disables individual renderers on PocketItem. An inactive
    // child can be skipped entirely when EquipItem enumerates the mesh list.
    static void Refresh(Entry e)
    {
        var g=e.prop!;
        var holder=g.playerHeldBy;
        bool current=holder==null || holder.currentlyHeldObjectServer==null || holder.currentlyHeldObjectServer==g;
        bool show=TraumaState.ShowProp(g.isPocketed,g.isHeld,current);
        if(e.visible!=show || g.isHeld)
        {
            if(!e.model.activeSelf) e.model.SetActive(true);
            foreach(var r in e.visuals)
                if(r!=null && r.enabled!=show) r.enabled=show;
            e.visible=show;
        }
        if(g.isHeld || g.isPocketed || !g.reachedFloorTarget)
        {
            if(e.grounded) { e.model.transform.localPosition=Vector3.zero; e.model.transform.localRotation=e.gripRotation; }
            e.grounded=false;
            return;
        }
        if(!show || e.grounded || e.vertices==null || e.vertices.Length==0) return;
        var t=e.model.transform;
        var up=Vector3.up;
        int mask=StartOfRound.Instance.collidersAndRoomMaskAndDefault;
        RaycastHit hit=default;
        float nearest=1.1f;
        foreach(var candidate in Physics.RaycastAll(g.transform.position+up*.22f,-up,nearest,mask,QueryTriggerInteraction.Ignore))
        {
            if(candidate.distance>=nearest || candidate.normal.y<.55f || candidate.transform.IsChildOf(g.transform)
                || candidate.collider.GetComponentInParent<GrabbableObject>()!=null) continue;
            nearest=candidate.distance;hit=candidate;
        }
        if(hit.collider==null) return;
        // Settle a bent limb on its actual support plane instead of the
        // bounding capsule. Minimize thickness about both horizontal axes.
        var rot=t.rotation;
        var scale=t.lossyScale;
        float Height(Quaternion q,out float bottom)
        {
            var axis=Vector3.Scale(Quaternion.Inverse(q)*hit.normal,scale);
            float top=float.MinValue;
            bottom=float.MaxValue;
            foreach(var point in e.vertices)
            {
                float h=Vector3.Dot(axis,point);
                bottom=Mathf.Min(bottom,h);top=Mathf.Max(top,h);
            }
            return top-bottom;
        }
        float best=Height(rot,out float low);
        foreach(float angle in new[]{45f,22.5f,11.25f,5.625f,2.8f})
        {
            var start=rot;
            for(int x=-1;x<=1;x++) for(int z=-1;z<=1;z++)
            {
                if(x==0 && z==0) continue;
                var q=Quaternion.Euler(x*angle,0,z*angle)*start;
                var extent=Height(q,out var baseY);
                if(extent<best){best=extent;rot=q;low=baseY;}
            }
        }
        t.SetPositionAndRotation(hit.point+hit.normal*(.004f-low),rot);
        e.grounded=true;
    }

    internal static void Tick(PlayerControllerB? owner,TraumaState body,FieldSession field)
    {
        dead.Clear();
        foreach(var row in table)
        {
            var e=row.Value;
            if(!e.bound && e.model!=null && Time.time-e.start<15f) {Bind(e);continue;}
            if(e.prop==null || !e.prop.IsSpawned || e.model==null) {dead.Add(row.Key);continue;}
            if(!e.flying)
            {
                Refresh(e);
                if(!e.part && e.packet.Data==(int)Supply.Stretcher && e.prop.playerHeldBy!=null &&
                    (field.Mode(e.prop.playerHeldBy.actualClientId) is Rescue.Litter or Rescue.Stretcher || field.Unfolded(e.prop.playerHeldBy.actualClientId)))
                    foreach(var renderer in e.visuals) if(renderer!=null) renderer.enabled=false;
                continue;
            }
            if(!e.prop.IsServer)
            {
                if(Time.time-e.start>4f)
                {
                    if(e.deck!=null) e.model.transform.SetPositionAndRotation(e.deck.TransformPoint(e.landing),e.deck.rotation*e.rest);
                    else e.model.transform.position=e.packet.Point;
                    Attach(e);
                }
                continue;
            }
            var t=e.model.transform;
            var deckDelta=Vector3.zero;
            var target=e.packet.Point;
            if(e.deck!=null)
            {
                var shift=e.deck.position-e.previousDeck;
                deckDelta=shift;e.previousDeck=e.deck.position;
                if(e.ball!=null && shift.sqrMagnitude>0) e.ball.position+=shift;
                target=e.deck.TransformPoint(e.landing);
            }
            int angle=e.joint?.Step(deckDelta)??0;
            if(Time.time<e.next) continue;
            bool escaped=t.position.y<target.y-(e.deck==null?1.6f:.16f) ||
                (t.position-target).sqrMagnitude>(e.deck==null?100f:12.25f);
            if(escaped)
            {
                t.position=target;
                if(e.deck!=null) t.rotation=e.deck.rotation*e.rest;
            }
            var rot=t.eulerAngles;
            bool stop=escaped || Time.time-e.start>3.1f || (Time.time-e.start>1 && e.ball!=null && e.ball.IsSleeping());
            field.Motion(new Packet {Op=Op.Motion,Peer=row.Key,CaseId=e.deck==null?0UL:1UL,Point=e.deck==null?t.position:e.deck.InverseTransformPoint(t.position),Data=(int)(rot.x*10),Arg=(int)(rot.y*10),Actor=(ulong)(rot.z*10),Stock=(angle<<1)|(stop?1:0)});
            e.next=Time.time+.033f;
            if(stop) Attach(e);
        }
        foreach(var id in dead)
        {
            var e=table[id];e.joint?.End();
            RestoreItem(e);
            if(e.model!=null)
            {
                if(e.part) TraumaWorld.Release(e.packet.Arg,e.model);
                else TraumaWorld.DisposeModel(e.model);
            }
            table.Remove(id);
        }
        // Bake before disabling the local renderers, including the first frame of a new loss.
        if(third && owner!=null && owner.IsOwner && !body.Terminal && owner.gameplayCamera!=null) Visor.Body(owner);
        TrackVisor(owner!=null && owner.IsOwner && !third?owner.localVisor:null);
        if(owner!=null && owner.IsOwner)
        {
            if(third)
            {
                Hide(owner.thisPlayerModel);Hide(owner.thisPlayerModelLOD1);Hide(owner.thisPlayerModelLOD2);
                HideHead(owner.headCostumeContainerLocal);
                HideHead(owner.localVisor);
            }
            else if(firstPerson.Apply(owner,body))
            {
                HideGear(owner);
                // Some suits nest the actual glass below a costume container.
                HideHead(owner.headCostumeContainerLocal,owner.localVisor);
                HideHead(owner.headCostumeContainer,owner.localVisor);
                HideHead(owner.playerGlobalHead,owner.localVisor);
            }
        }
        if(!third || owner==null || !owner.IsOwner || body.Terminal || owner.gameplayCamera==null) return;
        view=owner.gameplayCamera.transform;
        oldPos=view.localPosition;
        Vector3 dir=-view.forward+Vector3.up*.16f;
        float range=Physics.SphereCast(view.position,.15f,dir.normalized,out var hit,3f,StartOfRound.Instance.collidersAndRoomMaskAndDefault,QueryTriggerInteraction.Ignore)?Mathf.Max(0,hit.distance-.12f):3f;
        view.position+=dir.normalized*range;
        player=owner.thisPlayerModel; arms=owner.thisPlayerModelArms;
        if(player!=null){shadows=player.shadowCastingMode;enabled=player.enabled;player.enabled=false;}
        if(arms!=null){off=arms.forceRenderingOff;arms.forceRenderingOff=true;}
    }
    static void RestoreItem(Entry e)
    {
        var g=e.prop;
        if(g!=null && e.item!=null && g.itemProperties==e.item)
        {
            g.itemProperties=e.original;
            g.grabbableToEnemies=e.enemies;
            g.grabbable=e.grab;
            foreach(var (renderer,off) in e.renderers) if(renderer!=null) renderer.forceRenderingOff=off;
            if(e.flying) foreach(var (collider,on) in e.collisions) if(collider!=null) collider.enabled=on;
            if(e.scan!=null){e.scan.headerText=e.title;e.scan.subText=e.description;e.scan.scrapValue=e.scrap;}
        }
        if(e.item!=null) Object.Destroy(e.item);
    }
    static PhysicMaterial? rubber;
    internal static void Clear()
    {
        firstPerson.Close();
        TrackVisor(null);
        heads.Clear();gear.Clear();gearSkin=null;
        if(rubber!=null) Object.Destroy(rubber);
        rubber=null;
        Restore();
        third=false;
        foreach(var e in table.Values)
        {
            e.joint?.End();
            RestoreItem(e);
        }
        table.Clear();
    }
}

// Applied after the animator, crawl IK and camera effects. Every override is
// reversible before the next animation update, including on an F3 transition.
internal sealed class FirstPersonSuit
{
    readonly List<Material> slots=new();
    Material[] materials=System.Array.Empty<Material>();
    SkinnedMeshRenderer? bound,active,copy;
    Mesh? source,filtered;
    Transform? root;
    Camera? eyeCamera;
    Report removed;
    int[][]? faces;
    readonly List<SkinnedMeshRenderer> bodies=new();
    readonly List<SkinnedMeshRenderer> candidates=new();
    readonly List<(SkinnedMeshRenderer renderer,ShadowCastingMode mode)> suppressed=new();
    internal string Status=>active==null?"Body inactive":$"{active.name} | local copy";

    void CollectBodies(PlayerControllerB owner)
    {
        bodies.Clear();
        owner.GetComponentsInChildren(true,candidates);
        foreach(var r in candidates)
        {
            if(r==copy || r==owner.thisPlayerModelArms || r.sharedMesh==null) continue;
            if(r==bound || r==owner.thisPlayerModelLOD1 || r==owner.thisPlayerModelLOD2 ||
                (root!=null && r.rootBone==root && (r.sharedMesh==source ||
                    r.sharedMesh.vertexCount==source!.vertexCount)))
                bodies.Add(r);
        }
        candidates.Clear();
    }

    void BeginCamera(ScriptableRenderContext context,Camera camera)
    {
        bool local=active!=null && camera==eyeCamera && !Native.Third;
        if(copy!=null) copy.enabled=local && faces==null;
        if(!local) return;
        foreach(var r in bodies)
        {
            if(r==null || r.shadowCastingMode==ShadowCastingMode.ShadowsOnly) continue;
            suppressed.Add((r,r.shadowCastingMode));
            r.shadowCastingMode=ShadowCastingMode.ShadowsOnly;
        }
    }

    void EndCamera(ScriptableRenderContext context,Camera camera)
    {
        if(camera==eyeCamera) RestoreBodies();
    }

    void RestoreBodies()
    {
        if(copy!=null) copy.enabled=false;
        foreach(var entry in suppressed)
            if(entry.renderer!=null) entry.renderer.shadowCastingMode=entry.mode;
        suppressed.Clear();
    }

    void ReleaseCopy()
    {
        RestoreBodies();
        bodies.Clear();
        RenderPipelineManager.beginCameraRendering-=BeginCamera;
        RenderPipelineManager.endCameraRendering-=EndCamera;
        if(copy!=null){copy.enabled=false;Object.Destroy(copy.gameObject);}
        if(faces!=null && filtered!=null) Object.Destroy(filtered);
        foreach(var mesh in variants.Values) if(mesh!=null) Object.Destroy(mesh);
        variants.Clear();nextVariant=0;pendingVariant=null;topology=null;
        cachedWeights=System.Array.Empty<BoneWeight>();
        copy=null;filtered=null;faces=null;bound=null;source=null;root=null;
        slots.Clear();materials=System.Array.Empty<Material>();
    }

    // Bake twice with identical poses. Translating only the equipment bones
    // of the probe by one unit measures their summed skinning influence even
    // when the imported mesh has Read/Write disabled.
    float[] Probe(Transform[] bones,bool[] hide)
    {
        var temp=new Mesh();
        var replacements=(Transform[])bones.Clone();
        var probes=new List<Transform>();
        try
        {
            copy!.BakeMesh(temp);
            var baseline=temp.vertices;
            var delta=copy.transform.TransformVector(Vector3.right);
            for(int i=0;i<bones.Length;i++)
            {
                if(!hide[i] || bones[i]==null) continue;
                var bone=bones[i];
                var probe=new GameObject("LT weight probe").transform;
                probes.Add(probe);
                probe.SetParent(bone.parent,false);
                probe.localScale=bone.localScale;
                probe.SetPositionAndRotation(bone.position+delta,bone.rotation);
                replacements[i]=probe;
            }
            copy.bones=replacements;
            copy.BakeMesh(temp);
            var moved=temp.vertices;
            var weights=new float[baseline.Length];
            for(int i=0;i<weights.Length;i++) weights[i]=moved[i].x-baseline[i].x>.00001f?1:0;
            return weights;
        }
        finally
        {
            copy!.bones=bones;
            foreach(var probe in probes) Object.Destroy(probe.gameObject);
            Object.Destroy(temp);
        }
    }

    readonly Dictionary<Report,Mesh> variants=new();
    BoneWeight[] cachedWeights=System.Array.Empty<BoneWeight>();
    int nextVariant;
    bool[] HiddenBones(SkinnedMeshRenderer skin,Transform[] bones,Report loss)
    {
        var hide=new bool[bones.Length];
        for(int i=0;i<bones.Length;i++)
        {
            for(var node=bones[i];node!=null && node!=root && node!=skin.transform;node=node.parent)
            {
                var name=node.name.ToLowerInvariant();
                if(MotionRules.ArmBone(name) || MotionRules.EquipmentBone(name)){hide[i]=true;break;}
                for(int limb=0;limb<4;limb++)
                    if((loss&TraumaState.Flag((Limb)limb))!=0 && BoneNames.Match(name,(Limb)limb))
                        hide[i]=true;
                if(hide[i]) break;
            }
        }

        return hide;
    }
    static float[] Weights(BoneWeight[] skinning,bool[] hide,bool[]? pack)
    {
            var weight=new float[skinning.Length];
            float Part(int i,float value)=>(uint)i<(uint)hide.Length && hide[i]?value:0;
            for(int i=0;i<weight.Length;i++)
            {
                if(pack!=null && pack[i]){weight[i]=1;continue;}
                var w=skinning[i];
                weight[i]=Part(w.boneIndex0,w.weight0)+Part(w.boneIndex1,w.weight1)
                    +Part(w.boneIndex2,w.weight2)+Part(w.boneIndex3,w.weight3);
            }
            return weight;
    }
    Task<int[][]>? pendingVariant;
    Report pendingLoss;
    int[][]? topology;
    void BuildVariant(SkinnedMeshRenderer skin,Transform[] bones,Report loss)
    {
        var hide=HiddenBones(skin,bones,loss);
        float[] weight;
        if(source!.isReadable && cachedWeights.Length>0)
        {
            var skinning=cachedWeights;
            filtered=Object.Instantiate(source);
            // The vanilla metarig bends its top spine forward during look-down.
            // Recess just the local collar, tapering to zero at the hips. Work
            // in bind space so re-binding during crouch uses the same offsets.
            var bind=filtered.bindposes;
            for(int i=0;i<bind.Length && i<bones.Length;i++)
            {
                if(bones[i]==null) continue;
                var shift=bones[i].name switch
                {
                    "spine.003"=>new Vector3(0,-.124f,-.193f),
                    "spine.002"=>new Vector3(0,-.003f,-.184f),
                    "spine.001"=>new Vector3(0,-.021f,-.102f),
                    "spine"=>new Vector3(0,-.008f,-.031f),
                    _=>Vector3.zero
                };
                if(shift!=Vector3.zero) bind[i]=Matrix4x4.Translate(shift)*bind[i];
            }
            filtered.bindposes=bind;
            var pack=Rig.PackVertices(source);
            weight=Weights(skinning,hide,pack);
        }
        else
        {
            weight=Probe(bones,hide);
            filtered=new Mesh{indexFormat=source.indexFormat};
            filtered.MarkDynamic();
            skin.BakeMesh(filtered);
            faces=new int[filtered.subMeshCount][];
        }
        filtered.name="LT first person suit";
        for(int sub=0;sub<filtered.subMeshCount;sub++)
        {
            var indices=filtered.GetTriangles(sub);
            var kept=MotionRules.SuitFaces(indices,weight);
            if(faces!=null) faces[sub]=kept;
            filtered.SetTriangles(kept,sub,false);
        }

    }
    void WarmVariant(SkinnedMeshRenderer skin)
    {
        if(faces!=null || copy==null || filtered==null || source==null || !source.isReadable) return;
        if(pendingVariant!=null)
        {
            if(!pendingVariant.IsCompleted) return;
            var done=pendingVariant;pendingVariant=null;
            if(done.IsFaulted){_=done.Exception;return;}
            if(variants.ContainsKey(pendingLoss)) return;
            var mesh=Object.Instantiate(filtered);
            var triangles=done.Result;
            for(int i=0;i<triangles.Length;i++) mesh.SetTriangles(triangles[i],i,false);
            variants[pendingLoss]=mesh;
            return;
        }
        if(nextVariant>=16) return;
        pendingLoss=(Report)(((15-nextVariant++)<<8)&(int)Report.Loss);
        if(variants.ContainsKey(pendingLoss)) return;
        if(topology==null)
        {
            topology=new int[source.subMeshCount][];
            for(int i=0;i<topology.Length;i++) topology[i]=source.GetTriangles(i);
        }
        var indices=topology;
        var hidden=HiddenBones(skin,copy.bones,pendingLoss);
        var pack=Rig.PackVertices(source);
        var bones=cachedWeights;
        pendingVariant=Task.Run(()=>
        {
            var weights=Weights(bones,hidden,pack);
            var result=new int[indices.Length][];
            for(int i=0;i<indices.Length;i++) result[i]=MotionRules.SuitFaces(indices[i],weights);
            return result;
        });
    }

    void Bind(SkinnedMeshRenderer skin,Report loss)
    {
        ReleaseCopy();
        bound=skin;source=skin.sharedMesh;root=skin.rootBone;removed=loss;
        var bones=skin.bones;
        copy=new GameObject("LT local suit").AddComponent<SkinnedMeshRenderer>();
        copy.enabled=false;
        copy.shadowCastingMode=ShadowCastingMode.Off;
        copy.updateWhenOffscreen=true;
        copy.transform.SetParent(skin.transform,false);
        copy.sharedMesh=source;copy.rootBone=root;copy.bones=bones;
        copy.localBounds=skin.localBounds;
        copy.quality=skin.quality;

        cachedWeights=source.isReadable?source.boneWeights:System.Array.Empty<BoneWeight>();
        BuildVariant(skin,bones,loss);
        if(faces==null)
        {
            variants[loss]=filtered!;
            copy.sharedMesh=filtered;
        }
        RenderPipelineManager.beginCameraRendering+=BeginCamera;
        RenderPipelineManager.endCameraRendering+=EndCamera;
    }

    void Draw(PlayerControllerB owner,SkinnedMeshRenderer skin,Camera cam)
    {
        eyeCamera=cam;
        var arms=owner.thisPlayerModelArms;
        int layer=arms!=null?arms.gameObject.layer:skin.gameObject.layer;
        if((cam.cullingMask&(1<<layer))==0)
        {
            for(layer=0;layer<32 && (cam.cullingMask&(1<<layer))==0;layer++) {}
            if(layer==32) return;
        }
        copy!.gameObject.layer=layer;
        skin.GetSharedMaterials(slots);
        bool changed=slots.Count!=materials.Length;
        for(int i=0;!changed && i<slots.Count;i++) changed=slots[i]!=materials[i];
        if(changed)
        {
            materials=slots.ToArray();
            copy.sharedMaterials=materials;
        }
        if(faces==null)
        {
            for(int i=0;i<source!.blendShapeCount;i++)
                copy.SetBlendShapeWeight(i,skin.GetBlendShapeWeight(i));
            return;
        }
        // Unreadable assets retain their native skinning. Reuse the same
        // snapshot and index lists, and submit only to the owner's camera.
        skin.BakeMesh(filtered);
        for(int sub=0;sub<faces.Length;sub++)
        {
            filtered!.SetTriangles(faces[sub],sub,false);
            if(materials.Length==0 || faces[sub].Length==0) continue;
            var mat=materials[Mathf.Min(sub,materials.Length-1)];
            if(mat!=null) Graphics.DrawMesh(filtered,skin.transform.localToWorldMatrix,mat,layer,cam,sub,null,ShadowCastingMode.Off,true);
        }
    }

    internal bool Apply(PlayerControllerB owner,TraumaState body)
    {
        var skin=owner.thisPlayerModel;
        var camera=owner.gameplayCamera;
        if(!MotionRules.FirstPerson(owner.IsOwner,Native.Third,owner.isPlayerControlled && !owner.isPlayerDead,
            body.Terminal || body.Carried || body.OnCot || body.Life.Down) || skin==null || skin.sharedMesh==null || camera==null)
            return false;
        var loss=(body.State()&Report.Loss)|TraumaState.Covered(body.Prosthetics);
        if(bound==skin && root==skin.rootBone && source==skin.sharedMesh && copy!=null &&
           removed!=loss && variants.TryGetValue(loss,out var variant))
        {
            removed=loss;filtered=variant;copy.sharedMesh=variant;
        }
        if(bound!=skin || root!=skin.rootBone || source!=skin.sharedMesh || removed!=loss || copy==null)
        {
            Bind(skin,loss);
            CollectBodies(owner);
        }
        else WarmVariant(skin);
        active=skin;
        Draw(owner,skin,camera);
        return true;
    }

    internal void Restore()
    {
        RestoreBodies();
        active=null;eyeCamera=null;
    }

    internal void Close()
    {
        Restore();
        ReleaseCopy();
    }
}
