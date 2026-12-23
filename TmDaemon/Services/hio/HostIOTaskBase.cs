using System.Reflection.Metadata.Ecma335;
using Google.Protobuf.Reflection;
using Test.Packets;

namespace Test.Services.hio;

public abstract class HostIOTaskBaseWithManager : HostIOTaskBase
{
    protected HostFilesystemManager mgr;

    public HostIOTaskBaseWithManager(IService parent, HostFilesystemManager mgr, TaskType type, uint taskId) : base(parent, type, taskId)
    {
        this.mgr = mgr;
    }
}

public abstract class HostIOTaskBase : ServiceTask
{
    public HostIOTaskBase(IService parent, TaskType type, uint taskId) : base(parent, type, taskId, 0)
    {}

    protected async Task<Packet> SetupReply(Int64 fd, HioErrorCode error, Int64 output)
    {
        /* Allocate a reply packet. */
        var reply = await this.AllocSendPacketAsync();

        /* Setup the reply. */
        reply.isInitiate = false;
        reply.Write(fd);
        reply.Write(error);
        reply.Write(output);

        return reply;
    }

    protected Task<Packet> SetupReply(Int64 fd, HioErrorCode error) => this.SetupReply(fd, error, 0);

    protected async Task SendReply(Int64 fd, HioErrorCode error, Int64 output)
    {
        await this.SendPacketAsync(await this.SetupReply(fd, error, output));
    }

    protected Task SendReply(Int64 fd, HioErrorCode error) => this.SendReply(fd, error, 0);

    protected Task SendReply(HioErrorCode error) => this.SendReply(-1, error, 0);
}