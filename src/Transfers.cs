using System.Collections.Generic;
using UnityEngine;

namespace LethalTrauma;

// The host owns the floor position and the single carrier of every part or passenger.
// CarryState.Arg is zero for a survivor, positive for a part, and -1 for release.
internal enum Rescue { None, Support, Drag, Stretcher, Carry, Litter }

internal sealed partial class FieldSession
{
    private readonly Dictionary<int,Packet> parts = new();
    private readonly Dictionary<ulong,Packet> loads = new();
    private readonly Dictionary<ulong,ulong> riders = new();
    private readonly List<ulong> releaseQueue = new();
    private readonly Dictionary<ulong,Report> losses = new();
    // A single host snapshot owns both rescuers. CaseId stores the second rescuer only on stretchers.
    private readonly Dictionary<ulong,ulong> helpers=new();
    private int nextPart;
    private bool landed=StartOfRound.Instance!=null && StartOfRound.Instance.shipHasLanded;
    internal Rescue Mode(ulong id)
    {
        if(riders.TryGetValue(id,out var lead) || helpers.TryGetValue(id,out lead)) id=lead;
        return loads.TryGetValue(id,out var load) && load.Arg==0?(Rescue)load.Data:Rescue.None;
    }
    internal ulong Partner(ulong lead)=>loads.TryGetValue(lead,out var load) && load.Data==(int)Rescue.Stretcher?
        load.CaseId:Cases.NoId;
    internal static Rescue Select(Report state,bool crouch)
    {
        if(crouch || (state&Report.Down)!=0 || (state&Report.LostLegs)==Report.LostLegs) return Rescue.Drag;
        if((state&(Report.Leg|Report.LostLegs|Report.Pelvis))!=0) return Rescue.Support;
        return Rescue.Carry;
    }
    internal void Transition(bool now,bool leaving)
    {
        if(!leaving && landed==now) return;
        landed=now;
        if(wire.Server)
        {
            releaseQueue.Clear();
            releaseQueue.AddRange(loads.Keys);
            foreach(var lead in releaseQueue) Release(lead);
        }
        else if(BusyWithCarry(Id)) PutDown();
    }
    private float nextSweep;

    internal bool Passenger(ulong id, out ulong carrier) => riders.TryGetValue(id, out carrier);
    internal bool BusyWithCarry(ulong id) => loads.ContainsKey(id) || riders.ContainsKey(id) || helpers.ContainsKey(id);
    internal Report Missing(ulong id) => losses.TryGetValue(id, out var r) ? r : Report.None;

    internal void Lift(ulong patient, int part = 0) =>
        Request(new Packet { Op = Op.Lift, Peer = patient, Arg = part });
    internal void PutDown() => Request(new Packet { Op = Op.Release });

    private void CheckLoss(ulong sender, Report prior, Report current,Vector3 impulse)
    {
        if ((current & Report.Active) == 0) return;
        var now = current & (Report.Loss | Report.Head | Report.Spring);
        losses[sender] = now;
        for (int i=0; i<=4; i++)
        {
            var flag = TraumaState.Flag((Limb)i);
            if ((now & ~prior & flag) == 0) continue;
            var point = TraumaWorld.Landing(sender, (Limb)i);
            var part=new Packet { Op=Op.Part, Actor=sender, Peer=Native.Create(point), Detail=new Anatomy{Low=SeverRules.Encode(impulse),High=TraumaWorld.Appearance(sender)}, Arg=++nextPart, Data=i, Point=point };
            Announce(Native.PackLanding(part));
        }
    }

    private void SendTransfers(ulong to)
    {
        if (to == Id) return;
        foreach (var x in members)
        {
            // A snapshot must not renew an expired status or replay a finished blink.
            if(x.Key==to || !reports.TryGetValue(x.Key,out var status)) continue;
            var state=Read(x.Key);
            if((state&Report.Active)==0) continue;
            appearance.TryGetValue(x.Key,out var view);
            Reply(to,new Packet { Op=Op.Status, Stress=status.statusByte, Actor=x.Key,
                Peer=view.pose, CaseId=view.bag, Data=(int)state, Arg=x.Value.Reading, Detail=x.Value.Detail });
        }
        foreach (var item in parts.Values)
        {
            var snapshot = item;
            snapshot.Stock = 1;
            Reply(to, snapshot);
        }
        foreach (var load in loads.Values) Reply(to,load);
    }

    partial void FreshCut(Packet msg);
    private void ReceiveTransfer(Packet msg)
    {
        if (msg.Op == Op.Part)
        {
            if(StartOfRound.Instance==null || msg.Peer==Cases.NoId || parts.ContainsKey(msg.Arg)) return;
            var encoded=msg;
            msg=Native.UnpackLanding(msg);
            TraumaWorld.Spawn(msg.Arg, msg.Actor, (Limb)msg.Data, msg.Point, msg.Stock == 0,(uint)msg.Detail.High);
            parts[msg.Arg]=encoded;
            Native.Register(msg,true);
            if(msg.Stock==0) FreshCut(msg);
            return;
        }
        if (loads.TryGetValue(msg.Actor, out var old))
        {
            if (old.Arg == 0)
            {
                riders.Remove(old.Peer);
                if(old.Data==(int)Rescue.Stretcher) helpers.Remove(old.CaseId);
                if(msg.Arg<0) TraumaWorld.HideStretcher(old.Peer);
            }
            else if (parts.TryGetValue(old.Arg, out var item))
            {
                item.Point = msg.Point;
                parts[item.Arg] = item;
                TraumaWorld.SetHolder(item.Arg, Cases.NoId, item.Point);
            }
            loads.Remove(msg.Actor);
        }
        if (msg.Arg >= 0)
        {
            loads[msg.Actor] = msg;
            if (msg.Arg == 0)
            {
                riders[msg.Peer] = msg.Actor;
                if(msg.Data==(int)Rescue.Stretcher) helpers[msg.CaseId]=msg.Actor;
            }
            else TraumaWorld.SetHolder(msg.Arg, msg.Actor, msg.Point);
        }
        body.Carried = riders.ContainsKey(Id);
        body.Carrying = loads.TryGetValue(Id, out var held) && held.Arg == 0 || helpers.ContainsKey(Id);
        body.Transport=Mode(Id);
        body.Tactical=loads.TryGetValue(helpers.TryGetValue(Id,out var driver)?driver:Id,out var trip) && trip.Stock>0;
        body.HoldingPart = held.Arg > 0;
        if (body.Carried || body.Occupied) body.Cancel();
    }

    private bool ValidCarrier(ulong carrier, bool patient,int stretcher=0)
    {
        var p = World.Player(carrier);
        if (p == null || !members.TryGetValue(carrier, out var member) || Time.time-member.Seen>3.5f || p.fallValue < -8f) return false;
        if(stretcher>0)
        {
            if(!drops.TryGetValue(stretcher,out var gear) || gear.Data!=(int)Supply.Stretcher ||
               Cases.Id(Cases.Held(p))!=gear.Peer) return false;
        }
        else if(p.isHoldingObject) return false;
        var state = member.State;
        if ((state & (Report.Active | Report.Down | Report.Head)) != Report.Active ||
            (state & Report.LostArms) == Report.LostArms || p.isGrabbingObjectAnimation ||
            (stretcher==0 && (p.isClimbingLadder || p.inSpecialInteractAnimation || p.inVehicleAnimation))) return false;
        return !patient || (state & (Report.Loss | Report.Leg | Report.Arm | Report.Pelvis)) == 0;
    }

    private bool ValidPatient(ulong id,bool secured=false) => members.TryGetValue(id, out var patient) &&
        (patient.State & (Report.Active | Report.Head)) == Report.Active &&
        Time.time-patient.Seen<=3.5f && (secured || (patient.State & (Report.Loss | Report.Down | Report.Leg | Report.Pelvis | Report.Prone | Report.Heavy)) != 0) && World.Alive(id) && TraumaWorld.CanMove(id);

    private void TryLift(ulong sender, Packet request)
    {
        int stretcher=request.Arg==0 && supplies.TryGetValue(Cases.Id(Cases.Held(World.Player(sender))),out var itemHeld) &&
            itemHeld.Data==(int)Supply.Stretcher?itemHeld.Arg:0;
        if (StartOfRound.Instance.shipIsLeaving || BusyWithCarry(sender) || !ValidCarrier(sender,request.Arg==0,stretcher))
        { Reject(sender); return; }
        if (request.Arg == 0)
        {
            if(stretcher==0 && sender!=request.Peer && riders.TryGetValue(request.Peer,out var lead) &&
                loads.TryGetValue(lead,out var group) && group.Data!=(int)Rescue.Stretcher &&
                ValidPatient(request.Peer,group.Stock>0) && ValidCarrier(lead,true,group.Stock) && World.WithinReach(sender,request.Peer) &&
                TraumaWorld.Together(sender,lead))
            {
                group.Data=(int)Rescue.Stretcher;
                group.CaseId=sender;
                Announce(group);
                return;
            }
            if (sender == request.Peer || BusyWithCarry(request.Peer) || !ValidPatient(request.Peer) ||
                !World.WithinReach(sender, request.Peer)) { Reject(sender); return; }
        }
        else
        {
            if (!parts.TryGetValue(request.Arg, out var item) || !World.WithinReach(sender, item.Point))
            { Reject(sender); return; }
            foreach (var held in loads.Values)
                if (held.Arg == request.Arg) { Reject(sender); return; }
        }
        Announce(new Packet { Op=Op.CarryState, Actor=sender, Peer=request.Arg==0 ? request.Peer : Cases.NoId, Arg=request.Arg,
            Stock=stretcher, Data=stretcher>0?(int)Rescue.Litter:request.Arg==0?(int)Select(members[request.Peer].State,World.Player(sender)!.isCrouching):0, CaseId=Cases.NoId });
    }

    private void Release(ulong sender)
    {
        if (riders.TryGetValue(sender, out var carrier) || helpers.TryGetValue(sender,out carrier)) sender = carrier;
        if (!loads.TryGetValue(sender, out var load)) return;
        Vector3 point = default;
        if (load.Arg > 0 && parts.TryGetValue(load.Arg, out var part))
        {
            var p = World.Player(sender);
            if (p == null || !World.Floor(p,out point)) point = TraumaWorld.LastPoint(load.Arg, part.Point);
        }
        Announce(new Packet { Op=Op.CarryState, Actor=sender, Arg=-1, Point=point });
    }

    readonly List<int> stale=new();
    private void PurgeMissing()
    {
        stale.Clear();
        foreach(var pair in parts)
            if(!AuditRules.Live(World.ObjectById(pair.Value.Peer),pair.Value.Peer)) stale.Add(pair.Key);
        foreach(int id in stale) parts.Remove(id);
        stale.Clear();
        foreach(var pair in drops)
            if(!AuditRules.Live(World.ObjectById(pair.Value.Peer),pair.Value.Peer)) stale.Add(pair.Key);
        foreach(int id in stale) {drops.Remove(id);Forget(id);}
        CasesByItem.ForgetDespawned();
    }
    private void Sweep()
    {
        if (Time.time < nextSweep) return;
        nextSweep = Time.time + .2f;
        PurgeMissing();
        releaseQueue.Clear();
        foreach (var x in loads)
        {
            var load = x.Value;
            if(load.Stock>0 && load.Data==(int)Rescue.Stretcher &&
                (!ValidCarrier(load.CaseId,true) || !TraumaWorld.Together(load.Actor,load.CaseId)))
            {
                releaseQueue.Add(x.Key);
                continue;
            }
            if (!ValidCarrier(load.Actor,load.Arg==0,load.Stock) || (load.Arg == 0 &&
                (!ValidPatient(load.Peer,load.Stock>0) || (load.Stock==0 && !TraumaWorld.Together(load.Actor,load.Peer)) ||
                 (load.Data==(int)Rescue.Support && (members[load.Peer].State&Report.Down)!=0) ||
                 (load.Data==(int)Rescue.Stretcher && (!ValidCarrier(load.CaseId,true) ||
                  !TraumaWorld.Together(load.Actor,load.CaseId) || !TraumaWorld.Together(load.CaseId,load.Peer))))))
                releaseQueue.Add(x.Key);
        }
        foreach (ulong sender in releaseQueue)
        {
            if(loads.TryGetValue(sender,out var load) && load.Stock>0 && load.Data==(int)Rescue.Stretcher &&
                ValidCarrier(sender,true,load.Stock) && ValidPatient(load.Peer,load.Stock>0))
            {
                load.CaseId=Cases.NoId;
                load.Data=(int)Rescue.Litter;
                Announce(load);
            }
            else Release(sender);
        }
    }

    private void ClearTransfers()
    {
        helpers.Clear();body.Transport=Rescue.None;loads.Clear(); riders.Clear(); parts.Clear(); losses.Clear();
        releaseQueue.Clear();
        body.Tactical = body.Carried = body.Carrying = body.HoldingPart = false;
        TraumaWorld.Clear();
    }
}
