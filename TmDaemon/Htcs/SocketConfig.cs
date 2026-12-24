

namespace Test.Htcs;

public class SocketConfig
{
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
}