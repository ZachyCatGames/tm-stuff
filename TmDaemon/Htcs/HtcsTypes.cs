using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Test.Htcs;

/*
 * Most of the enum type values here are from Atmosphere/libnx.
 * I tried to verify them where possible, but they're ~mostly
 * untouched by tma itself.
 * Added notes on each where applicable.
 */

/*
 * HTCS_AF_HTCS - Official debug fw asserts this value and the failure
 *                msg includes this name.
 */
public enum AddressFamily : UInt16
{
    HTCS_AF_HTCS = 0,
}

/*
 * MSG_WAITALL - nnSdk recv caps the msg size at 0xdfe0 if this is set.
 * MSG_PEEK    - tma recv appear to map this to winsock MSG_PEEK before sending.
 * MSG_OOB     - tma send bumps the task prio if this is set.
 *
 * Additionally, nnSdk recv doesn't allow MSG_WAITALL and MSG_PEEK to be set
 * at the same time.
 */
public enum MessageFlag : Int32
{
    MSG_PEEK    = 1,
    MSG_WAITALL = 2,

    MSG_OOB = (1 << 0x14),
}

/*
 * HTCS_F_GETFL - nnSdk returns a local value for not-connected virtual sockets.
 * HTCS_F_SETFL - nnSdk assigns a local value for not-connected virtual sockets.
 */
public enum FcntlOperation : Int32
{
    HTCS_F_GETFL = 3,
    HTCS_F_SETFL = 4,
}

/*
 * HTCS_O_NONBLOCK - nnSdk returns EAGAIN for not-connected virtual sockets when set.
 */
public enum FcntlFlag : Int32
{
    HTCS_O_NONBLOCK = 4,
}

/*
 * HTCS_SHUT_RD   - ???
 * HTCS_SHUT_WR   - ???
 * HTCS_SHUT_RDWR - LogManager uses this in some reader thread.
 */
public enum ShutdownType : Int32
{
        HTCS_SHUT_RD   = 0,
        HTCS_SHUT_WR   = 1,
        HTCS_SHUT_RDWR = 2,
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
