using TmLibrary;

namespace Test.Services.hio;

public class HostIOOpenTask : HostIOTaskBaseWithManager
{
    public HostIOOpenTask(IService parent, HostFilesystemManager mgr, uint taskId) : base(parent, mgr, TaskType.OpenFile, taskId)
    {}
    
    protected override async Task Run()
    {
        /* Get and parse a packet. */
        Int64 fdIn;
        UInt32 mode;
        string path;
        using (var pktRef = await this.WaitForPacketByRef())
        {
            var pkt = pktRef.Packet;
            try
            {
                /* Parse the packet. */
                pkt.Read(out fdIn);
                path = pkt.ReadString(0x301);
                pkt.Read(out mode);
            }
            catch (IndexOutOfRangeException)
            {
                await this.SendReply(HioErrorCode.InvalidArgument);
                return;
            }
        }
        
        Console.WriteLine("[hio] Opening file {0}", path);
        
        /* Try to open the file. */
        Int64 fd = -1;
        HioErrorCode err = HioErrorCode.Unknown;
        try
        {
            fd = this.mgr.OpenFile(path, mode);
            err = HioErrorCode.SuccessEnd;
        }
        catch (HioException excpt)
        {
            err = excpt.error;
        }
        catch (Exception e)
        {
            Console.WriteLine("[hio] Unknown exception in OpenFile:\n{0}", e);
            DebugUtil.DebugBreak();
        }

        /* Send a reply. */
        await this.SendReply(fd, err);
    }
}