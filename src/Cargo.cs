using System;
using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace LethalTrauma;

internal static partial class Native
{
    internal static int PartCode(GrabbableObject g)=>table.TryGetValue(Cases.Id(g),out var value) && value.part?
        256+value.packet.Data:0;
    internal static Item SaveTemplate(GrabbableObject g)=>
        table.TryGetValue(Cases.Id(g),out var e) && e.original!=null ? e.original:g.itemProperties;
}

public sealed partial class Plugin
{
    partial void RestoreCargo(FieldSession session)
    {
        if(!session.HostTraces) return;
        for(int i=Cargo.pending.Count-1;i>=0;i--)
        {
            var (g,code)=Cargo.pending[i];
            if(g!=null && !g.IsSpawned) continue;
            Cargo.pending.RemoveAt(i);
            if(g==null) continue;
            if(code<0)
            {
                session.Deliver(g.NetworkObjectId,Supply.Tank,g.transform.position);
                session.SetPressure(g.NetworkObjectId,-1-code);
            }
            else if(code>=4096)
            {
                Storage.Mount(g).Load(code-4096);
                session.DeliverCase(g);
            }
            else if(code>=256) session.RestorePart(g,code-256);
            else session.Deliver(g.NetworkObjectId,(Supply)code,g.transform.position);
        }
    }
    internal int CargoCode(GrabbableObject g)=>field!=null && field.Held(g)==Supply.Tank
        ? -1-(int)Math.Round(field.Pressure(Cases.Id(g))*10000)
        : StockCode.Encode(Storage.Get(g),field?.Held(g)??Supply.Empty);
}

// Keep vanilla item IDs and the game's own item data intact. Match by save order
// and prefab identity, including when several items occupy the same position.
internal static class Cargo
{
    const string Key="LethalTrauma_Cargo_v1";
    internal static readonly List<(GrabbableObject,int)> pending=new();
    static readonly List<int> saved=new();
    static int[] loaded=Array.Empty<int>();
    static void Capture(GrabbableObject g)
    {
        saved.Add(Native.SaveTemplate(g).itemId);
        int part=Native.PartCode(g);
        saved.Add(part!=0?part:Plugin.Instance?.CargoCode(g)??0);
    }
    static void Queue(GrabbableObject g,int index)
    {
        if(g==null || index<0 || index>=loaded.Length/2 || g.itemProperties.itemId!=loaded[index*2]) return;
        int code=loaded[index*2+1];
        if(StockCode.Valid(code)) pending.Add((g,code));
    }
    [HarmonyPatch(typeof(GameNetworkManager),"SaveItemsInShip")]
    internal static class Save
    {
        static void Prefix()=>saved.Clear();
        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> source)
        {
            var list=new List<CodeInstruction>(source);
            var position=AccessTools.PropertyGetter(typeof(Transform),"position");
            var field=AccessTools.Field(typeof(GrabbableObject),"itemProperties");
            for(int i=0;i<list.Count;i++)
            {
                var c=list[i];
                if(i>0 && i+1<list.Count && list[i-1].opcode==OpCodes.Ldelem_Ref &&
                    c.Calls(AccessTools.PropertyGetter(typeof(Component),"transform")) && list[i+1].Calls(position))
                {
                    yield return new CodeInstruction(OpCodes.Dup);
                    yield return new CodeInstruction(OpCodes.Call,AccessTools.Method(typeof(Cargo),nameof(Capture)));
                }
                if(c.LoadsField(field))
                {
                    c.opcode=OpCodes.Call;
                    c.operand=AccessTools.Method(typeof(Native),nameof(Native.SaveTemplate));
                }
                yield return c;
            }
        }
        static void Postfix(GameNetworkManager __instance)
        {
            try { ES3.Save(Key,saved.ToArray(),__instance.currentSaveFileName); }
            catch(Exception e) { Debug.LogWarning("[LT cargo] save "+e.Message); }
        }
    }
    [HarmonyPatch(typeof(StartOfRound),"LoadShipGrabbableItems")]
    internal static class Load
    {
        static void Prefix()
        {
            pending.Clear();loaded=Array.Empty<int>();
            try
            {
                var file=GameNetworkManager.Instance.currentSaveFileName;
                if(ES3.KeyExists(Key,file)) loaded=ES3.Load<int[]>(Key,file)??Array.Empty<int>();
            }
            catch(Exception e) { Debug.LogWarning("[LT cargo] load "+e.Message); }
        }
        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> source)
        {
            var list=new List<CodeInstruction>(source);
            for(int i=0;i<list.Count;i++)
            {
                var c=list[i];
                yield return c;
                if(i>=6 && c.operand is System.Reflection.MethodInfo method && method.Name=="GetComponent" &&
                    method.ReturnType==typeof(GrabbableObject) && list[i-5].opcode==OpCodes.Ldelem &&
                    list[i-6].IsLdloc())
                {
                    yield return new CodeInstruction(OpCodes.Dup);
                    yield return new CodeInstruction(list[i-6].opcode,list[i-6].operand);
                    yield return new CodeInstruction(OpCodes.Call,AccessTools.Method(typeof(Cargo),nameof(Queue)));
                }
            }
        }
    }
}

internal sealed partial class FieldSession
{
    internal void RestorePart(GrabbableObject g,int limb)
    {
        if(!wire.Server) return;
        var packet=new Packet{Op=Op.Part,Actor=Id,Peer=g.NetworkObjectId,Arg=++nextPart,
            Data=limb,Point=g.transform.position,Stock=1};
        Announce(Native.PackLanding(packet));
    }
}
