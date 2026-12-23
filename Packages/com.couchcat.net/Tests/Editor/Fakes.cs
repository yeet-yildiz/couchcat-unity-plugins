using System;
using CouchCat.Net.Local;
using UnityEngine;

namespace CouchCat.Net.Tests
{
    internal sealed class FakePlayer : IGamePlayer
    {
        public FakePlayer(int id) => Id = new PlayerId(id);
        public PlayerId Id { get; }
        public string DisplayName => Id.ToString();
        public event Action<IGamePlayer> Changed { add { } remove { } }
    }

    internal sealed class FakeLocalPlayer : ILocalPlayer
    {
        public FakeLocalPlayer(IGamePlayer player) => Player = player;
        public GameObject GameObject => null;
        public Camera Camera => null;
        public Canvas Hud => null;
        public IGamePlayer Player { get; }
        public event Action<ILocalPlayer> ViewChanged { add { } remove { } }
    }

    /// <summary>Registries, a started session and messaging, with <paramref name="players"/> added as local players.</summary>
    internal sealed class LocalWorld : IDisposable
    {
        public readonly LocalSession Session = new LocalSession();
        public readonly PlayerRegistry Players = new PlayerRegistry();
        public readonly LocalPlayerRegistry LocalPlayers = new LocalPlayerRegistry();
        public readonly LocalMessaging Messaging;

        public LocalWorld(int localPlayerCount = 1)
        {
            Messaging = new LocalMessaging(Session, Players, LocalPlayers);
            Session.StartLocal();
            for (int i = 1; i <= localPlayerCount; i++) AddLocal(i);
        }

        public FakePlayer AddLocal(int id)
        {
            var player = new FakePlayer(id);
            Players.TryAdd(player);
            LocalPlayers.TryAdd(new FakeLocalPlayer(player), out _);
            return player;
        }

        public IGamePlayer Player(int id)
        {
            Players.TryGet(new PlayerId(id), out var player);
            return player;
        }

        public void RemovePlayer(int id)
        {
            var player = Player(id);
            if (LocalPlayers.TryGetLocalPlayer(player, out var local)) LocalPlayers.Remove(local);
            Players.Remove(player);
        }

        public void Dispose()
        {
            Session.Leave(); // also resets Log.Side, which is static
            Messaging.Dispose();
        }
    }

    internal struct Ping : IIntent, IMessage, INetSerializable
    {
        public int Value;
        public Ping(int value) => Value = value;
        public void Serialize(INetWriter writer) => writer.WriteInt(Value);
        public void Deserialize(INetReader reader) => Value = reader.ReadInt();
    }

    internal struct Other : IIntent, IMessage, INetSerializable
    {
        public int Value;
        public Other(int value) => Value = value;
        public void Serialize(INetWriter writer) => writer.WriteInt(Value);
        public void Deserialize(INetReader reader) => Value = reader.ReadInt();
    }

    /// <summary>Carries a field that isn't serialized, so a round-trip loses it.</summary>
    internal struct WithLocalOnlyField : IIntent, IMessage, INetSerializable
    {
        public int Sent;
        public int NotSent;
        public void Serialize(INetWriter writer) => writer.WriteInt(Sent);
        public void Deserialize(INetReader reader) => Sent = reader.ReadInt();
    }

    internal struct Position : IIntent, IMessage, INetSerializable
    {
        public Vector3 Value;
        public void Serialize(INetWriter writer) => writer.WriteVector3(Value);
        public void Deserialize(INetReader reader) => Value = reader.ReadVector3();
    }

    /// <summary>Writes a long, reads an int: Deserialize doesn't match Serialize.</summary>
    internal struct Mismatched : IIntent, IMessage, INetSerializable
    {
        public int Value;
        public void Serialize(INetWriter writer) => writer.WriteLong(Value);
        public void Deserialize(INetReader reader) => Value = reader.ReadInt();
    }

    /// <summary>Reads more than it writes.</summary>
    internal struct ReadsTooMuch : IIntent, IMessage, INetSerializable
    {
        public int A, B;
        public void Serialize(INetWriter writer) => writer.WriteInt(A);
        public void Deserialize(INetReader reader)
        {
            A = reader.ReadInt();
            B = reader.ReadInt();
        }
    }

    internal struct Named : IIntent, IMessage, INetSerializable
    {
        public string Name;
        public void Serialize(INetWriter writer) => writer.WriteString(Name);
        public void Deserialize(INetReader reader) => Name = reader.ReadString(64);
    }

    /// <summary>Writes every element of an array field, so a null array throws NullReferenceException.</summary>
    internal struct WithArray : IIntent, IMessage, INetSerializable
    {
        public int[] Values;
        public void Serialize(INetWriter writer)
        {
            writer.WriteInt(Values.Length);
            for (int i = 0; i < Values.Length; i++) writer.WriteInt(Values[i]);
        }
        public void Deserialize(INetReader reader)
        {
            Values = new int[reader.ReadInt()];
            for (int i = 0; i < Values.Length; i++) Values[i] = reader.ReadInt();
        }
    }
}
