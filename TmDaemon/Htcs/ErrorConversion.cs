using System.Net.Sockets;

namespace Test.Htcs;

public static class ErrorConversion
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
}
