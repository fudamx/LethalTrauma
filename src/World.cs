using System.Collections.Generic;
using GameNetcodeStuff;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LethalTrauma;

internal static partial class World
{
    private static readonly Dictionary<int, GameObject> floorItems = new();
    static readonly Collider[] overhead=new Collider[16];
    internal static bool CanStand(PlayerControllerB player)
    {
        var feet=player.transform.position;
        int count=Physics.OverlapCapsuleNonAlloc(feet+Vector3.up*.89f,feet+Vector3.up*1.59f,
            .22f,overhead,StartOfRound.Instance.collidersAndRoomMaskAndDefault,QueryTriggerInteraction.Ignore);
        bool clear=count<overhead.Length;
        for(int i=0;i<count;i++)
        {
            if(overhead[i]!=null && !overhead[i].transform.IsChildOf(player.transform)) clear=false;
            overhead[i]=null!;
        }
        return clear;
    }
    private static readonly Dictionary<int, Material> palette = new();
    private static readonly Vector3[] corners = new Vector3[4];

    internal static PlayerControllerB? Player(ulong id)
    {
        if (StartOfRound.Instance == null || StartOfRound.Instance.allPlayerScripts == null) return null;
        foreach (var p in StartOfRound.Instance.allPlayerScripts)
            if (p != null && p.isPlayerControlled && !p.isPlayerDead && p.actualClientId == id) return p;
        return null;
    }

    internal static GrabbableObject? ObjectById(ulong id)
    {
        var net = Unity.Netcode.NetworkManager.Singleton;
        if (net != null && net.SpawnManager != null && net.SpawnManager.SpawnedObjects.TryGetValue(id, out var go) && go != null)
            return go.GetComponent<GrabbableObject>();
        return null;
    }

    internal static bool Alive(ulong id) => Player(id) != null;
    internal static bool OnShip(ulong id)
    {
        var p = Player(id);
        return p != null && p.isInHangarShipRoom && !p.isInsideFactory;
    }

    private static int Mask => StartOfRound.Instance.collidersAndRoomMaskAndDefault;
    private static Vector3 Centre(PlayerControllerB p) => p.transform.position + Vector3.up * .86f;
    private static bool Clear(Vector3 origin, Vector3 target) =>
        !Physics.Linecast(origin, target, Mask & ~(1<<2), QueryTriggerInteraction.Ignore);

    internal static bool WithinReach(ulong a, ulong b)
    {
        var p = Player(a);
        var q = Player(b);
        return p != null && q != null && p.isInsideFactory == q.isInsideFactory &&
            (p.transform.position - q.transform.position).sqrMagnitude <= 7.84f && Clear(Centre(p), Centre(q));
    }

    internal static bool WithinReach(ulong a, Vector3 point)
    {
        var p = Player(a);
        return p != null && (Centre(p) - point).sqrMagnitude <= 8.41f && Clear(Centre(p), point);
    }

    // Precise skin intersection only on the initial press, never in the per-frame aim test.
    internal static bool InjectionRange(ulong a,ulong b)
    {
        var p=Player(a);var q=Player(b);
        return p!=null && q!=null && Medicine.InRange((p.transform.position-q.transform.position).sqrMagnitude) && WithinReach(a,b);
    }

    internal static Site Stump(PlayerControllerB player,PlayerControllerB? patient,Report state)
    {
        if(player.gameplayCamera==null) return Site.None;
        var view=player.gameplayCamera.transform;
        var skin=(patient??player).thisPlayerModel;
        if(skin==null || skin.rootBone==null) return Site.None;
        Site best=Site.None;
        float score=-1;
        int count=0;
        Site only=Site.None;
        for(int i=0;i<4;i++)
        {
            if((state&TraumaState.Flag((Limb)i))==0) continue;
            only=(Site)(3*i);
            count++;
            var bone=ProstheticView.Bone(skin,i,0);
            if(bone==null) continue;
            var point=bone.position;
            var next=ProstheticView.Bone(skin,i,1);
            if(next!=null) point=Vector3.Lerp(point,next.position,.22f);
            var delta=point-view.position;
            float dot=Vector3.Dot(view.forward,delta.normalized);
            if(patient!=null && (dot<.8f || Vector3.Cross(view.forward,delta).magnitude>.23f || !Clear(view.position,point))) continue;
            if(dot>score) {score=dot; best=only;}
        }
        return patient==null && count==1?only:best;
    }

    internal static Site AimSite(PlayerControllerB player,PlayerControllerB target)
    {
        if(player.gameplayCamera==null) return Site.None;
        var view=player.gameplayCamera.transform;
        return Contacts.Region("Care",target,view.position,view.forward).Location;
    }

    internal static PlayerControllerB? Aim(PlayerControllerB p, FieldSession link, bool rescue = false)
    {
        if (p.gameplayCamera == null) return null;
        var view = p.gameplayCamera.transform;
        var players = StartOfRound.Instance.allPlayerScripts;
        PlayerControllerB? result = null;
        float best = .80f;
        foreach (var q in players)
        {
            if (q == null || q == p || !q.isPlayerControlled || q.isPlayerDead) continue;
            Report state = link.Read(q.actualClientId);
            if ((state & Report.Active) == 0 || !WithinReach(p.actualClientId, q.actualClientId)) continue;
            if (rescue && ((state & (Report.Loss | Report.Down | Report.Leg | Report.Pelvis | Report.Prone | Report.Heavy)) == 0 || (state & Report.Head) != 0)) continue;
            var target = q.transform.position + Vector3.up * ((state & (Report.Down | Report.LostLegs | Report.Prone)) != 0 ? .27f : q.isCrouching ? .75f : 1.18f);
            var toward = target - view.position;
            float dot = Vector3.Dot(view.forward, toward.normalized);
            // The feet can fall outside the chest cone at arm's length.
            if((state&(Report.Down|Report.LostLegs|Report.Prone))==0)
            {
                var low=q.transform.position+Vector3.up*.39f;
                float lower=Vector3.Dot(view.forward,(low-view.position).normalized);
                if(lower>dot) {dot=lower; target=low;}
            }
            if (dot <= best || !Clear(view.position, target)) continue;
            result = q;
            best = dot;
        }
        return result;
    }

    internal static bool Floor(PlayerControllerB p, out Vector3 point)
    {
        point = default;
        var start = Centre(p);
        var above = start + p.transform.forward * .9f;
        if (!Clear(start, above) || !Physics.Raycast(above, Vector3.down, out var hit, 2.3f,
            Mask, QueryTriggerInteraction.Ignore) || hit.normal.y < .65f) return false;
        point = hit.point + Vector3.up * .065f;
        return WithinReach(p.actualClientId, point);
    }

    internal static int Nearest(PlayerControllerB p, bool aimed = false)
    {
        int result = 0;
        float best = -5f;
        if (p.gameplayCamera == null) return 0;
        if(floorItems.Count==0 || Player(p.actualClientId)!=p) return 0;
        var centre=Centre(p);
        var view=p.gameplayCamera.transform;
        var origin=view.position;
        var forward=view.forward;
        foreach(var row in floorItems)
        {
            if(row.Value==null) continue;
            var point=row.Value.transform.position;
            if((point-centre).sqrMagnitude>8.41f) continue;
            var offset=point-origin;
            float distance=offset.magnitude;
            float dot=distance>1e-5f?Vector3.Dot(forward,offset/distance):0;
            if(aimed && dot<.98f) continue;
            float score=dot-.08f*distance;
            // Do the component lookup and obstruction test only for a possible winner.
            if(score<=best || !Native.Free(row.Value) || !Clear(centre,point)) continue;
            result=row.Key;
            best=score;
        }
        return result;
    }

    // Independent world objects, with no network prefabs or game assets to install.
    internal static void Spawn(int number, Supply kind, Vector3 at)
    {
        Remove(number);
        var model = new GameObject("LT_"+kind);
        model.transform.position = at;
        floorItems[number] = model;
        if(cache.TryGetValue(kind,out var geometry))
        {
            EquipGeometry(model,geometry);
            return;
        }
        if(kind==Supply.Tank)
        {
            Part(model,PrimitiveType.Cylinder,Vector3.zero,new Vector3(.135f,.16f,.135f),0x358D99);
            Part(model,PrimitiveType.Sphere,Vector3.up*.16f,new Vector3(.135f,.09f,.135f),0xDEEAE6);
            Part(model,PrimitiveType.Cylinder,Vector3.up*.21f,new Vector3(.04f,.025f,.04f),0xB49149);
            Part(model,PrimitiveType.Cube,Vector3.up*.235f,new Vector3(.09f,.012f,.02f),0x303C40);
            Part(model,PrimitiveType.Cylinder,Vector3.zero,new Vector3(.138f,.035f,.138f),0xF5F5E9);
        }
        else if(kind==Supply.BloodBag)
        {
            Part(model,PrimitiveType.Cube,Vector3.zero,new Vector3(.15f,.23f,.038f),0xCBD9D7);
            Part(model,PrimitiveType.Cube,Vector3.zero,new Vector3(.132f,.18f,.049f),0x82202C);
            Part(model,PrimitiveType.Cube,Vector3.up*.015f,new Vector3(.085f,.06f,.051f),0xEAE6D3);
            foreach(float side in new[]{-.034f,.034f})
                Part(model,PrimitiveType.Cylinder,new Vector3(side,-.125f,0),new Vector3(.019f,.017f,.019f),0xF3EBD7);
        }
        else if(kind==Supply.Prosthetic || kind==Supply.Bionic)
        {
            int trim=kind==Supply.Bionic?0x45DFEF:0xDF892C;
            Part(model,PrimitiveType.Cylinder,Vector3.zero,new Vector3(.085f,.18f,.085f),0x293340);
            for(int i=-1;i<=1;i+=2)
            {
                Part(model,PrimitiveType.Cylinder,Vector3.up*i*.145f,new Vector3(.125f,.025f,.125f),trim);
                Part(model,PrimitiveType.Cylinder,Vector3.right*i*.054f,new Vector3(.023f,.12f,.023f),0xB3BDCA);
            }
        }
        else if(kind==Supply.Epinephrine)
        {
            Part(model,PrimitiveType.Cylinder,Vector3.zero,new Vector3(.047f,.088f,.047f),0xE9AF29);
            Part(model,PrimitiveType.Cylinder,Vector3.up*.015f,new Vector3(.048f,.044f,.048f),0xEAE5CE);
            Part(model,PrimitiveType.Cylinder,Vector3.up*.094f,new Vector3(.051f,.016f,.051f),0x31679F);
            Part(model,PrimitiveType.Cylinder,Vector3.down*.087f,new Vector3(.054f,.021f,.054f),0xDD4823);
            for(int i=-1;i<=1;i+=2)
            {
                Part(model,PrimitiveType.Cube,new Vector3(0,.015f,.024f*i),new Vector3(.028f,.009f,.003f),0xBC3128);
                Part(model,PrimitiveType.Cube,new Vector3(0,.015f,.024f*i),new Vector3(.009f,.028f,.003f),0xBC3128);
            }
        }
        else if(kind==Supply.Stretcher)
        {
            Part(model,PrimitiveType.Cube,Vector3.zero,new Vector3(.19f,.065f,.43f),0xDB812D);
            foreach(float side in new[]{-1f,1f})
            {
                Part(model,PrimitiveType.Cube,Vector3.right*(.105f*side),new Vector3(.027f,.033f,.56f),0xB5C4C9);
                Part(model,PrimitiveType.Cube,Vector3.forward*(.13f*side),new Vector3(.245f,.074f,.05f),0x293339);
            }
        }
        else if(kind==Supply.Oxygen)
        {
            // Respirator seal, valve housing and ribbed hose coupling.
            Part(model,PrimitiveType.Sphere,Vector3.back*.012f,new Vector3(.174f,.203f,.092f),0x212D31);
            Part(model,PrimitiveType.Sphere,Vector3.zero,new Vector3(.16f,.19f,.095f),0x29978B);
            Part(model,PrimitiveType.Sphere,new Vector3(0,-.026f,.061f),new Vector3(.086f,.086f,.042f),0x283734);
            for(int i=-2;i<=2;i++)
                Part(model,PrimitiveType.Cube,new Vector3(0,-.026f+i*.011f,.082f),new Vector3(.062f-.008f*Mathf.Abs(i),.004f,.005f),0x738487);
            for(int i=0;i<4;i++)
                Part(model,PrimitiveType.Cylinder,Vector3.down*(.101f+i*.014f),new Vector3(.073f,.003f,.073f),0x485659);
            Part(model,PrimitiveType.Sphere,Vector3.forward*.018f,new Vector3(.14f,.17f,.09f),0xB8DAD6);
            Part(model,PrimitiveType.Cylinder,Vector3.down*.11f,new Vector3(.065f,.054f,.065f),0x283734);
            Part(model,PrimitiveType.Cylinder,Vector3.down*.165f,new Vector3(.078f,.018f,.078f),0xE2B742);
            foreach(float sign in new[]{-1f,1f})
                Part(model,PrimitiveType.Cube,new Vector3(.085f*sign,0,-.018f),new Vector3(.038f,.032f,.024f),0x212D31);
        }
        else if(kind==Supply.Relief)
        {
            Part(model,PrimitiveType.Cylinder,Vector3.zero,new Vector3(.075f,.072f,.075f),0xDC7832);
            Part(model,PrimitiveType.Cylinder,Vector3.up*.053f,new Vector3(.078f,.004f,.078f),0x7C3A20);
            for(int i=0;i<16;i++)
            {
                var turn=Quaternion.Euler(0,22.5f*i,0);
                Part(model,PrimitiveType.Cube,Vector3.up*.075f+turn*Vector3.forward*.041f,new Vector3(.005f,.027f,.005f),0xBFBAA1);
            }
            for(int i=0;i<3;i++)
                Part(model,PrimitiveType.Cube,new Vector3(0,.015f-i*.013f,-.039f),new Vector3(.041f-.005f*i,.004f,.003f),0x46433F);
            Part(model,PrimitiveType.Cylinder,Vector3.up*.075f,new Vector3(.082f,.017f,.082f),0xEEEECC);
            Part(model,PrimitiveType.Cylinder,Vector3.zero,new Vector3(.077f,.036f,.077f),0xE6DFCA);
            Part(model,PrimitiveType.Cube,Vector3.forward*.039f,new Vector3(.044f,.013f,.004f),0xB22D21);
            Part(model,PrimitiveType.Cube,Vector3.forward*.039f,new Vector3(.013f,.044f,.004f),0xB22D21);
        }
        else if(kind==Supply.Monitor || kind==Supply.Scanner)
        {
            Part(model,PrimitiveType.Cube,Vector3.zero,new Vector3(.18f,.15f,.065f),kind==Supply.Scanner?0x438AA0:0xDEB642);
            foreach(float side in new[]{-1f,1f})
            {
                Part(model,PrimitiveType.Cube,Vector3.right*(.089f*side),new Vector3(.017f,.157f,.079f),0x22292F);
                for(int i=0;i<4;i++)
                    Part(model,PrimitiveType.Cube,new Vector3(side*.096f,i*.018f-.027f,0),new Vector3(.009f,.007f,.081f),0x40484A);
                Part(model,PrimitiveType.Sphere,new Vector3(side*.054f,-.048f,0),new Vector3(.018f,.018f,.078f),side<0?0x56DB79:0x22292F);
            }
            Part(model,PrimitiveType.Cube,Vector3.up*.016f,new Vector3(.151f,.087f,.072f),0x112225);
            Part(model,PrimitiveType.Cube,Vector3.down*.048f,new Vector3(.041f,.02f,.075f),0xB43125);
        }
        else if(kind==Supply.Pressure)
        {
            Part(model,PrimitiveType.Cube,Vector3.zero,new Vector3(.21f,.113f,.126f),0xB7B59B);
            Part(model,PrimitiveType.Cube,Vector3.zero,new Vector3(.086f,.121f,.132f),0x6B2837);
            Part(model,PrimitiveType.Cube,Vector3.up*.07f,new Vector3(.12f,.023f,.067f),0x333B36);
        }
        else if (kind == Supply.Bandage)
        {
            Part(model, PrimitiveType.Cylinder, Vector3.zero, new Vector3(.21f,.059f,.21f), 0xECE2C7);
            foreach(float sign in new[]{-1f,1f})
            {
                Part(model,PrimitiveType.Cylinder,Vector3.up*(sign*.055f),new Vector3(.214f,.004f,.214f),0xCFBE97);
                for(int i=0;i<4;i++)
                {
                    float d=.189f-i*.039f;
                    Part(model,PrimitiveType.Cylinder,Vector3.up*(sign*(.059f+i*.0008f)),new Vector3(d,.0005f,d),
                        i==3?0x362D24:i==1?0xD6C8A8:0xFAEED2);
                }
            }
            Part(model,PrimitiveType.Cylinder,Vector3.zero,new Vector3(.216f,.024f,.216f),0xBE382B);
            Part(model,PrimitiveType.Cube,new Vector3(0,0,.108f),new Vector3(.038f,.011f,.004f),0xFFF6DE);
            Part(model,PrimitiveType.Cube,new Vector3(0,0,.108f),new Vector3(.011f,.038f,.004f),0xFFF6DE);
            Part(model,PrimitiveType.Cube,new Vector3(.133f,-.05f,0),new Vector3(.108f,.015f,.11f),0xECE2C7);
            Part(model,PrimitiveType.Cube,new Vector3(.182f,-.05f,0),new Vector3(.012f,.018f,.11f),0xCCB895);
        }
        else
        {
            foreach(float x in new[]{-.043f,.043f})
            {
                Part(model,PrimitiveType.Cube,new Vector3(x,0,0),new Vector3(.062f,.068f,.43f),0xE19443);
                Part(model,PrimitiveType.Cube,new Vector3(x+.019f,.034f,0),new Vector3(.003f,.001f,.39f),0xAB6429);
                foreach(float z in new[]{-.188f,.188f})
                    Part(model,PrimitiveType.Cylinder,new Vector3(x,.035f,z),new Vector3(.016f,.003f,.016f),0x514D48);
            }
            foreach(float z in new[]{-.13f,.13f})
            {
                Part(model,PrimitiveType.Cube,new Vector3(0,0,z),new Vector3(.166f,.084f,.05f),0xE6DCC1);
                Part(model,PrimitiveType.Cube,new Vector3(.031f,.043f,z),new Vector3(.048f,.009f,.064f),0x514D48);
                Part(model,PrimitiveType.Cube,new Vector3(.031f,.048f,z),new Vector3(.035f,.002f,.047f),0xCFBE97);
                Part(model,PrimitiveType.Cube,new Vector3(.031f,.051f,z),new Vector3(.007f,.004f,.052f),0x918D83);
            }
            Part(model,PrimitiveType.Cube,Vector3.zero,new Vector3(.16f,.08f,.068f),0xBE382B);
            Part(model,PrimitiveType.Cube,new Vector3(0,.041f,0),new Vector3(.05f,.003f,.016f),0xFFF6DE);
            Part(model,PrimitiveType.Cube,new Vector3(0,.041f,0),new Vector3(.016f,.003f,.05f),0xFFF6DE);
        }
        CacheGeometry(kind,model);
    }

    // One shared mesh per material and supply type, reused across deliveries.
    static readonly Dictionary<Supply,List<(Mesh mesh,Material mat)>> cache=new();
    static void EquipGeometry(GameObject model,List<(Mesh mesh,Material mat)> parts)
    {
        foreach(var part in parts)
        {
            var child=new GameObject("LT shell");
            child.transform.SetParent(model.transform,false);
            child.AddComponent<MeshFilter>().sharedMesh=part.mesh;
            child.AddComponent<MeshRenderer>().sharedMaterial=part.mat;
        }
    }
    static void CacheGeometry(Supply kind,GameObject model)
    {
        var groups=new Dictionary<Material,List<CombineInstance>>();
        var filters=model.GetComponentsInChildren<MeshFilter>();
        foreach(var f in filters)
        {
            var mat=f.GetComponent<Renderer>().sharedMaterial;
            if(mat==null || !f.sharedMesh.isReadable) return;
            if(!groups.TryGetValue(mat,out var batch)) groups.Add(mat,batch=new List<CombineInstance>());
            batch.Add(new CombineInstance{mesh=f.sharedMesh,transform=model.transform.worldToLocalMatrix*f.transform.localToWorldMatrix});
        }
        var parts=new List<(Mesh,Material)>();
        foreach(var group in groups)
        {
            var mesh=new Mesh{name="LT "+kind};
            mesh.CombineMeshes(group.Value.ToArray());
            parts.Add((mesh,group.Key));
        }
        foreach(var f in filters)
        {
            f.gameObject.SetActive(false);
            f.transform.SetParent(null);
            Object.Destroy(f.gameObject);
        }
        cache[kind]=parts;
        EquipGeometry(model,parts);
    }

    internal static void Part(GameObject root, PrimitiveType shape, Vector3 offset, Vector3 scale, int rgb)
    {
        var go = GameObject.CreatePrimitive(shape);
        var collider = go.GetComponent<Collider>();
        if (collider != null) { collider.enabled = false; Object.Destroy(collider); }
        go.transform.SetParent(root.transform, false);
        go.transform.localPosition = offset;
        go.transform.localScale = scale;
        go.GetComponent<Renderer>().sharedMaterial = Surface(rgb);
    }
    internal static Material? Surface(int rgb)
    {
        if (!palette.TryGetValue(rgb, out var material) || material == null)
        {
            var shader = Shader.Find("HDRP/Lit") ?? Shader.Find("HDRP/Unlit") ?? Shader.Find("Standard");
            if (shader == null) return null;
            palette[rgb] = material = new Material(shader);
            Color tint = new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", tint);
            if (material.HasProperty("_UnlitColor")) material.SetColor("_UnlitColor", tint);
            if (material.HasProperty("_Color")) material.color = tint;
        }
        return material;
    }

    internal static GameObject? Model(int id) => floorItems.TryGetValue(id,out var m) ? m : null;
    internal static void Remove(int id)
    {
        if (floorItems.TryGetValue(id, out var obj) && obj != null) Object.Destroy(obj);
        floorItems.Remove(id);
    }
    internal static void ClearDrops()
    {
        foreach (var obj in floorItems.Values) if (obj != null) Object.Destroy(obj);
        floorItems.Clear();
        foreach (var mat in palette.Values) if (mat != null) Object.Destroy(mat);
        palette.Clear();
        BloodArt.Clear();
        foreach(var group in cache.Values) foreach(var part in group) Object.Destroy(part.mesh);
        cache.Clear();
    }

    // Convert the live chat's top-left canvas corner into IMGUI's top-left coordinates.
    internal static Vector2 ChatAnchor()
    {
        var hud = HUDManager.Instance;
        if (hud != null && hud.chatText != null)
        {
            var canvas = hud.chatText.canvas;
            if (canvas != null)
            {
                var cam = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
                hud.chatText.rectTransform.GetWorldCorners(corners);
                var screen = RectTransformUtility.WorldToScreenPoint(cam, corners[1]);
                if (screen.x >= 0 && screen.x < Screen.width*.42f && screen.y > 0 && screen.y < Screen.height*.63f)
                    return new Vector2(screen.x, Screen.height - screen.y);
            }
        }
        return new Vector2(Screen.width*.045f, Screen.height*.73f);
    }
}

internal static partial class World
{
    static GameObject? dummy;
    static Mesh? snapshot;
    static MeshRenderer? suit;
    static Material[] fabric=System.Array.Empty<Material>();
    static Vector3[] originalPose=System.Array.Empty<Vector3>(), visiblePose=System.Array.Empty<Vector3>();
    static int[][] surfaces=System.Array.Empty<int[]>();
    static int[] faces=System.Array.Empty<int>();
    static Report[] zones=System.Array.Empty<Report>();
    static Report hidden;
    static bool lying;
    internal static void RemoveDummy()
    {
        if(dummy!=null) Object.Destroy(dummy);
        if(snapshot!=null) Object.Destroy(snapshot);
        dummy=null; snapshot=null; suit=null;
        originalPose=visiblePose=System.Array.Empty<Vector3>();
        faces=System.Array.Empty<int>();
        surfaces=System.Array.Empty<int[]>();
        fabric=System.Array.Empty<Material>();
        zones=System.Array.Empty<Report>();
        hidden=Report.None; lying=false;
    }

    internal static bool CreateDummy(PlayerControllerB p)
    {
        var skin=p.thisPlayerModel;
        if(!Floor(p,out var at) || skin==null || skin.sharedMesh==null) return false;
        RemoveDummy();
        try
        {
            // Snapshot only the suit. Never instantiate another controller or network identity.
            snapshot=new Mesh();
            Rig.Bake(skin,snapshot);
            originalPose=snapshot.vertices;
            zones=Rig.Classify(skin,p.playerBodyAnimator,originalPose);
            var matrix=p.transform.worldToLocalMatrix*skin.transform.localToWorldMatrix;
            var normals=snapshot.normals;
            var normalMatrix=matrix.inverse.transpose;
            for(int i=0;i<originalPose.Length;i++)
                originalPose[i]=matrix.MultiplyPoint3x4(originalPose[i]);
            for(int i=0;i<normals.Length;i++)
                normals[i]=normalMatrix.MultiplyVector(normals[i]).normalized;
            snapshot.normals=normals;
            surfaces=new int[snapshot.subMeshCount][];
            for(int i=0;i<surfaces.Length;i++) surfaces[i]=snapshot.GetTriangles(i);
            fabric=skin.sharedMaterials;
            dummy=new GameObject("LT training patient");
            if(p.isInHangarShipRoom || p.isInElevator) dummy.transform.SetParent(StartOfRound.Instance.elevatorTransform,false);
            dummy.transform.SetPositionAndRotation(at-Vector3.up*.065f,p.transform.rotation*Quaternion.Euler(0,180,0));
            anchor=dummy.transform.localPosition; standingRotation=dummy.transform.localRotation;
            dummy.AddComponent<MeshFilter>().sharedMesh=snapshot;
            suit=dummy.AddComponent<MeshRenderer>();
            RebuildPatient();
            if(faces.Length>0) return true;
        }
        catch(System.Exception error){Debug.LogWarning("[LT patient] "+error);}
        RemoveDummy();
        return false;
    }

    static void RebuildPatient()
    {
        if(snapshot==null || suit==null) return;
        var cuts=new bool[originalPose.Length];
        var kept=new int[surfaces.Length][];
        for(int i=0;i<surfaces.Length;i++)
        {
            var indices=surfaces[i];
            var list=new List<int>(indices.Length);
            for(int j=0;j<indices.Length;j+=3)
            {
                int a=indices[j],b=indices[j+1],c=indices[j+2];
                if(((zones[a]|zones[b]|zones[c])&hidden)!=0)
                {
                    cuts[a]=cuts[b]=cuts[c]=true;
                    continue;
                }
                list.Add(a);list.Add(b);list.Add(c);
            }
            kept[i]=list.ToArray();
        }
        visiblePose=(Vector3[])originalPose.Clone();
        var seams=hidden==Report.None?null:new SuitEdges(visiblePose,kept,cuts);
        snapshot.subMeshCount=0;
        snapshot.vertices=visiblePose;
        snapshot.subMeshCount=kept.Length+(seams!=null && seams.Count>0?1:0);
        for(int i=0;i<kept.Length;i++) snapshot.SetTriangles(kept[i],i,false);
        var materials=(Material[])fabric.Clone();
        if(seams!=null && seams.Count>0)
        {
            new CapSurface().Apply(snapshot,seams,kept.Length);
            visiblePose=snapshot.vertices;
            System.Array.Resize(ref materials,snapshot.subMeshCount);
            materials[kept.Length]=BloodArt.Cap()??fabric[0];
        }
        suit.sharedMaterials=materials;
        faces=snapshot.triangles;
        snapshot.RecalculateBounds();
        var t=suit.transform;
        t.localRotation=standingRotation*Quaternion.Euler(lying?-90:0,0,0);
        var pose=Quaternion.Euler(lying?-90:0,0,0);
        float bottom=float.PositiveInfinity;
        foreach(int i in faces) bottom=Mathf.Min(bottom,(pose*visiblePose[i]).y);
        if(faces.Length>0) t.localPosition=anchor+standingRotation*(Vector3.forward*(lying?.9f:0)-Vector3.up*bottom);
    }
    static Quaternion standingRotation;
    static Vector3 anchor;

    internal static void PoseDummy(TraumaState patient)
    {
        if(dummy==null) return;
        Report missing=Report.None;
        for(int i=0;i<5;i++) if(patient.Lost((Limb)i)!=0) missing|=TraumaState.Flag((Limb)i);
        bool prone=patient.Life.Down || patient.Terminal || patient.LostLegs>0;
        if(prone==lying && missing==hidden) return;
        if(prone && !lying) Effects.Fall(dummy.transform.position);
        lying=prone; hidden=missing;
        RebuildPatient();
    }

    internal static bool AimDummy(PlayerControllerB p)
    {
        if(dummy==null || suit==null || p.gameplayCamera==null) return false;
        var view=p.gameplayCamera.transform;
        var ray=new Ray(view.position,view.forward);
        if(!suit.bounds.IntersectRay(ray,out float entry) || entry>2.8f) return false;
        // Intersect visible triangles so aiming through a missing limb still targets self.
        var inverse=dummy.transform.worldToLocalMatrix;
        var origin=inverse.MultiplyPoint3x4(ray.origin);
        var dir=inverse.MultiplyVector(ray.direction);
        float nearest=float.PositiveInfinity;
        for(int j=0;j<faces.Length;j+=3)
        {
            var a=visiblePose[faces[j]];
            var u=visiblePose[faces[j+1]]-a;
            var v=visiblePose[faces[j+2]]-a;
            var h=Vector3.Cross(dir,v);
            float det=Vector3.Dot(u,h);
            if(Mathf.Abs(det)<1e-8f) continue;
            var delta=origin-a;
            float b=Vector3.Dot(delta,h)/det;
            if(b<0 || b>1) continue;
            var q=Vector3.Cross(delta,u);
            float c=Vector3.Dot(dir,q)/det;
            if(c<0 || b+c>1) continue;
            float d=Vector3.Dot(v,q)/det;
            if(d>0 && d<nearest) nearest=d;
        }
        return nearest<=2.8f && Clear(ray.origin,ray.GetPoint(nearest));
    }
}
