namespace Test.Packets;

public struct PacketRef : IDisposable
{
    public Packet Packet { get; }

    public PacketRef(Packet pkt)
    {
        this.Packet = pkt;
    }

    public void Dispose() => this.Packet.Release();
}