using System.Diagnostics;
using Test.Htcs;
using Test.Packets;

namespace Test.Services.htcs;


public class HostHtcsService : ServiceBase
{
    const uint ServiceId = 0xB644D830;
    private readonly TargetSocketManager manager;
    private bool useSendProgress;

    public HostHtcsService(ServiceManager mgr, TargetSocketManager portMgr, bool useSendProgress) : base(ServiceId, mgr)
    {
        manager = portMgr;
        this.useSendProgress = useSendProgress;
    }

    public override ServiceTask? ProcessNewRequest(Packets.Packet pkt)
    {
        ServiceTask? task = null;
#if HTCS_TASK_DEBUG
        //Console.WriteLine("packet get");
        //pkt.Print();
        //Debug.WriteLine($"[htcs] packet: task_id={pkt.taskId}, type={pkt.taskType}, size={pkt.dataSize}");
#endif
        switch ((TaskType)pkt.taskType)
        {
            case TaskType.Socket:
                task = this.ProcessSocket(pkt);
                break;
            case TaskType.Close:
                task = this.ProcessClose(pkt);
                break;
            case TaskType.Bind:
                task = this.ProcessBind(pkt);
                break;
            case TaskType.Listen:
                task = this.ProcessListen(pkt);
                break;
            case TaskType.Accept:
                task = this.ProcessAccept(pkt);
                break;
            case TaskType.Recv:
                task = this.ProcessRecv(pkt);
                break;
            case TaskType.Send:
                task = this.ProcessSend(pkt);
                break;
            case TaskType.Shutdown:
                task = this.ProcessShutdown(pkt);
                break;
            case TaskType.Fcntl:
                task = this.ProcessFcntl(pkt);
                break;
            case TaskType.Select:
                task = this.ProcessSelect(pkt);
                break;
            default:
                Console.WriteLine("[htcs] Unknown Task Type:");
                pkt.Print();
                //pkt.Release();
                break;
        }

        return task;
    }
    
    HtcsSocketTask ProcessSocket(Packet pkt) => new (this, manager, pkt.taskId);
    HtcsCloseTask ProcessClose(Packet pkt) => new (this, manager, pkt.taskId);
    HtcsBindTask ProcessBind(Packet pkt) => new (this, manager, pkt.taskId);
    HtcsListenTask ProcessListen(Packet pkt) => new (this, manager, pkt.taskId);
    HtcsAcceptTask ProcessAccept(Packet pkt) => new (this, manager, pkt.taskId);
    HtcsRecvTask ProcessRecv(Packet pkt) => new (this, manager, pkt.taskId);
    HtcsSendTask ProcessSend(Packet pkt) => new (this, manager, pkt.taskId, this.useSendProgress);
    HtcsShutdownTask ProcessShutdown(Packet pkt) => new (this, manager, pkt.taskId);
    HtcsFcntlTask ProcessFcntl(Packet pkt) => new (this, manager, pkt.taskId);
    HtcsSelectTask ProcessSelect(Packet pkt) => new(this, manager, pkt.taskId);

}
