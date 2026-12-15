using System;
using System.Collections.Generic;
using GameNetcodeStuff;

namespace LethalTrauma;

internal sealed partial class FieldSession
{
    // NetworkObjectId survives dropping, pocketing and handing the item to another player.
    sealed class Cylinder
    {
        internal float Gas=1, Due;
        internal ulong Owner=Cases.NoId, Wearer=Cases.NoId, Mask=Cases.NoId, MaskOwner=Cases.NoId;
        internal void Unclip()=>Owner=Wearer=Mask=MaskOwner=Cases.NoId;
        internal Packet State(ulong id)=>new Packet { Op=Op.Circuit, CaseId=id, Actor=Wearer,
            Peer=Mask, Data=(int)Math.Round(Gas*10000) };
    }
    readonly Dictionary<ulong,Cylinder> tanks=new();
    partial void MountGauge(Packet p);

    internal float Pressure(ulong id)=>tanks.TryGetValue(id,out var tank)?tank.Gas:0;
    internal float SupplyPressure(ulong player)
    {
        foreach(var tank in tanks.Values)
            if(tank.Wearer==player) return tank.Gas;
        return -1;
    }
    internal void SetPressure(ulong id,int units)
    {
        if(!wire.Server || !tanks.TryGetValue(id,out var tank)) return;
        tank.Gas=Math.Clamp(units,0,10000)/10000f;
        if(tank.Gas<=0) tank.Unclip();
        Announce(tank.State(id));
    }
    void ReadPressure(Packet p)
    {
        if(wire.Server) return;
        if(!tanks.TryGetValue(p.CaseId,out var tank)) tanks[p.CaseId]=tank=new Cylinder();
        tank.Wearer=p.Actor;
        tank.Mask=p.Peer;
        tank.Gas=Math.Clamp(p.Data,0,10000)/10000f;
    }
    bool CanPack(ulong id)
    {
        if(tanks.TryGetValue(id,out var tank) && (tank.Gas<1 || tank.Wearer!=Cases.NoId)) return false;
        foreach(var active in tanks.Values) if(active.Mask==id) return false;
        return true;
    }

    ulong FindGear(ulong player,Supply kind,ulong id=Cases.NoId)
    {
        var p=World.Player(player);
        if(p==null) return Cases.NoId;
        bool Match(GrabbableObject? item)=>Held(item)==kind && (id==Cases.NoId || Cases.Id(item)==id);
        if(Match(p.ItemOnlySlot)) return Cases.Id(p.ItemOnlySlot);
        if(p.ItemSlots!=null)
            foreach(var item in p.ItemSlots) if(Match(item)) return Cases.Id(item);
        return Cases.NoId;
    }

    internal void Connect(ulong target)=>Request(new Packet{Op=Op.Connect,
        CaseId=Cases.Id(Cases.Held(World.Player(Id))),Peer=target});

    void ConnectGear(ulong sender,Packet p,GrabbableObject? held)
    {
        var kind=Held(held);
        if(Cases.Id(held)!=p.CaseId || (kind!=Supply.Tank && kind!=Supply.Oxygen)) return;
        foreach(var pair in tanks)
        {
            var active=pair.Value;
            if(active.Wearer==Cases.NoId || (pair.Key!=p.CaseId && active.Mask!=p.CaseId)) continue;
            if(active.Owner!=sender && active.MaskOwner!=sender && active.Wearer!=sender) return;
            active.Unclip();
            Announce(active.State(pair.Key));
            return;
        }
        ulong wearer=p.Peer;
        if(!World.Alive(wearer) || (sender!=wearer && !World.WithinReach(sender,wearer)) ||
            SupplyPressure(wearer)>=0) { Reject(sender); return; }
        ulong id=FindGear(sender,Supply.Tank,kind==Supply.Tank?p.CaseId:Cases.NoId);
        ulong maskOwner=kind==Supply.Oxygen?sender:wearer;
        ulong mask=FindGear(maskOwner,Supply.Oxygen,kind==Supply.Oxygen?p.CaseId:Cases.NoId);
        if(mask==Cases.NoId && maskOwner!=sender)
        {
            maskOwner=sender;
            mask=FindGear(sender,Supply.Oxygen);
        }
        if(mask==Cases.NoId || !CanPack(mask) || !tanks.TryGetValue(id,out var tank) ||
            tank.Gas<=0 || tank.Wearer!=Cases.NoId)
        { Reject(sender); return; }
        tank.Owner=sender;
        tank.Wearer=wearer;
        tank.MaskOwner=maskOwner;
        tank.Mask=mask;
        tank.Due=.4f;
        Announce(tank.State(id));
    }

    internal void TickGas(float dt)
    {
        if(wire.Server)
        foreach(var pair in tanks)
        {
            var tank=pair.Value;
            if(tank.Wearer==Cases.NoId) continue;
            var wearer=World.Player(tank.Wearer);
            if(wearer==null || !World.Alive(tank.Wearer) || !World.Alive(tank.Owner) ||
                FindGear(tank.Owner,Supply.Tank,pair.Key)==Cases.NoId ||
                FindGear(tank.MaskOwner,Supply.Oxygen,tank.Mask)==Cases.NoId ||
                (tank.Owner!=tank.Wearer && !World.WithinReach(tank.Owner,tank.Wearer)))
                tank.Unclip();
            else
            {
                tank.Gas=Math.Max(0,tank.Gas-dt*(wearer.isSprinting?1.8f:1f)/120f);
                if(tank.Gas<=0) tank.Unclip();
                else if((tank.Due-=dt)>0) continue;
            }
            tank.Due=.4f;
            Announce(tank.State(pair.Key));
        }
        body.Life.Sealed=SupplyPressure(Id)>0;
    }
}
