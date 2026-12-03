using System;
using Unity.Collections;
using Unity.Netcode;


public struct PlayerData : INetworkSerializable, IEquatable<PlayerData>
{
    public ulong ClientId;
    public int Slot;      
    public FixedString32Bytes Name;
    public bool Ready;

    public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
    {
        serializer.SerializeValue(ref ClientId);
        serializer.SerializeValue(ref Slot);
        serializer.SerializeValue(ref Name);
        serializer.SerializeValue(ref Ready);
    }

    public bool Equals(PlayerData other) =>
        ClientId == other.ClientId && Slot == other.Slot && Name.Equals(other.Name) && Ready == other.Ready;
}
