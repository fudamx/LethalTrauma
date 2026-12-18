using System;
using System.Collections.Generic;
using UnityEngine;

namespace LethalTrauma;

internal enum Op { Status, Begin, Complete, Drop, Pickup, Inventory, Treated, Spawn, Taken, Rejected, Convert, Move, Part, Lift, Release, CarryState, Motion, Inhale, Trace, MaskedCut, Stain, CancelAid, Take, Connect, Circuit, FreeWeb, RescueAction }
internal struct Packet
{
    public byte Stress;
    internal Anatomy Detail;
    internal Op Op;
    internal ulong Actor, Peer, CaseId;
    internal int Data, Arg, Stock;
    internal Vector3 Point;
}

internal sealed partial class FieldSession
{
    private sealed class Member
    {
        internal Report State,processed;
        internal Packet Begin;
        internal Anatomy Detail;
        internal int Reading;
        internal ulong Pose;
        internal byte Stress;
        internal Report Awaiting;
        internal float Deadline;
        internal float Started, breathWindow, Seen;
        internal int breaths;
        internal float nextStain;
        internal ulong queued;
        internal bool dirty;
    }

    private readonly Dictionary<ulong, Member> members = new();
    private readonly Dictionary<ulong, (Report status, float seen, byte statusByte)> reports = new();
    private Anatomy previous;
    private readonly Dictionary<ulong,Anatomy> detail=new();
    internal Anatomy Details(ulong id)=> (Read(id)&Report.Active)!=0 && detail.TryGetValue(id,out var value)?value:default;
    private readonly Dictionary<ulong,int> readings=new();
    internal int Reading(ulong peer)=> (Read(peer)&Report.Active)!=0 && readings.TryGetValue(peer,out int value)?value:0;
    private readonly Dictionary<ulong,Packet> supplies=new();
    internal Supply Held(GrabbableObject? obj)=>supplies.TryGetValue(Cases.Id(obj),out var packet)?(Supply)packet.Data:Supply.Empty;
    internal void DeliverCase(GrabbableObject bag)
    {
        if(wire.Server && Cases.Id(bag)!=Cases.NoId) Announce(Snapshot(CasesByItem.Mount(bag)));
    }
    internal void Deliver(ulong id,Supply item,Vector3 position)
    {
        if(!wire.Server || id==Cases.NoId || supplies.ContainsKey(id) || !MedicalKit.Accepts(item)) return;
        var delivery=new Packet{Op=Op.Spawn,Actor=Cases.NoId,CaseId=Cases.NoId,Arg=++nextDrop,
            Peer=id,Data=(int)item,Point=position};
        drops.Add(delivery.Arg,delivery);
        Announce(delivery);
    }
    private readonly Dictionary<int, Packet> drops = new();
    private readonly TraumaState body;
    private readonly Wire wire;
    internal readonly Cases CasesByItem;
    private ulong lastHeld = Cases.NoId;
    private readonly Action<string> note;
    private int nextDrop;
    private byte lastStress;
    internal StressStage Stage(ulong peer)=>reports.TryGetValue(peer,out var entry) &&
        Time.time-entry.seen<=3 && (entry.status&Report.Active)!=0?Acoustics.Stage(entry.statusByte):StressStage.Calm;
    private Report last;
    private int lastReserve;
    private ulong lastPose;
    private readonly Dictionary<ulong,(ulong bag,ulong pose)> appearance=new();
    internal ulong Pose(ulong id)=>Read(id)!=0 && appearance.TryGetValue(id,out var entry)?entry.pose:0;
    internal int OfferedSlot(ulong id,MedicalKit? kit)
    {
        if(kit==null || !appearance.TryGetValue(id,out var entry) || entry.bag!=kit.Id ||
            (Read(id)&(Report.Active|Report.Down|Report.Head))!=Report.Active) return -1;
        int slot=(int)(entry.pose&7)-1;
        return slot>=0 && slot<MedicalKit.Size?slot:-1;
    }

    internal void Take(ulong owner,MedicalKit kit,int slot)=>
        Request(new Packet{Op=Op.Take,Peer=owner,Arg=slot,CaseId=kit.Id,Stock=kit.Pack()});
    private float heartbeat, pendingUntil;
    private ulong nextTicket, pendingTicket;
    private readonly Dictionary<ulong,ulong> applied=new();
    public bool Pending => pendingUntil > Time.time;
    public ulong Id => wire.Id;
    internal bool Connected => wire.IsCurrent;

    internal FieldSession(TraumaState body, Wire wire, Action<string> note, Cases cases)
    {
        this.body = body;
        this.wire = wire;
        CasesByItem = cases;
        this.note = note;
        wire.Bind(Receive,Disconnect);
    }

    internal void Close()
    {
        wire.Close();
        gates.Clear();damageUntil.Clear();
        pendingUntil=0;
        pendingTicket=0;
        applied.Clear();
        observedUntil=0;
        cot=Cases.NoId;
        body.Equip(null);
        CasesByItem.ForgetDespawned();
        Native.Clear();
        ClearTransfers();
        World.ClearDrops();
        ClearRescue(); drops.Clear(); supplies.Clear(); tanks.Clear(); body.Life.Sealed=false;
        stains.Clear();lastStain=0;stainDue=0;
        appearance.Clear(); reports.Clear(); readings.Clear(); detail.Clear();
        members.Clear();
    }

    partial void ForgetRescuer(ulong id);

    private void Disconnect(ulong id)
    {
        if(wire.Server)
        {
            members.Remove(id);gates.Remove(id);damageUntil.Remove(id);
            foreach(var member in members.Values)
                if(member.Begin.Op==Op.Begin && member.Begin.Peer==id) member.Begin=default;
            // A tactical litter can still be dragged by the lead when its helper leaves.
            if(helpers.TryGetValue(id,out var lead) && loads.TryGetValue(lead,out var load) &&
                load.Stock>0 && ValidCarrier(lead,true,load.Stock) && ValidPatient(load.Peer,true))
            {
                load.CaseId=Cases.NoId;
                load.Data=(int)Rescue.Litter;
                Announce(load);
            }
            else Release(id);
            foreach(var pair in tanks)
            {
                var tank=pair.Value;
                if(tank.Owner!=id && tank.Wearer!=id && tank.MaskOwner!=id) continue;
                tank.Unclip();
                Announce(tank.State(pair.Key));
            }
            body.Life.Sealed=SupplyPressure(Id)>0;
            // Clients may only receive their own disconnect callback. An empty
            // status clears the departed player's indicators for everyone else.
            wire.Broadcast(new Packet{Op=Op.Status,Actor=id,CaseId=Cases.NoId,Stock=-1});
        }
        ForgetRescuer(id);
        losses.Remove(id);
        applied.Remove(id);
        ForgetReport(id);
    }

    private void ForgetReport(ulong id)
    {
        stains.Remove(id);
        appearance.Remove(id);
        readings.Remove(id);
        detail.Remove(id);
        reports.Remove(id);
    }

    internal bool Webbed(ulong id)=>Flagged(id,32);
    internal bool Narrow(ulong id)=>Flagged(id,64) || Stage(id)>=StressStage.Terrified;
    bool Flagged(ulong id,int flag)=>(Read(id)&Report.Active)!=0 && reports.TryGetValue(id,out var item) && (item.statusByte&flag)!=0;
    partial void ValidateCut(GameNetcodeStuff.PlayerControllerB? player,ulong target,ref bool allowed);
    internal void Cut(ulong target)=>Request(new Packet{Op=Op.FreeWeb,Peer=target});
    internal float Voice(ulong peer)=>reports.TryGetValue(peer,out var entry)?Acoustics.Voice(Read(peer),entry.statusByte):0;

    public Report Read(ulong peer)
    {
        if (!reports.TryGetValue(peer, out var item)) return Report.None;
        float age = Time.time - item.seen;
        if (age > 3f) return Report.None;
        // A missing "open" packet must never leave the observer blind permanently.
        if (age > .6f && (item.status & Report.Down) == 0) return item.status & ~Report.Eyes;
        return item.status;
    }

    internal void Publish(Report report,Vector3 impulse=default,bool open=false)
    {
        if (wire.Server)
        {
            Sweep();
            StationTick();
            foreach(var pair in members)
                if(pair.Value.dirty) FlushStain(pair.Key,pair.Value);
        }
        var selected = Cases.Held(World.Player(Id));
        var held = Cases.Id(selected);
        var anatomy=report==0?default:body.Details;
        ulong pose=open && body.Kit.Available && body.Kit.Id==held?(ulong)(body.Kit.Selected+1):0;
        if(report!=0) pose|=Medicine.Pose(body);
        byte stress=Acoustics.Status(body.Life.Stage,body.Blood,body.Life.SpO2);
        if(body.Web>0) stress|=32;
        if(body.Life.Scuffs>0) stress|=64;
        int monitor=body.Monitor;
        if (stress==lastStress && report == last && lastPose==pose && lastReserve==(monitor&(TraumaState.ReserveBit|TraumaState.DoseMask)) && previous.Low==anatomy.Low && previous.High==anatomy.High && Time.time < heartbeat && lastHeld == held) return;
        previous=anatomy; lastPose=pose;
        lastReserve=monitor&(TraumaState.ReserveBit|TraumaState.DoseMask);
        lastHeld = held;
        lastStress=stress;
        last = report;
        heartbeat = Time.time + (observedUntil>Time.time?.2f:1f);
        Request(new Packet { Op = Op.Status, Stress=stress, Peer=pose, Point=impulse, Detail=anatomy, Data = (int)report, Arg=monitor, CaseId = held,
            Stock = CasesByItem.Get(selected)?.Pack() ?? -1 });
    }

    internal void EquipHeld() => body.Equip(CasesByItem.Get(Cases.Held(World.Player(Id))));

    internal void Aid(bool completed, ulong patient, Care care, int slot,Site site=Site.None)
    {
        bool free=care==Care.Ship || care==Care.Wake;
        var id=Cases.Id(Cases.Held(World.Player(Id)));
        int number=!free && supplies.TryGetValue(id,out var packet)?packet.Arg:-1;
        Request(new Packet {Op=completed?Op.Complete:Op.Begin,Peer=patient,Data=(int)care,
            Stock=site==Site.None?0:(int)site+1, Arg=number,CaseId=free?Cases.NoId:id});
    }

    internal void CancelAid()
    {
        var request=new Packet{Op=Op.CancelAid};
        if(wire.Server) Host(Id,request);
        else wire.ToHost(request);
    }

    internal void Drop(int slot, Vector3 point) =>
        Request(new Packet { Op = Op.Drop, Arg = slot, Point = point, CaseId = body.Kit.Id, Stock = body.Kit.Pack() });

    internal void Pickup(int number, int slot) =>
        Request(new Packet { Op = Op.Pickup, Data = number, Arg = slot, CaseId = body.Kit.Id, Stock = body.Kit.Pack() });

    internal void Move(int from, int to) =>
        Request(new Packet { Op = Op.Move, Data = from, Arg = to, CaseId = body.Kit.Id, Stock = body.Kit.Pack() });

    internal void Convert(ulong id) => Request(new Packet { Op = Op.Convert, CaseId = id });

    private void Request(Packet msg)
    {
        // These v20 operations carry no anatomy. Echo an optional ticket in the
        // existing word so a late reply cannot clear a newer request's wait.
        // Old peers send zero and continue using the original acknowledgement.
        if (msg.Op is Op.Drop or Op.Take or Op.Pickup or Op.Move or Op.Convert or Op.Complete)
        {
            msg.Detail.High=pendingTicket=++nextTicket;
            pendingUntil=Time.time+3f;
        }
        if (wire.Server) Host(Id, msg);
        else wire.ToHost(msg);
    }

    private void Receive(ulong sender, Packet request)
    {
        if (wire.Server) Host(sender, request);
        else if (sender == 0) Client(request);
    }

    readonly Dictionary<ulong,ulong> stains=new();
    ulong lastStain;
    float stainDue;
    internal ulong Stains(ulong id)=>stains.TryGetValue(id,out var value)?value:0;
    internal void PublishStains(ulong value)
    {
        if(value==lastStain || Time.time<stainDue) return;
        lastStain=value;
        stainDue=Time.time+.5f;
        var msg=new Packet{Op=Op.Stain,Peer=value};
        if(wire.Server) Host(Id,msg);
        else wire.ToHost(msg);
    }

    void FlushStain(ulong actor,Member member)
    {
        if(Time.time<member.nextStain) return;
        member.dirty=false;
        if(member.queued==Stains(actor)) return;
        member.nextStain=Time.time+.5f;
        Announce(new Packet{Op=Op.Stain,Actor=actor,Peer=member.queued});
    }

    internal void Breathe(int data)
    {
        var msg=new Packet {Op=Op.Inhale,Data=data};
        if(wire.Server) Host(Id,msg);
        else wire.ToHost(msg);
    }
    internal void Motion(Packet msg) { if(wire.Server) wire.Broadcast(msg); }
    private void Announce(Packet msg)
    {
        if(msg.Detail.High!=0 && msg.Op is Op.Treated or Op.Taken or Op.Inventory or Op.Spawn or Op.RescueAction) decision=msg;
        wire.Broadcast(msg);
        Client(msg);
    }

    private void Reply(ulong id, Packet msg)
    {
        if(snapshot==0) return;
        if(snapshot>0) snapshot--;
        if(msg.Op==Op.Rejected) decision=msg;
        if (id == Id) Client(msg);
        else wire.To(id, msg);
    }

    private static Packet Snapshot(MedicalKit kit, ulong actor = ulong.MaxValue, ulong ticket=0) =>
        new Packet { Op = Op.Inventory, Actor = actor, Stock = kit.Pack(), CaseId = kit.Id, Detail=new Anatomy{High=ticket} };

    private void Discover(GrabbableObject? obj)
    {
        if (obj == null || !obj.IsSpawned || CasesByItem.Get(obj) != null || !CasesByItem.Native(obj)) return;
        Announce(Snapshot(CasesByItem.Mount(obj)));
    }

    // Only the host creates and changes the inventory attached to a physical game object.
    partial void CareSound(ulong actor,Care care);
    private void Handle(ulong sender, Packet p)
    {
        p.Actor = sender;
        if(p.Op==Op.RescueAction){ HandleRescue(sender,p); return; }
        var player = World.Player(sender);
        if(p.Op==Op.FreeWeb)
        {
            bool allowed=false;
            if(sender!=p.Peer && Webbed(p.Peer)) ValidateCut(player,p.Peer,ref allowed);
            if(allowed) Reply(p.Peer,new Packet{Op=Op.FreeWeb,Actor=p.Peer});
            return;
        }
        if(p.Op is Op.Circuit or Op.Inventory or Op.Treated or Op.Spawn or Op.Taken or Op.Rejected or
            Op.Part or Op.CarryState or Op.Motion or Op.Trace or Op.MaskedCut) return;
        if(p.Op==Op.Stain)
        {
            if(player!=null && members.TryGetValue(sender,out var stainMember) &&
               (stainMember.State&Report.Active)!=0)
            {
                stainMember.queued=p.Peer;
                stainMember.dirty=true;
                FlushStain(sender,stainMember);
            }
            return;
        }
        if(p.Op==Op.Inhale)
        {
            if(BreathEvent.Valid(p.Data) && player!=null && members.TryGetValue(sender,out var m) &&
                (m.State&(Report.Active|Report.Head))==Report.Active)
            {
                if(Time.time>=m.breathWindow) { m.breathWindow=Time.time+1; m.breaths=0; }
                if(++m.breaths>12) return;
                Announce(new Packet{Op=Op.Inhale,Actor=sender,Data=p.Data});
            }
            return;
        }
        var held = Cases.Held(player);
        if (p.Op == Op.Status)
        {
            if(Acoustics.Stage(p.Stress)>StressStage.Panic) return;
            bool fresh = !members.TryGetValue(sender, out var entry);
            if (entry == null) members[sender] = entry = new Member();
            // A status can precede its PlayerController. Consume loss flags only after spawning.
            entry.Seen=Time.time;
            var incoming=(Report)p.Data & Report.All;
            if(sender!=Id)
            {
                const Report critical=Report.Loss|Report.Head|Report.Spring;
                var added=(incoming & critical) & ~entry.processed;
                if(added!=0 && (!damageUntil.TryGetValue(sender,out float until) || Time.time>until))
                    incoming &= ~added;
                else if(added!=0 && player!=null) damageUntil.Remove(sender);
                if(player!=null && (player.isPlayerDead || !player.isPlayerControlled)) incoming&=~Report.Active;
                if((incoming&Report.Head)==0) incoming&=~Report.Spring;
            }
            if((entry.State&Report.Treating)!=0 && (incoming&Report.Treating)==0) entry.Begin=default;
            entry.State=incoming;
            if((incoming&Report.Active)==0){entry.dirty=false;entry.nextStain=0;}
            entry.Pose=p.Peer; entry.Stress=p.Stress; entry.Reading=p.Arg; entry.Detail=p.Detail;
            // Do not reopen an already treated wound on an in-flight status.
            if((entry.Awaiting&Report.Heavy)!=0 && (incoming&Report.Heavy)==0)
                entry.Awaiting&=~Report.Blood;
            entry.Awaiting &= entry.State;
            if(Time.time>=entry.Deadline || (entry.State&Report.Active)==0) entry.Awaiting=0;
            entry.State &= ~entry.Awaiting;
            if (fresh)
            {
                PurgeMissing();
                snapshot=512;
                try
                {
                    // Replicate inventory and live cargo before cosmetic history.
                    SendTransfers(sender);
                    foreach(var pair in tanks) Reply(sender,pair.Value.State(pair.Key));
                    foreach (var kit in CasesByItem.Live()) Reply(sender, Snapshot(kit));
                    foreach (var existing in drops.Values)
                        Reply(sender, new Packet { Op = Op.Spawn, Actor = ulong.MaxValue, CaseId = Cases.NoId,
                            Peer = existing.Peer, Data = existing.Data, Arg = existing.Arg, Point = existing.Point });
                    if(sender!=Id)
                    {
                        ReplayBay(sender);
                        foreach(var pair in stains)
                            if((Read(pair.Key)&Report.Active)!=0)
                                Reply(sender,new Packet{Op=Op.Stain,Actor=pair.Key,Peer=pair.Value});
                        ReplayTraces(sender);
                    }
                }
                finally { snapshot=-1; }
            }
            if (player != null)
            {
                CheckLoss(sender, entry.processed, entry.State,p.Point);
                entry.processed=entry.State;
                Discover(held);
                Discover(player.ItemOnlySlot);
                if (player.ItemSlots != null)
                    foreach (var item in player.ItemSlots) Discover(item);
            }
            // The object can arrive after the initial snapshot on a joining client.
            // Reconcile its contents on the next heartbeat without reissuing supplies.
            var known = CasesByItem.Get(held);
            if (sender != Id && known != null && known.Id == p.CaseId && known.Pack() != p.Stock)
                Reply(sender, Snapshot(known));
            if(known==null || known.Id!=p.CaseId || BusyWithCarry(sender) ||
                (entry.State&(Report.Active|Report.Head|Report.Down))!=Report.Active) p.Peer&=~7UL;
            Announce(new Packet { Op = Op.Status, Stress=p.Stress, Actor = sender, CaseId=known?.Id??Cases.NoId, Peer=p.Peer, Data = (int)entry.State, Arg=entry.Reading, Detail=entry.Detail });
            return;
        }
        ulong ticket=p.Detail.High;
        if (!members.TryGetValue(sender, out var actor)) { Reject(sender,ticket); return; }
        if (p.Op == Op.CancelAid) { actor.Begin=default; return; }
        if (p.Op == Op.Release) { Release(sender); return; }
        if (p.Op == Op.Begin) actor.Begin=default;
        if (player==null || Time.time-actor.Seen>3f) { Reject(sender,ticket); return; }
        if(cot!=Cases.NoId && (sender==cot || (p.Op==Op.Lift && p.Peer==cot))){ Reject(sender,ticket);return; }
        if (p.Op == Op.Lift) { TryLift(sender, p); return; }
        if (BusyWithCarry(sender) || (actor.State & (Report.Active | Report.Down | Report.Head)) != Report.Active || !World.Alive(sender))
        {
            Reject(sender,ticket);
            return;
        }
        if(p.Op==Op.Connect) { ConnectGear(sender,p,held); return; }
        var active = CasesByItem.Get(held);
        if(p.Op==Op.Take)
        {
            var owner=World.Player(p.Peer);
            active=CasesByItem.Get(Cases.Held(owner));
            // Resolve the current object, slot and landing point on the host.
            if(player==null || player.isHoldingObject || sender==p.Peer || owner==null ||
               !World.WithinReach(sender,p.Peer) || active==null || p.Arg<0 ||
               OfferedSlot(p.Peer,active)!=p.Arg || BusyWithCarry(p.Peer) ||
               !World.Floor(player,out p.Point))
            { Reject(sender,ticket); return; }
        }
        if (p.Op == Op.Convert)
        {
            if (held == null || !held.IsSpawned || held.NetworkObjectId != p.CaseId ||
                active != null || !Cases.Convertible(held)) { Reject(sender,ticket); return; }
            Announce(Snapshot(CasesByItem.Mount(held), sender,ticket));
            return;
        }
        bool free = (p.Op == Op.Begin || p.Op == Op.Complete) &&
            (p.Data == (int)Care.Wake || p.Data == (int)Care.Ship);
        bool treating=p.Op==Op.Begin || p.Op==Op.Complete;
        if(treating && TraumaState.Attaching((Care)p.Data) && sender!=p.Peer && p.Peer!=Training.Id &&
            !World.InjectionRange(sender,p.Peer)) { Reject(sender,ticket); return; }
        if(treating && (Care)p.Data==Care.Epinephrine && sender!=p.Peer && p.Peer!=Training.Id &&
            (!World.InjectionRange(sender,p.Peer) || !Medicine.InjectionSite(Medicine.Decode(p.Stock))))
        { Reject(sender,ticket); return; }
        if(treating && p.Peer!=Training.Id && ((Care)p.Data==Care.Tank || (Care)p.Data==Care.Oxygen))
        { Reject(sender,ticket); return; }
        if(treating && !free && (!drops.TryGetValue(p.Arg,out var supply) ||
            !supplies.TryGetValue(supply.Peer,out var live) || live.Arg!=p.Arg ||
            !Native.Matches(player,supply.Peer) || supply.Peer!=Cases.Id(held) || p.CaseId!=supply.Peer ||
            MedicalKit.Required((Care)p.Data)!=(Supply)supply.Data))
        { Reject(sender,ticket); return; }
        if (!treating && (active == null || active.Id != p.CaseId || active.Pack() != p.Stock))
        {
            Reject(sender,ticket);
            if (active != null) Reply(sender, Snapshot(active));
            return;
        }
        Member? dummy=null;
        bool training=treating && p.Peer==Training.Id;
        if(training)
        {
            if(sender!=Id || !wire.Server || player==null || !Training.Aim(player) ||
                StartOfRound.Instance.connectedPlayersAmount!=0 || (Care)p.Data==Care.Ship)
            { Reject(sender,ticket); return; }
            dummy=new Member();
            dummy.State=Training.Patient.State();
            dummy.Pose=Medicine.Pose(Training.Patient);
            dummy.Reading=Training.Patient.Monitor;
        }
        var recipient=dummy??(members.TryGetValue(p.Peer,out var member)?member:null);
        if(treating && !training && (recipient==null || Time.time-recipient.Seen>3f))
        { Reject(sender,ticket); return; }
        if(treating && TraumaState.Attaching((Care)p.Data) &&
            (recipient==null || !TraumaState.CanFit(recipient.State,(byte)(recipient.Pose>>56),Medicine.Decode(p.Stock))))
        { Reject(sender,ticket); return; }
        switch (p.Op)
        {
            case Op.Move:
                if (!active!.Move(p.Data, p.Arg)) break;
                Announce(Snapshot(active, sender,ticket));
                return;
            case Op.Begin:
                if(recipient==null || (!training && !World.Alive(p.Peer)) ||
                    (!training && sender!=p.Peer && !World.WithinReach(sender,p.Peer))) break;
                var initial=TraumaState.Exact((Care)p.Data,recipient.State);
                if(!TraumaState.Indicated(initial,recipient.State,recipient.Reading)
                    || !TraumaState.Hands(actor.State,initial)) break;
                if(p.Stock<0 || p.Stock>(int)Site.None ||
                    !Medicine.Targets(initial,Medicine.Decode(p.Stock),Medicine.Wound(Pose(p.Peer)))) break;
                p.Data=(int)initial;
                actor.Begin = p;
                actor.Started = Time.time;
                return;
            case Op.Complete:
                var c = (Care)actor.Begin.Data;
                if((Care)p.Data!=c && !((Care)p.Data==Care.Leg && (c==Care.LeftLeg || c==Care.RightLeg)) &&
                   !((Care)p.Data==Care.Arm && (c==Care.LeftArm || c==Care.RightArm))) break;
                var needed = TraumaState.Need(c);
                float duration=TraumaState.TimeFor(c,actor.State,sender==p.Peer)*
                    (c==Care.Ship?1:TraumaState.UseFactor((byte)(Pose(sender)>>56)))/
                    (c==Care.Ship?1:1-TraumaState.HandDelay(actor.Detail,actor.State));
                var use = MedicalKit.Required(c);
                var begin = actor.Begin;
                actor.Begin = default;
                if (needed == Report.None || begin.Op != Op.Begin || begin.Peer != p.Peer ||
                    begin.CaseId != p.CaseId || begin.Arg != p.Arg || !TraumaState.Hands(actor.State,c) || (!free && begin.Stock!=p.Stock) || Time.time - actor.Started + .25f < duration
                    || Time.time - actor.Started > duration + 4f) break;
                if (recipient==null || (!training && !World.Alive(p.Peer)) ||
                    !TraumaState.Indicated(c,recipient.State,recipient.Reading)) break;
                if (!Medicine.Targets(c,Medicine.Decode(p.Stock),Medicine.Wound(Pose(p.Peer)))) break;
                if (!training && sender != p.Peer && (c == Care.Ship || !World.WithinReach(sender, p.Peer))) break;
                if (c == Care.Ship && !World.OnShip(sender)) break;
                if(c==Care.Wake && sender==p.Peer) break;
                if(TraumaState.Attaching(c)) needed=TraumaState.Flag((Limb)((p.Stock-1)/3));
                if(!free && (use==Supply.Empty || !drops.Remove(p.Arg))) break;
                if(training)
                {
                    Training.Patient.ApplyCare(c,Medicine.Decode(p.Stock));
                    World.PoseDummy(Training.Patient);
                }
                if(c==Care.Bandage && (recipient.State&Report.Heavy)!=0) needed|=Report.Heavy;
                // Reserve and transfusion use telemetry, never mask the Active flag.
                else if(c==Care.Transfusion || c==Care.Tank)
                {
                    if(c==Care.Tank) recipient.Reading|=TraumaState.ReserveBit;
                    else recipient.Reading|=127<<8;
                }
                else if(needed!=Report.Active) recipient.State &= ~needed;
                if(c!=Care.Ship && needed!=Report.Active)
                {
                    recipient.Awaiting|=needed;
                    recipient.Deadline=Time.time+2f;
                }
                if (c == Care.Wake) recipient.State &= ~Report.Eyes;
                if (c == Care.Ship) recipient.State = Report.Active | Report.Ship;
                Announce(new Packet { Op = Op.Treated, Actor = sender, Peer = p.Peer, Data = (int)c,
                    Stock=p.Stock, CaseId = Cases.NoId, Arg=free?-1:p.Arg, Detail=new Anatomy{High=ticket,Low=p.CaseId} });
                return;
            case Op.Take:
            case Op.Drop:
                var item = active![p.Arg];
                if (item == Supply.Empty || !World.WithinReach(sender, p.Point) ||
                    !active.Replace(p.Arg, item, Supply.Empty)) break;
                var spawn = new Packet { Op = Op.Spawn, Actor = sender, Arg = ++nextDrop,
                    Point = p.Point, Data = (int)item, CaseId = p.CaseId, Stock = active.Pack(), Detail=new Anatomy{High=ticket} };
                spawn.Peer = Native.Create(p.Point);
                if (spawn.Peer == Cases.NoId) { active.Replace(p.Arg,Supply.Empty,item); break; }
                drops.Add(spawn.Arg, spawn);
                Announce(spawn);
                return;
            case Op.Pickup:
                if (!drops.TryGetValue(p.Data, out var drop) || !CanPack(drop.Peer) || !Native.Reachable(sender,drop.Peer,drop.Point) ||
                    !active!.Replace(p.Arg, Supply.Empty, (Supply)drop.Data)) break;
                Native.Remove(drop.Peer);
                drops.Remove(p.Data);
                Announce(new Packet { Op = Op.Taken, Actor = sender, Data = p.Data, CaseId = p.CaseId, Stock = active.Pack(), Detail=new Anatomy{High=ticket} });
                return;
            default: return;
        }
        Reject(sender,ticket);
    }

    private void Reject(ulong id, ulong ticket=0) => Reply(id,
        new Packet { Op = Op.Rejected, Actor = id, CaseId = Cases.NoId, Detail=new Anatomy{High=ticket} });

    private bool Forget(int number)
    {
        foreach(var pair in supplies)
            if(pair.Value.Arg==number)
            {
                supplies.Remove(pair.Key);
                tanks.Remove(pair.Key);
                World.Remove(number);
                return true;
            }
        return false;
    }

    partial void ReplayTraces(ulong id);
    partial void ReceiveTrace(Packet p);
    partial void ReceiveMasked(Packet p);
    internal bool HostTraces=>wire.Server;
    internal void EmitTrace(Packet p) { if(wire.Server) Announce(p); }

    private void Client(Packet p)
    {
        if(p.Op==Op.RescueAction){ ReceiveRescue(p); return; }
        if(p.Op==Op.Circuit) { ReadPressure(p); return; }
        if(p.Op==Op.Stain)
        {
            if(p.Peer==0) stains.Remove(p.Actor);
            else stains[p.Actor]=p.Peer;
            return;
        }
        if(p.Op==Op.MaskedCut){ReceiveMasked(p);return;}
        if(p.Op==Op.Trace){ ReceiveTrace(p); return; }
        if(p.Op==Op.Inhale)
        {
            var source=World.Player(p.Actor);
            if(source!=null)
            {
                if(Acoustics.Audible(p.Data,SupplyPressure(p.Actor)>0)) Effects.Whisper(source,p.Data);
                HearExam(p);
                if(p.Actor!=Id) Plugin.Instance?.NearbyBreath(source,p.Data);
            }
            return;
        }
        if (p.Op == Op.Motion) { Native.Motion(p); return; }
        if (p.Op == Op.Part || p.Op == Op.CarryState) { ReceiveTransfer(p); return; }
        bool mine = p.Actor == Id;
        if(p.Op==Op.FreeWeb) { if(mine) body.FreeWeb(); return; }
        if (p.Op == Op.Status)
        {
            if(Acoustics.Stage(p.Stress)>StressStage.Panic) return;
            if(((Report)p.Data&Report.Active)==0)
            {
                ForgetReport(p.Actor);
                // Preserve amputation flags for corpses, but not a disconnected player.
                if(p.Stock==-1)
                {
                    losses.Remove(p.Actor);
                    applied.Remove(p.Actor);
                    ForgetRescuer(p.Actor);
                }
                if(mine){lastStain=0;stainDue=0;}
                return;
            }
            appearance[p.Actor]=(p.CaseId,p.Peer);
            readings[p.Actor]=p.Arg;
            detail[p.Actor]=p.Detail;
            reports[p.Actor] = ((Report)p.Data, Time.time,p.Stress);
            if (((Report)p.Data & Report.Active) != 0) losses[p.Actor] = (Report)p.Data & (Report.Loss | Report.Head | Report.Spring);
            return;
        }
        if(p.Op is not (Op.Inventory or Op.Rejected or Op.Treated or Op.Spawn or Op.Taken)) return;
        ulong ticket=p.Detail.High;
        if(ticket!=0)
        {
            if(p.Op==Op.Rejected)
            {
                if(!mine || ticket!=pendingTicket) return;
            }
            else
            {
                if(applied.TryGetValue(p.Actor,out var prior) && ticket<=prior) return;
                applied[p.Actor]=ticket;
            }
        }
        if (mine && (ticket==0 || ticket==pendingTicket))
        {
            pendingUntil = 0;
            pendingTicket=0;
        }
        if (p.CaseId != Cases.NoId && !wire.Server)
        {
            var obj = World.ObjectById(p.CaseId);
            if (obj != null && obj.IsSpawned && obj.NetworkObjectId == p.CaseId)
                CasesByItem.Mount(obj).Load(p.Stock);
        }
        EquipHeld();
        switch (p.Op)
        {
            case Op.Rejected:
                note("Check distance and equipment");
                break;
            case Op.Treated:
                if(p.Arg>0)
                {
                    var healer=World.Player(p.Actor);
                    // A late observer can lack the prop. The host decision still applies to the patient.
                    if(Forget(p.Arg) && healer!=null) Native.Consume(healer,p.Detail.Low);
                }
                CareSound(p.Actor,(Care)p.Data);
                if (p.Peer == Id)
                {
                    body.ApplyCare((Care)p.Data,Medicine.Decode(p.Stock));
                    var recipient=World.Player(Id);
                    if((Care)p.Data==Care.Oxygen && recipient!=null && Visor.Submerged(recipient))
                        StartOfRound.Instance.drowningTimer=body.Life.Air;
                    note((mine ? "" : "Aid received / ") + PanelLayout.Completed((Care)p.Data));
                }
                else if (mine) note("Teammate treated");
                break;
            case Op.Spawn:
                supplies[p.Peer]=p;
                if((Supply)p.Data==Supply.Tank && !tanks.ContainsKey(p.Peer)) tanks.Add(p.Peer,new Cylinder());
                World.Spawn(p.Arg, (Supply)p.Data, p.Point);
                Native.Register(p,false);
                if((Supply)p.Data==Supply.Tank) MountGauge(p);
                if (mine) note("Supply dropped");
                break;
            case Op.Taken:
                Forget(p.Data);
                if (mine) note("Supply packed");
                break;
        }
    }
}
