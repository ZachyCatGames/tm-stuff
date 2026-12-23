using TmLibrary;

namespace Test.Services.hio;

public class HostDirectoryIOOpenTask : HostIOTaskBaseWithManager
{
    public HostDirectoryIOOpenTask(IService parent, HostFilesystemManager mgr, uint taskId) : base(parent, mgr, TaskType.OpenDirectory, taskId)
    {}
    
    protected override async Task Run()
    {
        /* Get and parse a packet. */
        Int64 fdIn;
        UInt64 id;
        UInt32 flags;
        string path;
        using (var pktRef = await this.WaitForPacketByRef())
        {
            var pkt = pktRef.Packet;
            try
            {
                /* Parse the packet. */
                pkt.Read(out fdIn);
                path = pkt.ReadString(0x301);
                pkt.Read(out id);
                pkt.Read(out flags);
            }
            catch (IndexOutOfRangeException)
            {
                await this.SendReply(HioErrorCode.InvalidArgument);
                return;
            }
        }
        
        Console.WriteLine("[hio] opening {0}", path);
        
        /* Try to open the dir. */
        HioErrorCode result = HioErrorCode.Unknown;
        int fd = -1;
        try
        {
            fd = this.mgr.OpenDirectory(path, flags);
            result = HioErrorCode.SuccessEnd;
        }
        catch (HioException excpt)
        {
            result = excpt.error;
        }
        catch (Exception e)
        {
            Console.WriteLine("[hio] Unknown exception in OpenDirectory:\n{0}", e);
            DebugUtil.DebugBreak();
        }

        /* Setup a reply. */
        var reply = await this.SetupReply(fd, result);
        reply.Write(id);

        /* Send reply. */
        await this.SendPacketAsync(reply);
    }
}
