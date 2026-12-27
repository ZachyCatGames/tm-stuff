using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Grpc.Core;
using Grpc.Net.Client;

namespace TmGui.Services.Rpc;

public class TargetManagerProxy : ITargetManager
{
    private static TargetManagerService.TargetManagerServiceClient client;

    public class UserContext : ITargetManager.IUserContext
    {
        private readonly int contextId;
        private readonly UInt64 flags;

        public bool HasTargetEvent => (flags & ManagerContextFlags.TargetEvent) != 0;
        public bool HasDiscoverTarget => (flags & ManagerContextFlags.TargetDiscover) != 0;
        
        public UserContext(int ctxId, UInt64 flags)
        {
            this.contextId = ctxId;
            this.flags     = flags;
        }
        
        public void Dispose()
        {
            try
            {
                client.FinalizeUserContext(new FiniManagerClientContextRequest() { ContextId = this.contextId });
            }
            catch (Exception)
            {
                /* ... */
            }
        }

        public async Task<GetTargetUpdateReply> GetTargetUpdateAsync(CancellationToken ct = default)
        {
            if (!HasTargetEvent)
                return new GetTargetUpdateReply() { Result = TargetResult.CtxOpNotEnabled };
            return await client.GetTargetUpdateAsync(new GetTargetUpdateRequest { ContextId = contextId }, new CallOptions(cancellationToken: ct));
        }

        public async Task<DiscoverTargetReply> DiscoverTargetAsync(CancellationToken ct = default)
        {
            if (!HasDiscoverTarget)
                return new DiscoverTargetReply { Result = TargetResult.CtxOpNotEnabled };
            return await client.DiscoverTargetAsync(new DiscoverTargetRequest { ContextId = contextId }, new CallOptions(cancellationToken: ct));
        }

        public async Task CloseAsync()
        {
            await client.FinalizeUserContextAsync(new FiniManagerClientContextRequest { ContextId = contextId });
        }
    }
    
    public static void Initialize(GrpcChannel channel)
    {
        client = new TargetManagerService.TargetManagerServiceClient(channel);
    }
    
    public TargetManagerProxy() {}

    public async Task<ITargetManager.IUserContext> InitializeUserContext(UInt64 flags)
    {
        var reply = client.InitializeUserContext(new InitManagerClientContextRequest { Flags = flags });
        return new UserContext(reply.ContextId, flags);
    }

    public async Task<ITargetManager.IUserContext> InitializeUserContextAsync(UInt64 flags)
    {
        var reply = await client.InitializeUserContextAsync(new InitManagerClientContextRequest { Flags = flags });
        return new UserContext(reply.ContextId, flags);
    }

    public ITarget CreateTarget(string serialNum) => new TargetProxy(serialNum);
    
    public async Task<(TargetResult, int)> QueryTargetCount(QueryType type)
    {
        var reply = await client.QueryTargetCountAsync(new QueryTargetCountRequest { Type = type });
        return (reply.Result, reply.Count);
    }

    public async Task<(TargetResult, List<TargetInfo>)> QueryTargetInfo(QueryType type, int maxCount)
    {
        var reply = await client.QueryTargetInfoAsync(new QueryTargetInfoRequest { Type = type, MaxCount = maxCount });
        return (reply.Result, reply.Targets.ToList());
    }
}