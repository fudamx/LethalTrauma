using System.Collections.Generic;
using GameNetcodeStuff;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LethalTrauma;

internal static class World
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
            if (rescue && ((state & (Report.Loss | Report.Down | Report.Leg)) == 0 || (state & Report.Head) != 0)) continue;
            var target = q.transform.position + Vector3.up * ((state & (Report.Down | Report.LostLegs)) != 0 ? .27f : q.isCrouching ? .75f : 1.18f);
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
        if(kind==Supply.Oxygen)
        {
            Part(model,PrimitiveType.Sphere,Vector3.zero,new Vector3(.16f,.19f,.095f),0x29978B);
            Part(model,PrimitiveType.Sphere,Vector3.forward*.018f,new Vector3(.14f,.17f,.09f),0xB8DAD6);
            Part(model,PrimitiveType.Cylinder,Vector3.down*.11f,new Vector3(.065f,.054f,.065f),0x283734);
            Part(model,PrimitiveType.Cylinder,Vector3.down*.165f,new Vector3(.078f,.018f,.078f),0xE2B742);
            foreach(float sign in new[]{-1f,1f})
                Part(model,PrimitiveType.Cube,new Vector3(.085f*sign,0,-.018f),new Vector3(.038f,.032f,.024f),0x212D31);
        }
        else if(kind==Supply.Relief)
        {
            Part(model,PrimitiveType.Cylinder,Vector3.zero,new Vector3(.075f,.072f,.075f),0xDC7832);
            Part(model,PrimitiveType.Cylinder,Vector3.up*.075f,new Vector3(.082f,.017f,.082f),0xEEEECC);
            Part(model,PrimitiveType.Cylinder,Vector3.zero,new Vector3(.077f,.036f,.077f),0xE6DFCA);
            Part(model,PrimitiveType.Cube,Vector3.forward*.039f,new Vector3(.044f,.013f,.004f),0xB22D21);
            Part(model,PrimitiveType.Cube,Vector3.forward*.039f,new Vector3(.013f,.044f,.004f),0xB22D21);
        }
        else if(kind==Supply.Monitor)
        {
            Part(model,PrimitiveType.Cube,Vector3.zero,new Vector3(.18f,.15f,.065f),0xDEB642);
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
