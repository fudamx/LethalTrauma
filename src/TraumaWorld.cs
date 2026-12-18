using System.Threading.Tasks;
using System.Collections.Generic;
using GameNetcodeStuff;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LethalTrauma;

internal static class TraumaWorld
{
    private sealed class Piece
    {
        internal GameObject Model = null!;
        internal ulong Owner, Holder = Cases.NoId;
        internal Limb Limb;
        internal Vector3 Start, End;
        internal Quaternion Facing;
        internal float Born;
        internal bool Hidden;
    }

    private static readonly Dictionary<int,Piece> pieces = new();
    private static int Mask => StartOfRound.Instance.collidersAndRoomMaskAndDefault;
    private static float Radius(Limb part) => part == Limb.Head ? .18f : .092f;

    internal static bool CanMove(ulong id)
    {
        var p = World.Player(id);
        return p != null && !p.isClimbingLadder && !p.inSpecialInteractAnimation && !p.inVehicleAnimation;
    }

    internal static bool Together(ulong carrier, ulong passenger)
    {
        var a = World.Player(carrier);
        var b = World.Player(passenger);
        return a != null && b != null && a.isInsideFactory == b.isInsideFactory &&
            (a.transform.position-b.transform.position).sqrMagnitude < 16f;
    }

    private static readonly Dictionary<ulong,GameObject> stretchers=new();
    internal static void HideStretcher(ulong patient)
    {
        if(stretchers.TryGetValue(patient,out var obj) && obj!=null) Object.Destroy(obj);
        stretchers.Remove(patient);
    }
    internal static void DrawStretcher(ulong id,Vector3 centre,Quaternion rotation,float length)
    {
        if(!stretchers.TryGetValue(id,out var frame) || frame==null)
        {
            frame=new GameObject("LT rescue stretcher");
            stretchers[id]=frame;
            World.Part(frame,PrimitiveType.Cube,Vector3.zero,new Vector3(.66f,.035f,1.8f),0xCF6526);
            foreach(float sign in new[]{-1f,1f})
            {
                World.Part(frame,PrimitiveType.Cube,new Vector3(sign*.35f,.018f,0),new Vector3(.045f,.055f,2.18f),0x9DA19E);
                World.Part(frame,PrimitiveType.Cube,new Vector3(0,.026f,sign*.5f),new Vector3(.67f,.014f,.1f),0x313336);
                foreach(float end in new[]{-1f,1f})
                    World.Part(frame,PrimitiveType.Cube,new Vector3(sign*.35f,.018f,end*.99f),new Vector3(.06f,.07f,.2f),0x191B1D);
            }
        }
        frame.transform.SetPositionAndRotation(centre,rotation);
        frame.transform.localScale=new Vector3(1,1,Mathf.Clamp(length/2.1f,.88f,1.3f));
    }

    internal static Vector3 Position(Transform lead,Rescue mode,PlayerControllerB? other)
    {
        if(mode==Rescue.Stretcher && other!=null) return (lead.position+other.transform.position)*.5f;
        if(mode==Rescue.Support) return lead.position+lead.right*.64f;
        return lead.position-lead.forward*(mode==Rescue.Litter?1.33f:mode==Rescue.Drag?1.18f:.83f);
    }

    internal static bool Follow(PlayerControllerB rider, ulong carrier,Rescue mode,ulong second)
    {
        var a = World.Player(carrier);
        var c = rider.thisController;
        if (a == null || c == null || !c.enabled) return false;
        bool strapped=mode is Rescue.Litter or Rescue.Stretcher;
        if(!strapped && !Together(carrier,rider.actualClientId)) return false;
        // The owner continues to send the regular movement updates. Move the
        // collider behind the rescuer using collision-aware controller motion.
        var helper=second==Cases.NoId?null:World.Player(second);
        if(mode==Rescue.Stretcher && helper==null) return false;
        var target=Position(a.transform,mode,helper);
        if(strapped)
        {
            if(a.isClimbingLadder) target=a.transform.position-a.transform.forward*.45f;
            if(a.inVehicleAnimation) target=a.transform.position-a.transform.forward*.84f+Vector3.up*.15f;
            // A patient beamed independently to the ship must not be pulled back outside.
            if(rider.isInHangarShipRoom && !a.isInHangarShipRoom &&
                (a.transform.position-rider.transform.position).sqrMagnitude>16) return false;
            if(a.isInsideFactory!=rider.isInsideFactory || (a.transform.position-rider.transform.position).sqrMagnitude>16 ||
                a.isInHangarShipRoom && !rider.isInHangarShipRoom && (target-rider.transform.position).sqrMagnitude>6)
            {
                rider.isInsideFactory=a.isInsideFactory;
                rider.isInElevator=a.isInElevator;
                rider.isInHangarShipRoom=a.isInHangarShipRoom;
                rider.TeleportPlayer(a.transform.position);
                return true;
            }
            if(Physics.SphereCast(a.transform.position+Vector3.up*.55f,.23f,
                (target-a.transform.position).normalized,out var wall,Vector3.Distance(target,a.transform.position),
                Mask,QueryTriggerInteraction.Ignore))
                target=Vector3.MoveTowards(a.transform.position,target,Mathf.Max(0,wall.distance-.05f));
        }
        Vector3 delta = target - rider.transform.position;
        c.Move(Vector3.ClampMagnitude(delta, 8.5f * Time.deltaTime));
        return true;
    }

    internal static Vector3 Landing(ulong owner, Limb part)
    {
        var p = World.Player(owner)!;
        float side = part == Limb.Head ? .1f : ((int)part % 2 == 0 ? -.66f : .66f);
        var origin = p.transform.position + Vector3.up*.83f;
        var offset = p.transform.right*side + p.transform.forward*(part == Limb.Head ? 1.05f :
            (int)part < 2 ? .4f : -.32f);
        if (Physics.SphereCast(origin,.15f,offset.normalized,out var wall,offset.magnitude,Mask, QueryTriggerInteraction.Ignore))
            offset = offset.normalized * Mathf.Max(0,wall.distance-.06f);
        if (p.isInElevator || p.isInHangarShipRoom)
        {
            // A missed cast at a threshold must not put a limb underneath the hull.
            if(Physics.Raycast(origin+offset,Vector3.down,out var deckHit,1.15f,Mask,QueryTriggerInteraction.Ignore)
                && deckHit.normal.y>.65f)
                return deckHit.point+Vector3.up*Radius(part);
            return p.transform.position+Vector3.up*Radius(part);
        }
        if (Physics.Raycast(origin+offset, Vector3.down, out var hit, 3f, Mask, QueryTriggerInteraction.Ignore))
            return hit.point + Vector3.up*Radius(part);
        return p.transform.position + Vector3.up*Radius(part);
    }

    // Snapshot the posed suit before hiding the lost bones. Keep the source UVs
    // and submeshes. Some Unity builds strip CPU-readable skin weight buffers.
    sealed class Layout
    {
        internal bool[] selected=null!;
        internal int[][] surfaces=null!;
        internal SuitEdges seams=null!;
    }
    static readonly Dictionary<(Mesh,Limb),Layout> layouts=new();
    static readonly Stack<GameObject> ready=new();
    static readonly Stack<Mesh> buffers=new();
    static GameObject Shell()
    {
        var obj=new GameObject("LT spare");
        obj.SetActive(false);
        obj.AddComponent<MeshFilter>();
        obj.AddComponent<MeshRenderer>();
        return obj;
    }
    static Task<Layout?[]>? preparing;
    static Mesh? preparingSource;
    static int[][] Indices(Mesh mesh)
    {
        var result=new int[mesh.subMeshCount][];
        for(int i=0;i<result.Length;i++) result[i]=mesh.GetTriangles(i);
        return result;
    }
    static Layout? Partition(Report[] labels,Vector3[] vertices,int[][] indices,Report flag)
    {
        var faces=new int[indices.Length][];
        var used=new bool[vertices.Length];
        var cuts=new bool[vertices.Length];
        int total=0;
        for(int sub=0;sub<faces.Length;sub++)
        {
            var tris=indices[sub];
            var kept=new List<int>();
            for(int i=0;i<tris.Length;i+=3)
            {
                int a=tris[i],b=tris[i+1],c=tris[i+2];
                if(labels[a]!=flag || labels[b]!=flag || labels[c]!=flag)
                {
                    cuts[a]=cuts[b]=cuts[c]=true;
                    continue;
                }
                kept.Add(a);kept.Add(b);kept.Add(c);
                used[a]=used[b]=used[c]=true;
            }
            faces[sub]=kept.ToArray();
            total+=kept.Count;
        }
        if(total<36) return null;
        return new Layout{surfaces=faces,selected=used,seams=new SuitEdges(vertices,faces,cuts)};
    }
    static void FinishPreparation()
    {
        var done=preparing;
        if(done==null || !done.IsCompleted) return;
        preparing=null;
        var source=preparingSource;
        preparingSource=null;
        if(done.IsFaulted){_=done.Exception;return;}
        if(source==null) return;
        var results=done.Result;
        for(int i=0;i<results.Length && layouts.Count<64;i++)
            if(results[i] is Layout layout && !layouts.ContainsKey((source,(Limb)i)))
                layouts[(source,(Limb)i)]=layout;
    }
    internal static void Prepare(PlayerControllerB player,Limb limb)
    {
        Prune(ready);
        Prune(buffers);
        if(AuditRules.NeedWarm(buffers.Count)) buffers.Push(new Mesh());
        var skin=player.thisPlayerModel;
        if(limb==Limb.LeftLeg && skin!=null && skin.sharedMesh!=null && skin.sharedMesh.isReadable &&
            !layouts.ContainsKey((skin.sharedMesh,limb)) && preparing==null)
        {
            var baked=buffers.Peek();
            Rig.Bake(skin,baked);
            var vertices=baked.vertices;
            var labels=Rig.Classify(skin,player.playerBodyAnimator,vertices);
            var indices=Indices(baked);
            preparingSource=skin.sharedMesh;
            preparing=Task.Run(()=>
            {
                var readyLayouts=new Layout?[5];
                for(int i=0;i<readyLayouts.Length;i++)
                    readyLayouts[i]=Partition(labels,vertices,indices,TraumaState.Flag((Limb)i));
                return readyLayouts;
            });
        }
        if(AuditRules.NeedWarm(ready.Count)) ready.Push(Shell());
    }
    static void Prune<T>(Stack<T> pool) where T:UnityEngine.Object
    {
        foreach(var entry in pool)
        {
            if(entry!=null) continue;
            var copy=pool.ToArray();
            pool.Clear();
            foreach(var value in copy) if(value!=null) pool.Push(value);
            break;
        }
    }
    // A native pickup can outlive its visual. Only detached, settled shells
    // without physics components may be used for another network object.
    internal static void Release(int id,GameObject model)
    {
        if(pieces.TryGetValue(id,out var old) && old.Model==model) pieces.Remove(id);
        if(ready.Count>=8 || model.transform.childCount!=0 || model.GetComponent<Rigidbody>()!=null ||
           model.GetComponent<Collider>()!=null || !model.TryGetComponent<MeshFilter>(out var filter) || filter.sharedMesh==null)
        {DisposeModel(model);return;}
        Plugin.Instance?.trails.Forget(model.transform);
        model.SetActive(false);
        model.transform.SetParent(null,false);
        model.transform.localScale=Vector3.one;
        model.layer=0;
        var renderer=model.GetComponent<MeshRenderer>();
        renderer.forceRenderingOff=false;renderer.enabled=true;
        if(buffers.Count<8) buffers.Push(filter.sharedMesh);
        else Object.Destroy(filter.sharedMesh);
        filter.sharedMesh=null;
        ready.Push(model);
    }
    internal static void DisposeModel(GameObject model)
    {
        var filter=model.GetComponent<MeshFilter>();
        if(filter!=null && filter.sharedMesh!=null)
        {
            var mesh=filter.sharedMesh;
            filter.sharedMesh=null;
            if(buffers.Count<8 && model.name.StartsWith("LT_")) buffers.Push(mesh);
            else Object.Destroy(mesh);
        }
        Object.Destroy(model);
    }
    private static bool Snapshot(GameObject model,PlayerControllerB p,Limb limb)
    {
        foreach(bool geometric in new[]{false,true})
        foreach(var skin in new[]{p.thisPlayerModel,p.thisPlayerModelLOD1,p.thisPlayerModelLOD2})
        {
            if(skin==null || !Extract(model,p.transform,p.playerBodyAnimator,limb,skin,geometric)) continue;
            Debug.Log($"[LT part] {limb} from {skin.name}, geometric={geometric || !skin.sharedMesh.isReadable}");
            return true;
        }
        return false;
    }

    internal static bool Extract(GameObject model,Transform root,Animator animator,Limb limb,SkinnedMeshRenderer skin,bool geometric)
    {
        if(skin==null || skin.sharedMesh==null) return false;
        while(buffers.Count>0 && buffers.Peek()==null) buffers.Pop();
        var mesh=buffers.Count>0?buffers.Pop():new Mesh();
        try
        {
            Rig.Bake(skin,mesh);
            var vertices=mesh.vertices;
            var key=(skin.sharedMesh,limb);
            bool cache=!geometric && skin.sharedMesh.isReadable;
            if(!cache || !layouts.TryGetValue(key,out var layout))
            {
                var labels=Rig.Classify(skin,animator,vertices,geometric);
                var flag=TraumaState.Flag(limb);
                layout=Partition(labels,vertices,Indices(mesh),flag);
                if(layout==null){Object.Destroy(mesh);return false;}
                if(cache && layouts.Count<64) layouts[key]=layout;
            }
            var selected=layout.selected;
            var seams=layout.seams;
            var matrix=skin.transform.localToWorldMatrix;
            Vector3 sum=Vector3.zero;
            int count=0;
            for(int i=0;i<vertices.Length;i++)
                if(selected[i]) {vertices[i]=matrix.MultiplyPoint3x4(vertices[i]);sum+=vertices[i];count++;}
            if(count<15){Object.Destroy(mesh);return false;}
            var centre=sum/count;
            for(int sub=0;sub<layout.surfaces.Length;sub++) mesh.SetTriangles(layout.surfaces[sub],sub,false);
            for(int i=0;i<vertices.Length;i++) vertices[i]=selected[i]?vertices[i]-centre:Vector3.zero;
            mesh.vertices=vertices;
            var mats=new List<Material>(skin.sharedMaterials);
            for(int i=0;i<mats.Count;i++) mats[i]=SuitAlbedo.Permanent(mats[i]);
            if(seams.Count>0)
            {
                int sub=mesh.subMeshCount;
                mesh.subMeshCount=sub+1;
                while(mats.Count>sub)mats.RemoveAt(mats.Count-1);
                while(mats.Count<sub)mats.Add(SuitAlbedo.Permanent(skin.sharedMaterial));
                mats.Add(BloodArt.Cap() ?? SuitAlbedo.Permanent(skin.sharedMaterial));
            }
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            if(mesh.bounds.size.sqrMagnitude<.035f || mesh.bounds.size.sqrMagnitude>3.5f ||
                (centre-root.position).sqrMagnitude>6.25f)
            {
                Debug.LogWarning($"[LT part] {skin.name} {limb} rejected bounds={mesh.bounds.size} distance={(centre-root.position).magnitude:F2}");
                Object.Destroy(mesh);return false;
            }
            if(limb==Limb.Head)
            {
                // Bake in helmet space so initial camera yaw matches the player.
                var inverse=Quaternion.Inverse(root.rotation);
                for(int i=0;i<vertices.Length;i++) vertices[i]=inverse*vertices[i];
                mesh.vertices=vertices;
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                model.transform.rotation=root.rotation;
            }
            if(seams.Count>0) new CapSurface().Apply(mesh,seams,mesh.subMeshCount-1);
            model.transform.position=centre;
            (model.GetComponent<MeshFilter>()??model.AddComponent<MeshFilter>()).sharedMesh=mesh;
            (model.GetComponent<MeshRenderer>()??model.AddComponent<MeshRenderer>()).sharedMaterials=mats.ToArray();
            return true;
        }
        catch(System.Exception ex){Object.Destroy(mesh);Debug.LogWarning("LT suit fallback: "+ex.Message);return false;}
    }

    static uint SuitKey(string name)
    {
        uint key=2166136261;
        foreach(char c in name) key=unchecked((key^c)*16777619);
        return key;
    }
    internal static uint Appearance(ulong owner)
    {
        var p=World.Player(owner);
        var list=StartOfRound.Instance?.unlockablesList?.unlockables;
        return p!=null && list!=null && (uint)p.currentSuitID<(uint)list.Count ?
            SuitKey(list[p.currentSuitID].unlockableName??""):0;
    }
    internal static void Spawn(int number, ulong owner, Limb limb, Vector3 end, bool animate,uint suitKey=0)
    {
        var round=StartOfRound.Instance;
        if(round==null) return;
        if (pieces.TryGetValue(number,out var prev) && prev.Model != null) DisposeModel(prev.Model);
        var p = World.Player(owner);
        if(p==null)
            foreach(var candidate in StartOfRound.Instance.allPlayerScripts)
                if(candidate!=null && candidate.actualClientId==owner) {p=candidate;break;}
        var start = p == null ? end : p.transform.position + Vector3.up *
            (limb == Limb.Head ? 1.58f : (int)limb < 2 ? .67f : 1.22f);
        var model=ready.Count>0?ready.Pop():Shell();
        if(model==null) model=Shell();
        model.name="LT_"+limb;
        model.transform.rotation=Quaternion.identity;
        model.SetActive(true);
        model.transform.position = animate ? start : end;
        var piece = new Piece { Owner=owner, Limb=limb, Model=model, Start=start, End=end,
            Born=Time.time - (animate ? 0f : 5f), Facing=p == null ? Quaternion.identity : p.transform.rotation };
        pieces[number] = piece;
        if(limb==Limb.Head && p!=null) model.transform.rotation=p.transform.rotation;
        if(!animate && (p==null || suitKey!=Appearance(owner))) p=round.localPlayerController;
        if(p!=null && Snapshot(model,p,limb))
        {
            if(!animate)
            {
                var renderer=model.GetComponent<MeshRenderer>();
                var materials=renderer.sharedMaterials;
                var list=round.unlockablesList.unlockables;
                var match=list.Find(u=>u.suitMaterial!=null && SuitKey(u.unlockableName??"")==suitKey)
                    ?? list.Find(u=>u.suitMaterial!=null);
                if(match!=null && materials.Length>0) {materials[0]=match.suitMaterial;renderer.sharedMaterials=materials;}
            }
            piece.Start=model.transform.position;
            if(!animate) model.transform.position=end;
            return;
        }
        if(limb==Limb.Head)
        {
            Object.Destroy(model);
            model=piece.Model=new GameObject("LT_Head");
            model.transform.SetPositionAndRotation(animate?start:end,piece.Facing);
        }
        Debug.LogWarning($"[LT part] {limb} fallback, model section unavailable");
        // Original low-poly protective clothing and helmet, built from Unity primitives.
        const int suit = 0xD7581F, boot = 0x221E20, rubber = 0x37302D;
        void Add(PrimitiveType type,float x,float y,float z,float w,float h,float d,int color) =>
            World.Part(model,type,new Vector3(x,y,z),new Vector3(w,h,d),color);
        if (limb == Limb.Head)
        {
            Add(PrimitiveType.Sphere,0,0,0,.365f,.36f,.345f,rubber);
            Add(PrimitiveType.Sphere,0,.025f,.066f,.347f,.304f,.33f,boot);
            Add(PrimitiveType.Sphere,0,.038f,.137f,.307f,.163f,.20f,0x10202A);
            Add(PrimitiveType.Cube,0,.099f,.204f,.154f,.012f,.02f,0x667F80);
            foreach (float x in new[] { -.161f, .161f })
            {
                Add(PrimitiveType.Cube,x,0,.026f,.042f,.145f,.12f,boot);
                for(int i=0;i<3;i++)
                    Add(PrimitiveType.Cube,x,.025f+.014f*i,.026f,.047f,.006f,.078f,0x151A1B);
                Add(PrimitiveType.Cube,x,-.01f,.041f,.051f,.042f,.068f,0xB58B39);
            }
            Add(PrimitiveType.Cylinder,0,-.128f,0,.246f,.027f,.25f,suit);
        }
        else
        {
            pieces.Remove(number);
            Object.Destroy(model);
        }
    }

    internal static Vector3 LastPoint(int id, Vector3 fallback)
    {
        if (!pieces.TryGetValue(id,out var piece) || piece.Model == null) return fallback;
        var start = piece.Model.transform.position + Vector3.up*.2f;
        return Physics.Raycast(start,Vector3.down,out var hit,4f,Mask,QueryTriggerInteraction.Ignore)
            ? hit.point + Vector3.up*.065f : fallback;
    }

    internal static void SetHolder(int id, ulong holder, Vector3 point)
    {
        if (!pieces.TryGetValue(id,out var piece)) return;
        piece.Holder = holder;
        piece.Born = Time.time-5;
        if (holder == Cases.NoId) piece.End = point + Vector3.up*(Radius(piece.Limb)-.065f);
    }

    internal static int AimedPart(PlayerControllerB p)
    {
        if (p.gameplayCamera == null) return 0;
        var cam = p.gameplayCamera.transform;
        int choice = 0;
        float best = .94f;
        foreach (var row in pieces)
        {
            var a = row.Value;
            if (a.Holder != Cases.NoId || a.Model == null || Time.time-a.Born < .68f ||
                !World.WithinReach(p.actualClientId,a.End)) continue;
            var diff = a.End-cam.position;
            float dot = Vector3.Dot(cam.forward,diff.normalized) - .009f*diff.magnitude;
            if (dot <= best || Physics.Linecast(cam.position,a.End,Mask,QueryTriggerInteraction.Ignore)) continue;
            best = dot;
            choice = row.Key;
        }
        return choice;
    }

    internal static GameObject? Model(int id) => pieces.TryGetValue(id,out var piece) ? piece.Model : null;
    internal static Transform? Helmet(ulong id)
    {
        Piece? last = null;
        foreach (var item in pieces.Values)
            if (item.Limb == Limb.Head && item.Owner == id && item.Model != null) last = item;
        return last?.Model.transform;
    }

    internal static bool Empty=>pieces.Count==0 && preparing==null;
    internal static void Animate(PlayerControllerB? owner, TraumaState body)
    {
        FinishPreparation();
        foreach (var piece in pieces.Values)
        {
            if (piece.Model == null) continue;
            var tr = piece.Model.transform;
            bool head = piece.Limb == Limb.Head;
            bool hide = head && !Native.Third && body.Terminal && owner != null && owner.actualClientId == piece.Owner;
            if (piece.Hidden != hide) { foreach (var mesh in piece.Model.GetComponentsInChildren<Renderer>(true)) mesh.forceRenderingOff=hide; piece.Hidden = hide; }
            if (Native.Owns(piece.Model) || (piece.Model.transform.parent!=null && piece.Model.transform.parent==StartOfRound.Instance.elevatorTransform)) continue;
            if (piece.Holder != Cases.NoId)
            {
                var p = World.Player(piece.Holder);
                if (p == null) continue;
                var origin = p == owner && p.gameplayCamera != null ? p.gameplayCamera.transform : p.transform;
                var point = origin.TransformPoint(p == owner ? new Vector3(.26f,-.27f,.62f) : new Vector3(.26f,1.1f,.5f));
                tr.SetPositionAndRotation(point,origin.rotation*Quaternion.Euler(0,head ? 145 : 8,head ? 0 : 78));
                continue;
            }
            // One host-selected landing point for all clients; gravity arc, then a short bounce.
            float t = Mathf.Max(0,Time.time-piece.Born);
            float h = Mathf.Max(.1f,piece.Start.y-piece.End.y);
            float duration = (.85f + Mathf.Sqrt(.85f*.85f + 19.62f*h))/9.81f;
            float u = Mathf.Clamp01(t/duration);
            float bounce = Mathf.Clamp01((t-duration)/.23f);
            var position = Vector3.Lerp(piece.Start,piece.End,u) + Vector3.up *
                (4.905f * duration*duration * u*(1-u) + .25f*bounce*(1-bounce));
            var rotation = head ? Quaternion.Euler(8*u,24*u,65*u+12*bounce) :
                Quaternion.Euler(180*u,33*u,90*u);
            tr.SetPositionAndRotation(position,piece.Facing*rotation);
        }
    }

    internal static void Clear()
    {
        foreach (var piece in pieces.Values) if (piece.Model != null) DisposeModel(piece.Model);
        pieces.Clear();
        layouts.Clear();preparing=null;preparingSource=null;
        while(ready.Count>0) Object.Destroy(ready.Pop());
        while(buffers.Count>0) Object.Destroy(buffers.Pop());
        foreach(var frame in stretchers.Values) if(frame!=null) Object.Destroy(frame);
        stretchers.Clear();
    }
}
