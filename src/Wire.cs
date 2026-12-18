using System;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace LethalTrauma;

internal sealed class Wire
{
    private const string Channel = "lt.survival.lethaltrauma/v20";
    // One operation, two client IDs, an object ID, three int fields, one Vector3 and two packed anatomy words.
    const int BreathBytes=1+8+2;
    const int StainBytes=1+8+6;
    private const int Bytes = 4 + 24 + 12 + 12 + 16;
    readonly StartOfRound scene=StartOfRound.Instance;
    private readonly NetworkManager? net = NetworkManager.Singleton;
    private CustomMessagingManager? manager;
    private Action<ulong, Packet>? deliver;
    private Action<ulong>? disconnected;
    internal bool IsCurrent => net != null && net.IsListening && ReferenceEquals(net,NetworkManager.Singleton)
        && manager != null && ReferenceEquals(manager,net.CustomMessagingManager);
    public bool Server => net == null || net.IsServer;
    public ulong Id => net == null ? 0 : net.LocalClientId;
    public static bool Ready => NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening
        && NetworkManager.Singleton.CustomMessagingManager != null;
    public void Bind(Action<ulong, Packet> receiver, Action<ulong>? onDisconnect=null)
    {
        Close();
        deliver = receiver;
        if(net==null) return;
        manager = net.CustomMessagingManager;
        if(manager==null) return;
        manager.RegisterNamedMessageHandler(Channel, Receive);
        disconnected=onDisconnect;
        net.OnClientDisconnectCallback+=Disconnect;
    }
    private void Disconnect(ulong id)
    {
        if(id==Id || id==NetworkManager.ServerClientId) Close();
        else disconnected?.Invoke(id);
    }
    public void Close()
    {
        if(manager!=null && net!=null) net.OnClientDisconnectCallback-=Disconnect;
        manager?.UnregisterNamedMessageHandler(Channel);
        manager = null;
        deliver = null;
        disconnected = null;
    }
    public void ToHost(Packet packet) => To(NetworkManager.ServerClientId, packet);
    public void To(ulong receiver, Packet packet)
    {
        if (manager == null || net == null || !net.IsListening) return;
        if(packet.Op==Op.Inhale)
        {
            using var small=new FastBufferWriter(BreathBytes,Allocator.Temp);
            small.WriteValueSafe((byte)Op.Inhale);
            small.WriteValueSafe(packet.Actor);
            small.WriteValueSafe((byte)packet.Data);
            small.WriteValueSafe((byte)(packet.Data>>8));
            manager.SendNamedMessage(Channel,receiver,small,NetworkDelivery.ReliableSequenced);
            return;
        }
        if(packet.Op==Op.Stain)
        {
            using var small=new FastBufferWriter(StainBytes,Allocator.Temp);
            small.WriteValueSafe((byte)Op.Stain);
            small.WriteValueSafe(packet.Actor);
            for(int i=0;i<6;i++) small.WriteValueSafe((byte)(packet.Peer>>(8*i)));
            manager.SendNamedMessage(Channel,receiver,small,NetworkDelivery.ReliableSequenced);
            return;
        }
        using var buffer = new FastBufferWriter(Bytes+(packet.Op==Op.Status?1:0), Allocator.Temp);
        buffer.WriteValueSafe((int)packet.Op);
        buffer.WriteValueSafe(packet.Actor);
        buffer.WriteValueSafe(packet.Peer);
        buffer.WriteValueSafe(packet.CaseId);
        buffer.WriteValueSafe(packet.Data);
        buffer.WriteValueSafe(packet.Arg);
        buffer.WriteValueSafe(packet.Stock);
        buffer.WriteValueSafe(packet.Point);
        buffer.WriteValueSafe(packet.Detail.Low);
        buffer.WriteValueSafe(packet.Detail.High);
        if(packet.Op==Op.Status) buffer.WriteValueSafe(packet.Stress);
        manager.SendNamedMessage(Channel, receiver, buffer, NetworkDelivery.ReliableSequenced);
    }
    public void Broadcast(Packet packet)
    {
        if (net == null || !net.IsServer) return;
        foreach (ulong client in net.ConnectedClientsIds)
            if (client != Id) To(client, packet);
    }
    private void Receive(ulong sender, FastBufferReader buffer)
    {
        if(!IsCurrent || scene==null || scene!=StartOfRound.Instance) return;
        if(!Server && sender!=NetworkManager.ServerClientId) return;
        if(buffer.Length-buffer.Position==BreathBytes)
        {
            buffer.ReadValueSafe(out byte kind);
            if(kind!=(byte)Op.Inhale) return;
            buffer.ReadValueSafe(out ulong actor);
            buffer.ReadValueSafe(out byte lo);
            buffer.ReadValueSafe(out byte hi);
            int data=lo | (hi<<8);
            if(BreathEvent.Valid(data)) deliver?.Invoke(sender,new Packet{Op=Op.Inhale,Actor=actor,Data=data});
            return;
        }
        if(buffer.Length-buffer.Position==StainBytes)
        {
            buffer.ReadValueSafe(out byte kind);
            if(kind!=(byte)Op.Stain) return;
            buffer.ReadValueSafe(out ulong actor);
            ulong levels=0;
            for(int i=0;i<6;i++)
            {
                buffer.ReadValueSafe(out byte level);
                levels|=(ulong)level<<(8*i);
            }
            deliver?.Invoke(sender,new Packet{Op=Op.Stain,Actor=actor,Peer=levels});
            return;
        }
        int length=buffer.Length-buffer.Position;
        if(length!=Bytes && length!=Bytes+1) return;
        buffer.ReadValueSafe(out int op);
        if((uint)op>(uint)Op.RescueAction) return;
        if(length!=Bytes+(op==(int)Op.Status?1:0)) return;
        if(op==(int)Op.Stain || op==(int)Op.Inhale) return;
        var packet = new Packet { Op = (Op)op };
        buffer.ReadValueSafe(out packet.Actor);
        buffer.ReadValueSafe(out packet.Peer);
        buffer.ReadValueSafe(out packet.CaseId);
        buffer.ReadValueSafe(out packet.Data);
        buffer.ReadValueSafe(out packet.Arg);
        buffer.ReadValueSafe(out packet.Stock);
        buffer.ReadValueSafe(out packet.Point);
        buffer.ReadValueSafe(out packet.Detail.Low);
        buffer.ReadValueSafe(out packet.Detail.High);
        if(packet.Op==Op.Status) buffer.ReadValueSafe(out packet.Stress);
        deliver?.Invoke(sender, packet);
    }
}
