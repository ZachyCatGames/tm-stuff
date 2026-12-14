using LibUsbDotNet;
using Test.Htcs;

namespace Test.Services.htcs;

public abstract class HtcsTaskBase : ServiceTask
{
    protected TargetSocketManager htcsManager;
    
    public HtcsTaskBase(IService parent, TargetSocketManager manager, TaskType type, uint taskId) : base(parent, type, taskId, 0)
    {
        this.htcsManager = manager;
    }

    protected async Task SendStandardReply(int fd, ErrorCode error, int retval)
    {
        /* Allocate a reply packet. */
        var reply = await this.AllocSendPacketAsync();

        /* Setup our reply. */
        var header = new HtcsTaskReplyHeader()
        {
            FileDescriptor = fd,
            ErrorCode = ResultConversion.HtcsToTmipc(error),
            ReturnValue = retval
        };
        reply.isInitiate = false;
        reply.Write(header);
        
        /* Send the reply. */
        await this.SendPacketAsync(reply);
    }
}