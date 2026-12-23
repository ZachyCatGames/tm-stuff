using System.Net.Sockets;

namespace Test.Htcs;

public static class Conversions
{
    public static ErrorCode SocketErrorToError(SocketError error)
    {
        switch (error)
        {
            case SocketError.Success: return ErrorCode.HTCS_ENONE;
            case SocketError.Fault: return ErrorCode.HTCS_EFAULT;
            case SocketError.AccessDenied: return ErrorCode.HTCS_EACCES;
            case SocketError.Interrupted: return ErrorCode.HTCS_EINTR;
            case SocketError.InvalidArgument: return ErrorCode.HTCS_EINVAL;
            case SocketError.TooManyOpenSockets: return ErrorCode.HTCS_EMFILE;
            case SocketError.WouldBlock: return ErrorCode.HTCS_EAGAIN; // this might be diff in some contexts?
            case SocketError.AddressAlreadyInUse: return ErrorCode.HTCS_EADDRINUSE;
            case SocketError.HostDown:
            case SocketError.HostUnreachable:
            case SocketError.HostNotFound:
            case SocketError.AddressNotAvailable: 
                return ErrorCode.HTCS_EADDRNOTAVAIL;
            case SocketError.NetworkDown: return ErrorCode.HTCS_ENETDOWN;
            case SocketError.ConnectionAborted: return ErrorCode.HTCS_ECONNABORTED;
            case SocketError.ConnectionRefused: return ErrorCode.HTCS_ECONNREFUSED;
            case SocketError.ConnectionReset: return ErrorCode.HTCS_ECONNRESET;
            
            case SocketError.NoBufferSpaceAvailable: return ErrorCode.HTCS_ENOBUFS;
            case SocketError.IsConnected: return ErrorCode.HTCS_EALREADY;
            case SocketError.NotConnected: return ErrorCode.HTCS_ENOTCONN;
            case SocketError.Shutdown: return ErrorCode.HTCS_ENONE; // seems to be what happens on Linux...
            
            default: return ErrorCode.HTCS_EUNKNOWN;
        }
    }

    private enum WinsockMessageFlags
    {
        MSG_OOB            = 0x1,
        MSG_PEEK           = 0x2,
        MSG_DONEROUTE      = 0x4,
        MSG_WAITALL        = 0x8,
        MSG_INTERRUPT      = 0x10,
        MSG_PUSH_IMMEDIATE = 0x20,
        MSG_PARTIAL        = 0x8000,
    }

    /* Recv under gen1 appears to winsock flags. Send sends the flags unmodified. */
    public static MessageFlag ConvertFromWinsockMsgFlags(int f)
    {
        /*
         * NOTE: Recv sends flags untouched if MSG_PEEK and MSG_WAITALL
         * are both cleared. We don't account for this here.
         */
        MessageFlag fo = 0;
        if ((f & (int)WinsockMessageFlags.MSG_PEEK) != 0)
            fo |= MessageFlag.MSG_PEEK;
        if ((f & (int)WinsockMessageFlags.MSG_WAITALL) != 0)
            fo |= MessageFlag.MSG_WAITALL;

        return fo;
    }
}
