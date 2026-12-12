using System.Net.Sockets;
using Test.Services.htcs;

namespace Test.Htcs;

public class HtcsException : Exception
{
    public ErrorCode error;

    public HtcsException()
    {
        this.error = ErrorCode.HTCS_EUNKNOWN;
    }

    public HtcsException(SocketError err)
    {
        this.error = ResultConversion.SocketToHtcs(err);
    }

    public HtcsException(ErrorCode err)
    {
        this.error = err;
    }
}