using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;
using Object=UnityEngine.Object;

namespace LethalTrauma;

// The inactive parent keeps the template out of the scene. The game's own
// SpawnUnlockable instantiates its active child, both on purchase and on load.
internal sealed class MedicalCot : MonoBehaviour
{
    const string Title="Medical Cot";
    const int Price=120;
    static GameObject? prefab;
    static NetworkManager? registered;
    static MedicalCot? current;
    static int index=-1;
    public PlaceableShipObject place=null!;
    public MeshRenderer glass=null!;
    BedsideScreen? display;

    void OnEnable() => current=this;
    void OnDisable()
    {
        if(current==this) current=null;
        display?.Close();
        display=null;
    }

    internal static bool Available => current!=null && !current.place.parentObject.disableObject &&
        !StartOfRound.Instance.unlockablesList.unlockables[current.place.unlockableID].inStorage;
    internal static Transform Frame => current!.transform;
    internal static Vector3 Bed => Frame.TransformPoint(new Vector3(0,BedProfile.Surface-BedProfile.Pivot,0));
    // Aim just in front of the pump, not inside its physical collider.
    internal static Vector3 Station => Frame.TransformPoint(new Vector3(-.84f,.34f,-.675f));
    internal static void Display(FieldSession link,TraumaState local)
    {
        if(!Available) return;
        var cot=current!;
        var id=link.cot;
        cot.place.inUse=id!=Cases.NoId;
        int reading=id==Cases.NoId?0:id==link.Id?local.Monitor:link.Reading(id);
        cot.display??=new BedsideScreen(cot.glass);
        cot.display.Update(id,reading,link.stock);
    }

    [HarmonyPatch(typeof(GameNetworkManager),"Start")]
    static class Network
    {
        static GameObject? holder;
        static void Postfix(GameNetworkManager __instance)
        {
            var net=__instance.GetComponent<NetworkManager>();
            if(net==null || (registered==net && prefab!=null)) return;
            if(holder!=null) Object.Destroy(holder);
            holder=new GameObject("LT furniture templates");
            holder.SetActive(false);
            Object.DontDestroyOnLoad(holder);
            prefab=new GameObject("LT Medical Cot");
            prefab.transform.SetParent(holder.transform,false);
            var identity=prefab.AddComponent<NetworkObject>();
            AccessTools.Field(typeof(NetworkObject),"GlobalObjectIdHash").SetValue(identity,0x4C544D43u);
            var parent=prefab.AddComponent<AutoParentToShip>();
            parent.overrideOffset=true;
            parent.positionOffset=new Vector3(2.7f,.91f,-4.88f);
            var cot=prefab.AddComponent<MedicalCot>();
            cot.place=prefab.AddComponent<PlaceableShipObject>();
            prefab.tag="PlaceableObject";
            prefab.layer=26;
            var box=prefab.AddComponent<BoxCollider>();
            box.size=new Vector3(2.74f,2.18f,1.30f);
            box.center=new Vector3(0,.18f,-.03f);
            cot.place.placeObjectCollider=box;
            cot.place.yOffset=.95f;
            cot.place.parentObject=parent;
            cot.place.mainTransform=prefab.transform;
            cot.place.AllowPlacementOnCounters=false;
            var audio=prefab.AddComponent<AudioSource>();
            audio.playOnAwake=false;
            audio.spatialBlend=1;
            net.AddNetworkPrefab(prefab);
            registered=net;
        }
    }

    [HarmonyPatch(typeof(StartOfRound),"Awake")]
    static class Catalogue
    {
        [HarmonyPriority(Priority.Last)]
        static void Postfix(StartOfRound __instance)
        {
            if(prefab==null) return;
            var list=__instance.unlockablesList.unlockables;
            index=list.FindIndex(i=>i.prefabObject==prefab || i.unlockableName==Title);
            if(index>=0) list[index].prefabObject=prefab;
            if(index<0)
            {
                index=list.Count;
                list.Add(new UnlockableItem{unlockableName=Title,prefabObject=prefab,
                    unlockableType=1,alwaysInStock=true,IsPlaceable=true,spawnPrefab=true,
                    maxNumber=1,canBeStored=true});
            }
            var cot=prefab.GetComponent<MedicalCot>();
            cot.place.unlockableID=cot.place.parentObject.unlockableID=index;
            var donor=list.FirstOrDefault(u=>u.prefabObject!=null && u.prefabObject!=prefab &&
                u.prefabObject.GetComponentInChildren<PlaceableShipObject>()?.placeObjectSFX!=null);
            if(donor!=null) cot.place.placeObjectSFX=donor.prefabObject.GetComponentInChildren<PlaceableShipObject>().placeObjectSFX;
            if(cot.place.mainMesh==null) CotModel.Build(cot);
        }
    }

    internal static void Shop(Terminal t,TerminalKeyword buy,TerminalNode sample,
        List<TerminalKeyword> words,List<CompatibleNoun> nouns)
    {
        if(index<0 || prefab==null) return;
        var item=StartOfRound.Instance.unlockablesList.unlockables[index];
        var query=item.shopSelectionNode;
        if(query==null)
        {
            query=Object.Instantiate(sample);
            query.name="LT buy medbay";
            query.buyItemIndex=-1;
            query.shipUnlockableID=index;
            query.creatureName="Medical Cot (medbay)";
            query.itemCost=Price;
            query.displayText="Install a Medical Cot aboard the ship for [totalCost] credits?\n\nCONFIRM or DENY.\n\n";
            query.terminalOptions=sample.terminalOptions.Select(o=>
            {
                if(o.noun?.word!="confirm") return o;
                var confirm=Object.Instantiate(o.result);
                confirm.buyItemIndex=-1;
                confirm.shipUnlockableID=index;
                confirm.itemCost=Price;
                confirm.buyUnlockable=true;
                confirm.displayText="Medical Cot installed. Move with B, rotate with R, store with X.\n\n";
                return new CompatibleNoun(o.noun,confirm);
            }).ToArray();
            item.shopSelectionNode=query;
        }
        foreach(string word in new[]{"medbay","medicalcot"})
        {
            var keyword=words.FirstOrDefault(w=>w!=null && w.word==word);
            if(keyword==null)
            {
                keyword=ScriptableObject.CreateInstance<TerminalKeyword>();
                keyword.name="LT "+word;
                keyword.word=word;
                keyword.defaultVerb=buy;
                words.Add(keyword);
            }
            nouns.RemoveAll(n=>n.noun==keyword);
            nouns.Add(new CompatibleNoun(keyword,query));
        }
        AddListing(t);
    }

    [HarmonyPatch(typeof(Terminal),"RotateShipDecorSelection")]
    static class Decor
    {
        static void Postfix(Terminal __instance)=>AddListing(__instance);
    }

    static void AddListing(Terminal terminal)
    {
        var list=StartOfRound.Instance?.unlockablesList?.unlockables;
        if(list==null || index<0 || index>=list.Count) return;
        var node=list[index].shopSelectionNode;
        if(node!=null && !terminal.ShipDecorSelection.Contains(node)) terminal.ShipDecorSelection.Add(node);
    }
}