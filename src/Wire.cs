using System;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace LethalTrauma;

internal sealed class Wire
{
    private const string Channel = "lt.survival.lethaltrauma/v10";
    // One operation, two client IDs, an object ID, three int fields, one Vector3 and two packed anatomy words.
    private const int Bytes = 4 + 24 + 12 + 12 + 16;
    private readonly NetworkManager? net = NetworkManager.Singleton;
    private CustomMessagingManager? manager;
    private Action<ulong, Packet>? deliver;
    public bool Server => net == null || net.IsServer;
    public ulong Id => net == null ? 0 : net.LocalClientId;
    public static bool Ready => NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening
        && NetworkManager.Singleton.CustomMessagingManager != null;
    public void Bind(Action<ulong, Packet> receiver)
    {
        deliver = receiver;
        manager = net?.CustomMessagingManager;
        manager?.RegisterNamedMessageHandler(Channel, Receive);
    }
    public void Close()
    {
        manager?.UnregisterNamedMessageHandler(Channel);
        manager = null;
        deliver = null;
    }
    public void ToHost(Packet packet) => To(NetworkManager.ServerClientId, packet);
    public void To(ulong receiver, Packet packet)
    {
        if (manager == null || net == null || !net.IsListening) return;
        using var buffer = new FastBufferWriter(Bytes, Allocator.Temp);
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
        if (buffer.Length - buffer.Position != Bytes || (!Server && sender != NetworkManager.ServerClientId)) return;
        buffer.ReadValueSafe(out int op);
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
        deliver?.Invoke(sender, packet);
    }
}
