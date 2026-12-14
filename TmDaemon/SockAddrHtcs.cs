using System.Diagnostics;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using Test.htcs;
using Test.Htcs;
using Test.Packets;
using Test.Services.htcs;

namespace Test;

[StructLayout(LayoutKind.Sequential, Pack = 1)]
public unsafe struct SockAddrHtcs
{
    public const int PackedSize = 0x42;
    public const int PeerNameSizeMax = 0x20;
    public const int PortNameSizeMax = 0x20;
    
    public HtcsAddressFamily Family;
    public fixed byte        PeerName[PeerNameSizeMax];
    public fixed byte        PortName[PortNameSizeMax];

    public SockAddrHtcs()
    {
        Debug.Assert(Unsafe.SizeOf<SockAddrHtcs>() == PackedSize);
        
        this.Family = HtcsAddressFamily.Htcs;
    }
    
    public SockAddrHtcs(HtcsAddressFamily fam, string peer, string port)
    {
        Debug.Assert(Unsafe.SizeOf<SockAddrHtcs>() == PackedSize);
        
        this.Family = fam;
        this.AssignPeerName(peer);
        this.AssignPortName(port);
    }

    public void AssignPeerName(string name)
    {
        fixed (byte* p = this.PeerName)
            this.AssignNameImpl(name, p, PeerNameSizeMax);
    }
    
    public void AssignPortName(string name)
    {
        fixed (byte* p = this.PortName)
            this.AssignNameImpl(name, p, PortNameSizeMax);
    }
    
    public string GetPeerName()
    {
        fixed (byte* p = this.PeerName)
            return this.GetNameImpl(p, PeerNameSizeMax);
    }
    
    public string GetPortName()
    {
        fixed (byte* p = this.PortName)
            return this.GetNameImpl(p, PortNameSizeMax);
    }
    
    private void AssignNameImpl(string name, byte* p, int length) => Util.StringToNullTerminated(new Span<byte>(p, length), name);

    private string GetNameImpl(byte* p, int length) => Util.NullTerminatedToString(new Span<byte>(p, length));
    

}
