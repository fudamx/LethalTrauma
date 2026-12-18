using System.Collections.Generic;
using UnityEngine;

namespace LethalTrauma;

internal sealed class HostGate
{
    readonly Dictionary<ulong,Packet> replies=new();
    readonly Queue<ulong> history=new();
    ulong highest;
    int packets,status;
    float reset;
    internal bool Admit(float now,bool telemetry,int scale=1)
    {
        if(now>=reset){ reset=now+1; packets=status=0; }
        return ++packets<=96*scale && (!telemetry || ++status<=32);
    }
    internal bool Begin(ulong ticket,out Packet result)
    {
        if(replies.TryGetValue(ticket,out result)) return false;
        if(ticket<=highest) return false;
        highest=ticket;
        return true;
    }
    internal void Remember(ulong ticket,Packet result)
    {
        if(history.Count>=64) replies.Remove(history.Dequeue());
        history.Enqueue(ticket);
        replies[ticket]=result;
    }
}

internal sealed partial class FieldSession
{
    partial void TickMasked();
    internal void AdvanceEnemies()=>TickMasked();
    readonly Dictionary<ulong,HostGate> gates=new();
    readonly Dictionary<ulong,float> damageUntil=new();
    internal void DamageEvent(ulong actor)
    {
        if(wire.Server) damageUntil[actor]=Time.time+2f;
    }
    int snapshot=-1;
    readonly HostGate total=new();
    Packet? decision;
    void Host(ulong sender,Packet p)
    {
        if(!gates.TryGetValue(sender,out var gate))
        {
            if(gates.Count>=128) return;
            gates[sender]=gate=new HostGate();
        }
        if(sender!=Id && (!gate.Admit(Time.time,p.Op==Op.Status) || !total.Admit(Time.time,false,8))) return;
        ulong ticket=p.Detail.High;
        if(ticket==0 || !(p.Op is Op.Drop or Op.Take or Op.Pickup or Op.Move or Op.Convert or Op.Complete ||
            p.Op==Op.RescueAction && p.Data==(int)RescueAction.Restock))
        {
            Handle(sender,p);
            return;
        }
        if(!gate.Begin(ticket,out var cached))
        {
            if(cached.Detail.High==ticket) Reply(sender,cached);
            else Reject(sender,ticket);
            return;
        }
        var previousDecision=decision;
        decision=null;
        try
        {
            Handle(sender,p);
            gate.Remember(ticket,decision??new Packet{Op=Op.Rejected,Actor=sender,CaseId=Cases.NoId,Detail=new Anatomy{High=ticket}});
        }
        finally { decision=previousDecision; }
    }
}
