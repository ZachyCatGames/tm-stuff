using Grpc.Core;
using Test.TargetManager;

namespace Test.Target;

public class TargetServiceImpl : Test.TargetService.TargetServiceBase
{
    private readonly ITargetManager manager;

    public TargetServiceImpl(ITargetManager manager)
    {
        this.manager = manager;
    }
    
    public override async Task<ConnectTargetReply> Connect(ConnectTargetRequest request, ServerCallContext context)
    {
        var info = await manager.ConnectTargetAsync(request.SerialNumber);
        if (info == null)
            return new ConnectTargetReply { Result = TargetResult.TargetNotFound };
        
        return new ConnectTargetReply
        {
            Result = TargetResult.Success,
            Info   = info
        };
    }

    public override async Task<DisconnectTargetReply> Disconnect(DisconnectTargetRequest request, ServerCallContext context)
    {
        /* Get the target. */
        var target = await manager.GetTargetAsync(request.SerialNumber);
        if (target == null)
            return new DisconnectTargetReply { Result = TargetResult.NotConnected };
        
        /* Disconnect the target. */
        await manager.DisconnectTargetAsync(target);
        
        return new DisconnectTargetReply
        {
            Result = TargetResult.Success
        };
    }
    
    public override async Task<InitTargetClientContextReply> InitializeUserContext(InitTargetClientContextRequest request, ServerCallContext context)
    {
        /* Get the target. */
        var target = await manager.GetTargetAsync(request.SerialNumber);
        if (target == null)
            return new InitTargetClientContextReply { Result = TargetResult.NotConnected };
        
        int contextId = await target.InitializeClientContext(request.Flags);

        if (contextId < 0)
        {
            /* TODO: What result should this be? */
            return new InitTargetClientContextReply()
            {
                Result = TargetResult.Success,
                ContextId = -1,
            };
        }

        return new InitTargetClientContextReply()
        {
            Result = TargetResult.Success,
            ContextId = contextId
        };
    }
    
    public override async Task<FiniTargetClientContextReply> FinalizeUserContext(FiniTargetClientContextRequest request, ServerCallContext context)
    {
        /* Get the target. */
        var target = await manager.GetTargetAsync(request.SerialNumber);
        if (target == null)
            return new FiniTargetClientContextReply { Result = TargetResult.NotConnected };
        
        TargetResult res = await target.FinalizeClientContext(request.ContextId);

        return new FiniTargetClientContextReply()
        {
            Result    = res,
            ContextId = request.ContextId
        };
    }

    public override async Task<QueryHtcsPortByNameReply> QueryHtcsPortByName(QueryHtcsPortByNameRequest request, ServerCallContext context)
    {
        /* Get the target. */
        var target = await manager.GetTargetAsync(request.SerialNumber);
        if (target == null)
            return new QueryHtcsPortByNameReply { Result = TargetResult.NotConnected };
        
        /* Call on target. */
        var info = target.QueryHtcsPortByName(request.PortName);

        if (info == null)
            return new QueryHtcsPortByNameReply { Result = TargetResult.PortNotFound };
        
        /* Setup our reply. */
        return new QueryHtcsPortByNameReply { Result = TargetResult.Success, Info = info };
    }
    
    public override async Task<QueryHtcsPortCountReply> QueryHtcsPortCount(QueryHtcsPortCountRequest request, ServerCallContext context)
    {
        /* Get the target. */
        var target = await manager.GetTargetAsync(request.SerialNumber);
        if (target == null)
            return new QueryHtcsPortCountReply { Result = TargetResult.NotConnected };
        
        /* Call on target. */
        int count = target.QueryHtcsPortCount();
        
        /* Setup our reply. */
        return new QueryHtcsPortCountReply { Result = TargetResult.Success, Count = count };
    }
    
    public override async Task<QueryHtcsPortInfosReply> QueryHtcsPortInfos(QueryHtcsPortInfosRequest request, ServerCallContext context)
    {
        /* Get the target. */
        var target = await manager.GetTargetAsync(request.SerialNumber);
        if (target == null)
            return new QueryHtcsPortInfosReply { Result = TargetResult.NotConnected };

        if (request.MaxCount < 0)
            return new QueryHtcsPortInfosReply { Result = TargetResult.InvalidSize };
        
        /* Call on target. */
        var infos = target.QueryHtcsPortInfos(request.MaxCount);

        /* Setup our reply. */
        var reply = new QueryHtcsPortInfosReply { Result = TargetResult.Success };
        reply.Infos.AddRange(infos);
        return reply;
    }

    public override async Task<GetHtcsPortUpdateReply> GetHtcsPortUpdate(GetHtcsPortUpdateRequest request, ServerCallContext context)
    {
        /* Get the target. */
        var target = await manager.GetTargetAsync(request.SerialNumber);
        if (target == null)
            return new GetHtcsPortUpdateReply { Result = TargetResult.NotConnected };
        
        /* Call on target. */
        var (result, info) = await target.GetHtcsPortUpdateAsync(request.ContextId, context.CancellationToken);

        /* Return error reply on error. */
        if (result != TargetResult.Success)
            return new GetHtcsPortUpdateReply() { Result = result };
        
        /* Setup our reply. */
        return new GetHtcsPortUpdateReply
        {
            Result = result,
            Event  = info
        };
    }

    public override async Task<StartRemoteVideoReply> StartRemoteVideo(StartRemoteVideoRequest request, ServerCallContext context)
    {
        /* Get the target. */
        var target = await manager.GetTargetAsync(request.SerialNumber);
        if (target == null)
            return new StartRemoteVideoReply { Result = TargetResult.NotConnected };
        
        /* Call on target. */
        var (result, ip) = await target.StartRemoteVideo();
        
        /* Return error reply on error. */
        if (result != TargetResult.Success)
            return new StartRemoteVideoReply() { Result = result };
        
        /* Setup success reply. */
        return new StartRemoteVideoReply()
        {
            Result = result,
            Ip = ip.Address.ToString(),
            Port = (uint)ip.Port,
        };
    }
    
    public override async Task<EndRemoteVideoReply> EndRemoteVideo(EndRemoteVideoRequest request, ServerCallContext context)
    {
        /* Get the target. */
        var target = await manager.GetTargetAsync(request.SerialNumber);
        if (target == null)
            return new EndRemoteVideoReply { Result = TargetResult.NotConnected };

        /* Call on target. */
        var result = await target.EndRemoteVideo();
        
        /* Send a reply. */
        return new EndRemoteVideoReply()
        {
            Result = result
        };
    }
}