using System.Collections.Generic;
using GameNetcodeStuff;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LethalTrauma;

internal static partial class World
{
    private static readonly Dictionary<int, GameObject> floorItems = new();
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
            if (rescue && ((state & (Report.Loss | Report.Down | Report.Leg | Report.Pelvis)) == 0 || (state & Report.Head) != 0)) continue;
            var target = q.transform.position + Vector3.up * ((state & (Report.Down | Report.LostLegs | Report.Prone)) != 0 ? .27f : q.isCrouching ? .75f : 1.18f);
            var toward = target - view.position;
            float dot = Vector3.Dot(view.forward, toward.normalized);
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
        var view = p.gameplayCamera.transform;
        foreach (var row in floorItems)
        {
            if (row.Value == null || !Native.Free(row.Value)) continue;
            var point = row.Value.transform.position;
            if (!WithinReach(p.actualClientId, point)) continue;
            var offset = point - view.position;
            float dot = Vector3.Dot(view.forward, offset.normalized);
            if (aimed && dot < .98f) continue;
            float score = dot - .08f * offset.magnitude;
            if (score > best) { result = row.Key; best = score; }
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
        if(kind==Supply.Oxygen)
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
        else if(kind==Supply.Monitor)
        {
            Part(model,PrimitiveType.Cube,Vector3.zero,new Vector3(.18f,.15f,.065f),0xDEB642);
            foreach(float side in new[]{-1f,1f})
            {
                Part(model,PrimitiveType.Cube,Vector3.right*(.089f*side),new Vector3(.017f,.157f,.079f),0x22292F);
                for(int i=0;i<4;i++)
                    Part(model,PrimitiveType.Cube,new Vector3(side*.096f,i*.018f-.027f,0),new Vector3(.009f,.007f,.081f),0x40484A);
                Part(model,PrimitiveType.Sphere,new Vector3(side*.054f,-.048f,0),new Vector3(.018f,.018f,.078f),side<0?0x56DB79:0x22292F);
            }
            Part(model,PrimitiveType.Cube,Vector3.up*.016f,new Vector3(.151f,.087f,.072f),0x112225);
            for(int i=-6;i<=6;i++)
            {
                float y=i==0?.021f:i==1?-.012f:0;
                Part(model,PrimitiveType.Cube,new Vector3(i*.01f,.016f+y,0),new Vector3(.01f,.005f+Mathf.Abs(y),.074f),0x56DB79);
            }
            Part(model,PrimitiveType.Cube,Vector3.down*.048f,new Vector3(.041f,.02f,.075f),0xB43125);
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
    static Renderer[] dummyRenderers=System.Array.Empty<Renderer>();
    static readonly GameObject[] segments=new GameObject[5];
    internal static void RemoveDummy()
    {
        if(dummy!=null) Object.Destroy(dummy);
        dummy=null;
        dummyRenderers=System.Array.Empty<Renderer>();
        System.Array.Clear(segments,0,5);
    }
    internal static bool CreateDummy(PlayerControllerB p)
    {
        if(!Floor(p,out var at)) return false;
        dummy=new GameObject("LT training patient");
        if(p.isInHangarShipRoom || p.isInElevator) dummy.transform.SetParent(StartOfRound.Instance.elevatorTransform,false);
        dummy.transform.SetPositionAndRotation(at-Vector3.up*.065f,p.transform.rotation*Quaternion.Euler(0,180,0));
        const int cloth=0xC95A21, rubber=0x232527, tape=0xE2B74A;
        void Section(GameObject root,float y,float width,float height,float depth,int color)=>
            Part(root,PrimitiveType.Sphere,Vector3.up*y,new Vector3(width,height,depth),color);
        Section(dummy,1.12f,.51f,.79f,.35f,cloth);
        Part(dummy,PrimitiveType.Cube,Vector3.up*.93f,new Vector3(.45f,.085f,.32f),rubber);
        Part(dummy,PrimitiveType.Cube,new Vector3(0,1.26f,.17f),new Vector3(.19f,.048f,.025f),tape);
        Part(dummy,PrimitiveType.Cube,new Vector3(0,1.26f,.17f),new Vector3(.048f,.19f,.025f),tape);
        for(int i=0;i<5;i++)
        {
            var obj=segments[i]=new GameObject("Training "+(Limb)i);
            obj.transform.SetParent(dummy.transform,false);
            if(i==4)
            {
                Section(obj,1.63f,.38f,.4f,.38f,rubber);
                Part(obj,PrimitiveType.Sphere,new Vector3(0,1.65f,.098f),new Vector3(.36f,.225f,.26f),0x344E54);
                continue;
            }
            bool leg=i<2;
            obj.transform.localPosition=Vector3.right*((i%2==0?1:-1)*(leg?.125f:.303f));
            float y=leg?.51f:1.04f, w=leg?.215f:.16f;
            Section(obj,y,w,leg?.94f:.79f,w,cloth);
            Section(obj,y-.24f,w*.9f,.082f,w*.9f,tape);
            Section(obj,leg?.10f:.70f,w,.2f,leg?.34f:w,rubber);
        }
        dummyRenderers=dummy.GetComponentsInChildren<Renderer>();
        return true;
    }
    internal static void PoseDummy(TraumaState patient)
    {
        if(dummy==null) return;
        for(int i=0;i<5;i++) segments[i].SetActive(patient.Lost((Limb)i)==0);
        bool prone=patient.Life.Down || patient.Terminal || patient.LostLegs>0;
        var t=dummy.transform;
        var forward=Vector3.ProjectOnPlane(t.right,Vector3.up);
        var facing=Quaternion.LookRotation(Vector3.Cross(forward,Vector3.up));
        bool wasProne=t.up.y<.5f;
        if(wasProne==prone) return;
        if(prone) Effects.Fall(t.position);
        t.position+=(facing*Vector3.forward*(-.95f)+Vector3.up*.2f)*(prone?1:-1);
        t.rotation=facing*Quaternion.Euler(prone?90:0,0,0);
    }
    internal static bool AimDummy(PlayerControllerB p)
    {
        if(dummy==null || p.gameplayCamera==null) return false;
        var view=p.gameplayCamera.transform;
        var ray=new Ray(view.position,view.forward);
        foreach(var renderer in dummyRenderers)
            if(renderer!=null && renderer.gameObject.activeInHierarchy &&
                renderer.bounds.IntersectRay(ray,out float distance) && distance<=2.8f &&
                Clear(view.position,ray.GetPoint(distance))) return true;
        return false;
    }
}
