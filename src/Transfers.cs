using System.Collections.Generic;
using UnityEngine;

namespace LethalTrauma;

// The host owns the floor position and the single carrier of every part or passenger.
// CarryState.Arg is zero for a survivor, positive for a part, and -1 for release.
internal sealed partial class FieldSession
{
    private readonly Dictionary<int,Packet> parts = new();
    private readonly Dictionary<ulong,Packet> loads = new();
    private readonly Dictionary<ulong,ulong> riders = new();
    private readonly List<ulong> releaseQueue = new();
    private readonly Dictionary<ulong,Report> losses = new();
    private int nextPart;
    private float nextSweep;

    internal bool Passenger(ulong id, out ulong carrier) => riders.TryGetValue(id, out carrier);
    internal bool BusyWithCarry(ulong id) => loads.ContainsKey(id) || riders.ContainsKey(id);
    internal Report Missing(ulong id) => losses.TryGetValue(id, out var r) ? r : Report.None;

    internal void Lift(ulong patient, int part = 0) =>
        Request(new Packet { Op = Op.Lift, Peer = patient, Arg = part });
    internal void PutDown() => Request(new Packet { Op = Op.Release });

    private void CheckLoss(ulong sender, Report prior, Report current)
    {
        if ((current & Report.Active) == 0) return;
        var now = current & (Report.Loss | Report.Head | Report.Spring);
        losses[sender] = now;
        for (int i=0; i<=4; i++)
        {
            var flag = TraumaState.Flag((Limb)i);
            if ((now & ~prior & flag) == 0) continue;
            var point = TraumaWorld.Landing(sender, (Limb)i);
            var part=new Packet { Op=Op.Part, Actor=sender, Peer=Native.Create(point), Arg=++nextPart, Data=i, Point=point };
            Announce(Native.PackLanding(part));
        }
    }

    private void SendTransfers(ulong to)
    {
        if (to == Id) return;
        foreach (var x in members)
            Reply(to,new Packet { Op=Op.Status, Actor=x.Key, Data=(int)x.Value.State, Arg=x.Value.Reading });
        foreach (var item in parts.Values)
        {
            var snapshot = item;
            snapshot.Stock = 1;
            Reply(to, snapshot);
        }
        foreach (var load in loads.Values) Reply(to,load);
    }

    private void ReceiveTransfer(Packet msg)
    {
        if (msg.Op == Op.Part)
        {
            parts[msg.Arg] = msg;
            msg=Native.UnpackLanding(msg);
            TraumaWorld.Spawn(msg.Arg, msg.Actor, (Limb)msg.Data, msg.Point, msg.Stock == 0);
            Native.Register(msg,true);
            return;
        }
        if (loads.TryGetValue(msg.Actor, out var old))
        {
            if (old.Arg == 0) riders.Remove(old.Peer);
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
            if (msg.Arg == 0) riders[msg.Peer] = msg.Actor;
            else TraumaWorld.SetHolder(msg.Arg, msg.Actor, msg.Point);
        }
        body.Carried = riders.ContainsKey(Id);
        body.Carrying = loads.TryGetValue(Id, out var held) && held.Arg == 0;
        body.HoldingPart = held.Arg > 0;
        if (body.Carried || body.Occupied) body.Cancel();
    }

    private bool ValidCarrier(ulong carrier, bool patient)
    {
        var p = World.Player(carrier);
        if (p == null || !members.TryGetValue(carrier, out var member)) return false;
        var state = member.State;
        if ((state & (Report.Active | Report.Down | Report.Head)) != Report.Active ||
            (state & Report.LostArms) == Report.LostArms || p.isHoldingObject || p.isGrabbingObjectAnimation ||
            p.isClimbingLadder || p.inSpecialInteractAnimation || p.inVehicleAnimation) return false;
        return !patient || (state & (Report.Loss | Report.Leg | Report.Arm)) == 0;
    }

    private bool ValidPatient(ulong id) => members.TryGetValue(id, out var patient) &&
        (patient.State & (Report.Active | Report.Head)) == Report.Active &&
        (patient.State & (Report.Loss | Report.Down)) != 0 && World.Alive(id) && TraumaWorld.CanMove(id);

    private void TryLift(ulong sender, Packet request)
    {
        if (BusyWithCarry(sender) || !ValidCarrier(sender, request.Arg == 0))
        { Reject(sender); return; }
        if (request.Arg == 0)
        {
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
        Announce(new Packet { Op=Op.CarryState, Actor=sender, Peer=request.Arg==0 ? request.Peer : Cases.NoId, Arg=request.Arg });
    }

    private void Release(ulong sender)
    {
        if (riders.TryGetValue(sender, out var carrier)) sender = carrier;
        if (!loads.TryGetValue(sender, out var load)) return;
        Vector3 point = default;
        if (load.Arg > 0 && parts.TryGetValue(load.Arg, out var part))
        {
            var p = World.Player(sender);
            if (p == null || !World.Floor(p,out point)) point = TraumaWorld.LastPoint(load.Arg, part.Point);
        }
        Announce(new Packet { Op=Op.CarryState, Actor=sender, Arg=-1, Point=point });
    }

    private void Sweep()
    {
        if (Time.time < nextSweep) return;
        nextSweep = Time.time + .2f;
        releaseQueue.Clear();
        foreach (var x in loads)
        {
            var load = x.Value;
            if (!ValidCarrier(load.Actor,load.Arg==0) || (load.Arg == 0 &&
                (!ValidPatient(load.Peer) || !TraumaWorld.Together(load.Actor,load.Peer))))
                releaseQueue.Add(x.Key);
        }
        foreach (ulong sender in releaseQueue) Release(sender);
    }

    private void ClearTransfers()
    {
        loads.Clear(); riders.Clear(); parts.Clear(); losses.Clear();
        body.Carried = body.Carrying = body.HoldingPart = false;
        TraumaWorld.Clear();
    }
}
