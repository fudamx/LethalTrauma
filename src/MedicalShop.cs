using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
using Unity.Netcode;
using Object=UnityEngine.Object;

namespace LethalTrauma;

[HarmonyPatch(typeof(Terminal),"Start")]
internal static class MedicalShop
{
    static readonly Dictionary<Item,Supply> products=new();
    static readonly string[] words={"medicbag","bandage","splint","oxygen","painrelief","pulse",
        "pressure","airtank","medscanner","bloodbag","stretcher","epinephrine","prosthetic","bionic"};
    [HarmonyPriority(Priority.Last)]
    static void Postfix(Terminal __instance)=>Install(__instance);

    [HarmonyPatch(typeof(Terminal),"SetItemSales")]
    internal static class Sales
    {
        static void Postfix(Terminal __instance)
        {
            var prices=__instance.itemSalesPercentages;
            if(prices==null || __instance.buyableItemsList==null) return;
            for(int i=0;i<Math.Min(prices.Length,__instance.buyableItemsList.Length);i++)
            {
                var item=__instance.buyableItemsList[i];
                if(item!=null && (products.ContainsKey(item) || Bag(item))) prices[i]=100;
            }
        }
    }
    static bool Bag(Item i)=>i!=null && (i.itemId==492016 || i.itemName=="Medic Bag" || i.itemName=="Medkit");

    static bool compatible;
    internal static void Disable()=>compatible=false;
    static void Install(Terminal t)
    {
        if(!compatible) return;
        if(t.terminalNodes==null || t.buyableItemsList==null || StartOfRound.Instance?.allItemsList==null) return;
        var list=StartOfRound.Instance.allItemsList.itemsList;
        var template=list.FirstOrDefault(x=>x!=null && !x.twoHanded && x.spawnPrefab!=null &&
            x.spawnPrefab.GetComponent<GrabbableObject>()?.GetType()==typeof(PhysicsProp)
            && x.spawnPrefab.GetComponent<NetworkObject>()!=null);
        var buy=t.terminalNodes.allKeywords.FirstOrDefault(k=>k!=null && k.word=="buy");
        var sample=buy?.compatibleNouns.FirstOrDefault(n=>n.result!=null && n.result.buyItemIndex>=0 &&
            n.result.terminalOptions!=null && n.result.terminalOptions.Any(o=>o.noun!=null && o.noun.word=="confirm" && o.result!=null));
        if(template==null || buy==null || sample==null){Debug.LogWarning("[LT shop] Missing purchase template");return;}
        var items=t.buyableItemsList.ToList();
        int originalCount=items.Count;
        var keywords=t.terminalNodes.allKeywords.ToList();
        var nouns=buy.compatibleNouns.ToList();

        for(int i=0;i<words.Length;i++)
        {
            var kind=(Supply)i;
            int price=MedicalKit.Price(kind);
            int index=items.FindIndex(item=>i==0?Bag(item):products.TryGetValue(item,out var known) && known==kind);
            if(index<0)
            {
                var item=i==0?list.FirstOrDefault(Bag):Object.Instantiate(template);
                if(item==null && i==0)
                {
                    var belt=items.FirstOrDefault(x=>x!=null && x.spawnPrefab!=null && x.spawnPrefab.GetComponent<BeltBagItem>()!=null);
                    if(belt!=null)
                    {
                        item=Object.Instantiate(belt);
                        item.itemName="Medic Bag";
                        products[item]=Supply.Empty;
                    }
                }
                if(item==null) continue;
                if(i!=0)
                {
                    item.itemName=MedicalKit.Name(kind);
                    item.isScrap=false;
                    products[item]=kind;
                }
                index=items.Count;
                items.Add(item);
            }
            items[index].creditsWorth=price;
            items[index].highestSalePercentage=0;
            foreach(var n in nouns.Where(n=>n.result!=null && n.result.buyItemIndex==index))
            {
                n.result.itemCost=price;
                if(n.result.terminalOptions!=null)
                    foreach(var option in n.result.terminalOptions)
                        if(option.noun?.word=="confirm" && option.result!=null) option.result.itemCost=price;
            }
            string word=words[i];
            if(nouns.Any(n=>n.noun?.word==word && n.result?.buyItemIndex==index)) continue;
            var keyword=ScriptableObject.CreateInstance<TerminalKeyword>();
            keyword.word=word;keyword.name="LT "+word;keyword.defaultVerb=buy;
            var query=Object.Instantiate(sample.result);
            query.buyItemIndex=index;query.itemCost=price;
            query.displayText=$"Order [variableAmount] x {items[index].itemName} for [totalCost] credits?\n\nCONFIRM or DENY.\n\n";
            query.terminalOptions=sample.result.terminalOptions.Select(o=>
            {
                if(o.noun?.word!="confirm") return o;
                var confirm=Object.Instantiate(o.result);
                confirm.buyItemIndex=index;confirm.itemCost=price;
                confirm.displayText=$"Ordered [variableAmount] x {items[index].itemName}. Delivery by dropship.\n\n";
                return new CompatibleNoun(o.noun,confirm);
            }).ToArray();
            nouns.Add(new CompatibleNoun(keyword,query));
            keywords.Add(keyword);
            if(kind==Supply.Epinephrine && !nouns.Any(n=>n.noun?.word=="adrenaline"))
            {
                var alias=Object.Instantiate(keyword);
                alias.name="LT adrenaline";
                alias.word="adrenaline";
                keywords.Add(alias);
                nouns.Add(new CompatibleNoun(alias,query));
            }
        }
        MedicalCot.Shop(t,buy,sample.result,keywords,nouns);
        buy.compatibleNouns=nouns.ToArray();
        t.terminalNodes.allKeywords=keywords.ToArray();
        t.buyableItemsList=items.ToArray();
        // Terminal indexes vehicles after all items, in the same sales array.
        t.itemSalesPercentages=ShopPrices.Expand(t.itemSalesPercentages,originalCount,items.Count,t.buyableVehicles?.Length??0);
        for(int j=0;j<items.Count;j++)
            if(t.itemSalesPercentages[j]==0 || Bag(items[j]) || (items[j]!=null && products.ContainsKey(items[j]))) t.itemSalesPercentages[j]=100;
        Debug.Log("[LT shop] Medical catalog registered");
    }

    // Remember the actual purchased entry. Supplies share an existing registered network prefab.
    [HarmonyPatch(typeof(ItemDropship),"OpenShipDoorsOnServer")]
    internal static class Delivery
    {
        static void Register(Item item,GameObject instance)
        {
            if(!products.TryGetValue(item,out var kind)) return;
            var prop=instance.GetComponent<GrabbableObject>();
            if(kind==Supply.Empty)
            {
                Plugin.Instance?.DeliverCase(prop);
                return;
            }
            prop.SetScrapValue(0);
            Plugin.Instance?.Delivery(prop.NetworkObjectId,kind,instance.transform.position);
        }
        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions,ILGenerator generator)
        {
            var ordered=generator.DeclareLocal(typeof(Item));
            var codes=instructions.ToList();
            int prefab=codes.FindIndex(c=>c.LoadsField(AccessTools.Field(typeof(Item),"spawnPrefab")));
            int spawn=codes.FindIndex(c=>c.operand is MethodInfo m && m.DeclaringType==typeof(NetworkObject) && m.Name=="Spawn");
            compatible=false;
            if(!AuditRules.Unique(codes.Count(c=>c.LoadsField(AccessTools.Field(typeof(Item),"spawnPrefab")))) ||
                !AuditRules.Unique(codes.Count(c=>c.operand is MethodInfo m && m.DeclaringType==typeof(NetworkObject) && m.Name=="Spawn")) ||
                prefab<0 || spawn<=prefab || spawn+1>=codes.Count || !codes[spawn+1].IsLdloc())
            { Debug.LogWarning("[LT shop] Unknown dropship layout");return codes; }
            codes.InsertRange(spawn+1,new[]{new CodeInstruction(OpCodes.Ldloc,ordered),codes[spawn+1].Clone(),
                new CodeInstruction(OpCodes.Call,AccessTools.Method(typeof(Delivery),nameof(Register)))});
            codes.InsertRange(prefab,new[]{new CodeInstruction(OpCodes.Dup),new CodeInstruction(OpCodes.Stloc,ordered)});
            compatible=true;
            return codes;
        }
    }
}
