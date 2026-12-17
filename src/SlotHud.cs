using System.Collections.Generic;
using GameNetcodeStuff;
using UnityEngine;

namespace LethalTrauma;

internal sealed class SlotHud
{
    // Fractures restrict new pickups. Keep existing items accessible wherever they were stored.
    internal static bool Visible(TraumaState body,PlayerControllerB p,int index)
    {
        int n=body.Slots(p.ItemSlots.Length);
        if(index<0 || index>=n) return false;
        if(body.Capacity>=n || p.ItemSlots[index]!=null) return true;
        int available=body.Capacity;
        for(int i=0;i<n;i++)
            if(i<index || p.ItemSlots[i]!=null) available--;
        return available>0;
    }

    private readonly Dictionary<CanvasGroup,(float alpha,bool blocks)> saved=new();
    private readonly HashSet<CanvasGroup> active=new();
    private readonly List<CanvasGroup> restore=new();

    readonly Dictionary<Component,CanvasGroup> groups=new();
    private void Hide(Component? element)
    {
        if(element==null) return;
        if(!groups.TryGetValue(element,out var group) || group==null)
        {
            var obj=element.gameObject;
            group=obj.GetComponent<CanvasGroup>();
            if(group==null) group=obj.AddComponent<CanvasGroup>();
            groups[element]=group;
        }
        if(!active.Add(group)) return;
        if(!saved.ContainsKey(group)) saved[group]=(group.alpha,group.blocksRaycasts);
        if(group.alpha!=0) group.alpha=0;
        if(group.blocksRaycasts) group.blocksRaycasts=false;
    }

    internal void Refresh(TraumaState body,PlayerControllerB? p)
    {
        if(!body.RestrictedHands && saved.Count==0) return;
        active.Clear();
        var hud=HUDManager.Instance;
        if(p!=null && !p.isPlayerDead && p.ItemSlots!=null && hud!=null && body.RestrictedHands)
        {
            for(int i=0;i<p.ItemSlots.Length;i++)
            {
                if(Visible(body,p,i)) continue;
                if(hud.itemSlotIconFrames!=null && i<hud.itemSlotIconFrames.Length) Hide(hud.itemSlotIconFrames[i]);
                if(hud.itemSlotIcons!=null && i<hud.itemSlotIcons.Length) Hide(hud.itemSlotIcons[i]);
            }
            if(!body.Utility)
            {
                Hide(hud.itemOnlySlotIconFrame);
                Hide(hud.itemOnlySlotIcon);
                Hide(hud.utilitySlotKeyText);
            }
        }
        RestoreUnused();
    }

    internal void Clear() { groups.Clear();active.Clear(); RestoreUnused(); }
    private void RestoreUnused()
    {
        restore.Clear();
        foreach(var pair in saved)
        {
            var group=pair.Key;
            if(group!=null && active.Contains(group)) continue;
            if(group!=null)
            {
                group.alpha=pair.Value.alpha;
                group.blocksRaycasts=pair.Value.blocks;
            }
            restore.Add(pair.Key);
        }
        foreach(var group in restore) saved.Remove(group);
    }
}
