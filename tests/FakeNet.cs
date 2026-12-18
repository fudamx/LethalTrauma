// Named messages pass through a real byte stream with the same primitive sizes as the mod.
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
namespace Unity.Collections { public enum Allocator { Temp } }
namespace Unity.Netcode
{
    public enum NetworkDelivery { ReliableSequenced }
    public sealed class FastBufferWriter : IDisposable
    {
        internal readonly MemoryStream stream = new();
        private readonly BinaryWriter writer;
        private readonly int size;
        public FastBufferWriter(int bytes, Unity.Collections.Allocator ignored)
        { size = bytes; writer = new BinaryWriter(stream); }
        public void WriteValueSafe(byte value) => writer.Write(value);
        public void WriteValueSafe(int value) => writer.Write(value);
        public void WriteValueSafe(ulong value) => writer.Write(value);
        public void WriteValueSafe(Vector3 v) { writer.Write(v.x); writer.Write(v.y); writer.Write(v.z); }
        public void Dispose()
        {
            if (stream.Length != size) throw new InvalidDataException("Mismatched packet size");
            writer.Dispose();
        }
    }

    public sealed class FastBufferReader
    {
        private readonly BinaryReader reader;
        public int Length => (int)reader.BaseStream.Length;
        public int Position => (int)reader.BaseStream.Position;
        public FastBufferReader(byte[] bytes) { reader = new BinaryReader(new MemoryStream(bytes)); }
        public void ReadValueSafe(out byte value) => value=reader.ReadByte();
        public void ReadValueSafe(out int value) => value = reader.ReadInt32();
        public void ReadValueSafe(out ulong value) => value = reader.ReadUInt64();
        public void ReadValueSafe(out Vector3 value) =>
            value = new Vector3 { x = reader.ReadSingle(), y = reader.ReadSingle(), z = reader.ReadSingle() };
    }

    public sealed class NetworkManager
    {
        internal static Dictionary<ulong,NetworkManager> clients = new();
        public static NetworkManager Singleton = new(0);
        public const ulong ServerClientId = 0;
        public ulong LocalClientId;
        public bool IsServer => LocalClientId == ServerClientId;
        public bool IsListening => true;
        public event Action<ulong>? OnClientDisconnectCallback;
        internal void Disconnect(ulong id)
        {
            if (clients.Remove(id)) OnClientDisconnectCallback?.Invoke(id);
        }
        public IEnumerable<ulong> ConnectedClientsIds => clients.Keys;
        public CustomMessagingManager CustomMessagingManager;
        public NetworkManager(ulong id)
        {
            clients[id] = this;
            LocalClientId = id;
            CustomMessagingManager = new CustomMessagingManager(id);
        }
    }

    public sealed class CustomMessagingManager
    {
        private readonly ulong id;
        internal int LastLength;
        public CustomMessagingManager(ulong id) => this.id = id;
        private readonly Dictionary<string, Action<ulong,FastBufferReader>> routes = new();
        public void RegisterNamedMessageHandler(string key, Action<ulong,FastBufferReader> handler) => routes.Add(key, handler);
        public void UnregisterNamedMessageHandler(string key) => routes.Remove(key);
        public void SendNamedMessage(string route, ulong receiver, FastBufferWriter buffer, NetworkDelivery delivery)
        {
            LastLength=(int)buffer.stream.Length;
            if (NetworkManager.clients[receiver].CustomMessagingManager.routes.TryGetValue(route, out var receive))
                {
                    var prior=NetworkManager.Singleton;
                    NetworkManager.Singleton=NetworkManager.clients[receiver];
                    try {receive(id, new FastBufferReader(buffer.stream.ToArray()));}
                    finally {NetworkManager.Singleton=prior;}
                }
        }
    }
}
