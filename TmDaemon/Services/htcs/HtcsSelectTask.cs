using Test.Htcs;

namespace Test.Services.htcs;

public class HtcsSelectTask : ServiceTask
{
    private TargetSocketManager htcsManager;

    public HtcsSelectTask(IService parent, TargetSocketManager manager, uint taskId) : base(parent, TaskType.Listen, taskId, 0)
    {
        this.htcsManager = manager;
    }

    protected override async Task Run()
    {
        /* Setup fd lists. */
        var readList  = new List<int>();
        var writeList = new List<int>();
        var errorList = new List<int>();
        
        /* Receive info packet. */
        Packets.Packet pkt = await this.WaitForPacket();
        
        /* Parse the timeout. */
        pkt.Read(out UInt64 tvSec);
        pkt.Read(out UInt64 tvUsec);
        
        /* Parse the fd lists. */
        var parseListImpl = (List<int> list) =>
        {
            
        };
    }
}