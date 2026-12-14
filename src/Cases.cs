using System;
using System.Collections.Generic;
using System.Text;
using GameNetcodeStuff;

namespace LethalTrauma;

// A case follows a live network object, not the player or the slot containing it.
internal sealed class Cases
{
    internal const ulong NoId = ulong.MaxValue;
    private readonly Dictionary<ulong, (GrabbableObject item, MedicalKit kit)> books = new();
    private readonly Dictionary<GrabbableObject, bool> matches = new();
    private readonly HashSet<string> aliases = new(StringComparer.OrdinalIgnoreCase);
    internal Cases(string extra = "")
    {
        foreach (var value in ("Medkit;Medic Bag;First aid;First aid kit;First aid box;Medical kit;Medical bag;Med pack;" +
            "Health kit;Health pack;Med bag;FirstAidKitItem;MedkitItem;Аптечка;Медицинская аптечка;Аптечка первой помощи;" +
            extra).Split(';'))
        {
            string key = Key(value);
            if (key.Length != 0) aliases.Add(key);
        }
    }

    private static string Key(string? name)
    {
        if (string.IsNullOrEmpty(name)) return "";
        var text = new StringBuilder();
        foreach (char ch in name!.Replace("(Clone)", ""))
            if (char.IsLetterOrDigit(ch)) text.Append(ch);
        return text.ToString();
    }

    // Display names may be translated. The original prefab and configured item ID
    // are also available when reading the round's live item list.
    private bool Matches(Item item) =>
        aliases.Contains(Key(item.itemName)) || aliases.Contains("id" + item.itemId) ||
        (item.spawnPrefab != null && aliases.Contains(Key(item.spawnPrefab.name)));

    internal string? Catalog(StartOfRound round)
    {
        if (round.allItemsList == null || round.allItemsList.itemsList == null ||
            round.allItemsList.itemsList.Count == 0) return null;
        var found = new List<string>();
        foreach (var item in round.allItemsList.itemsList)
        {
            if (item == null) continue;
            var prefab = item.spawnPrefab;
            var obj = prefab != null ? prefab.GetComponent<GrabbableObject>() : null;
            if (obj is BeltBagItem) continue;
            if (Matches(item) || (obj != null && aliases.Contains(Key(obj.GetType().Name))))
                found.Add(item.itemName + " (id" + item.itemId + ")");
        }
        return found.Count == 0 ? "no match. Hold an empty Belt Bag and press the medical case key." :
            string.Join(", ", found);
    }

    internal bool Native(GrabbableObject? obj)
    {
        if (obj == null || obj.itemProperties == null || obj is BeltBagItem) return false;
        if (matches.TryGetValue(obj, out bool found)) return found;
        found = Matches(obj.itemProperties) || aliases.Contains(Key(obj.name)) ||
            aliases.Contains(Key(obj.GetType().Name));
        matches[obj] = found;
        return found;
    }

    internal static ulong Id(GrabbableObject? obj) => obj != null && obj.IsSpawned ? obj.NetworkObjectId : NoId;
    internal static GrabbableObject? Held(PlayerControllerB? p) => p != null && p.isHoldingObject
        ? p.currentlyHeldObjectServer : null;

    internal static bool Convertible(GrabbableObject? obj) => obj is BeltBagItem bag &&
        bag.objectsInBag != null && bag.objectsInBag.Count == 0 && bag.currentPlayerChecking == null &&
        bag.insideAnotherBeltBag == null;

    internal MedicalKit? Get(GrabbableObject? item)
    {
        if (item == null || !item.IsSpawned) return null;
        return books.TryGetValue(item.NetworkObjectId, out var value) && ReferenceEquals(value.item, item) ?
            value.kit : null;
    }

    internal bool IsCase(GrabbableObject? obj) => Get(obj) != null || Native(obj);
    internal MedicalKit Mount(GrabbableObject item)
    {
        var existing = Get(item);
        if (existing != null) return existing;
        var kit = new MedicalKit(item.NetworkObjectId);
        books[item.NetworkObjectId] = (item, kit);
        return kit;
    }

    internal IEnumerable<MedicalKit> Live()
    {
        foreach (var pair in books)
            if (Id(pair.Value.item) == pair.Key) yield return pair.Value.kit;
    }

    internal void ForgetDespawned()
    {
        var gone = new List<ulong>();
        foreach (var pair in books)
            if (Id(pair.Value.item) != pair.Key) gone.Add(pair.Key);
        foreach (var id in gone) books.Remove(id);
        matches.Clear();
    }

    internal void Clear() { books.Clear(); matches.Clear(); }

    // Only the payload gets the 50% discount. The original game accounts for the empty shell.
    internal float Payload(PlayerControllerB p)
    {
        var items = p.ItemSlots;
        float lbs = 0;
        var held = Held(p);
        var utility = p.ItemOnlySlot;
        if (items != null)
        {
            for (int i = 0; i < items.Length; i++)
            {
                var obj = items[i];
                if (obj == null || Array.IndexOf(items, obj, 0, i) >= 0) continue;
                lbs += Get(obj)?.Pounds ?? 0;
            }
        }
        if (utility != null && (items == null || Array.IndexOf(items,utility) < 0))
            lbs += Get(utility)?.Pounds ?? 0;
        if (held != null && held != utility && (items == null || Array.IndexOf(items,held) < 0))
            lbs += Get(held)?.Pounds ?? 0;
        return lbs;
    }
}

internal static class StockCode
{
    internal static int Encode(MedicalKit? kit,Supply kind)=>kit!=null?4096+kit.Pack():
        MedicalKit.Accepts(kind)?(int)kind:0;
    internal static bool Valid(int code)
    {
        if(code>=256 && code<=260) return true;
        if(code<4096) return code>0 && code<=(int)Supply.Monitor;
        if(code>8191) return false;
        for(int i=0;i<4;i++) if(((code>>(3*i))&7)>(int)Supply.Monitor) return false;
        return true;
    }
}
