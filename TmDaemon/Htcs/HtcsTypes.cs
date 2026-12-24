using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Test.Htcs;

public enum AddressFamily : UInt16
{
    HTCS_AF_HTCS = 0,
}

public enum MessageFlag : Int32
{
    MSG_PEEK    = 1,
    MSG_WAITALL = 2,

    MSG_OOB = (1 << 0x14),
}

public enum FcntlOperation : Int32
{
    HTCS_F_GETFL = 3,
    HTCS_F_SETFL = 4,
}

public enum FcntlFlag : Int32
{
    HTCS_O_NONBLOCK = 4,
}

[StructLayout(LayoutKind.Sequential, Pack = 1)]
public unsafe struct SockAddrHtcs
{
    public const int PackedSize = 0x42;
    public const int PeerNameSizeMax = 0x20;
    public const int PortNameSizeMax = 0x20;
    
    public Htcs.AddressFamily Family;
    public fixed byte        PeerName[PeerNameSizeMax];
    public fixed byte        PortName[PortNameSizeMax];

    public SockAddrHtcs()
    {
        Debug.Assert(Unsafe.SizeOf<SockAddrHtcs>() == PackedSize);
        
        this.Family = Htcs.AddressFamily.HTCS_AF_HTCS;
    }
    
    public SockAddrHtcs(Htcs.AddressFamily fam, string peer, string port)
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
