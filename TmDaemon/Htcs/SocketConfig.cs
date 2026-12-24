

namespace Test.Htcs;

public class SocketConfig
{
    private enum ShutdownFlag
    {
        Read  = 1,
        Write = 2,
    }

    private ShutdownFlag shutdown = 0;

    public bool IsReadShutdown => (this.shutdown & ShutdownFlag.Read) != 0;
    public bool IsWriteShutdown => (this.shutdown & ShutdownFlag.Write) != 0;

    public FcntlFlag Flags { get; private set; }
    
    public bool IsNonBlocking => (this.Flags & FcntlFlag.HTCS_O_NONBLOCK) != 0;

    public SocketConfig()
    {
        this.Flags = 0;
    }

    private int GetFlagImpl(FcntlFlag flag) => (int)this.Flags;

    private int SetFlagImpl(FcntlFlag flag)
    {
        this.Flags = flag;
        return 0;
    }

    public int Fcntl(FcntlOperation op, FcntlFlag flag)
    {
        switch (op)
        {
            case FcntlOperation.HTCS_F_GETFL:
                return this.GetFlagImpl(flag);
            case FcntlOperation.HTCS_F_SETFL:
                return this.SetFlagImpl(flag);
            default:
                throw new HtcsException(ErrorCode.HTCS_EINVAL);
        }
    }

    public void Shutdown (ShutdownType type)
    {
        if (type == ShutdownType.HTCS_SHUT_RD || type == ShutdownType.HTCS_SHUT_RDWR)
            this.shutdown |= ShutdownFlag.Read;
        if (type == ShutdownType.HTCS_SHUT_WR || type == ShutdownType.HTCS_SHUT_RDWR)
            this.shutdown |= ShutdownFlag.Write;
    }
}