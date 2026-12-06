using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Grpc.Core;
using Grpc.Net.Client;
using TmGui.htcs;

namespace TmGui.Services;

public class TargetProxy : ITarget
{
    public string SerialNumber { get; init; }

    private static TargetService.TargetServiceClient client;

    public class UserContext : ITarget.IUserContext
    {
        private readonly int contextId;
        private readonly UInt64 flags;
        private readonly string serialNumber;
        
        public bool HasHTCSEvent => (flags & TargetContextFlags.HTCS) != 0;

        public UserContext(int contextId, UInt64 flags, string serialNumber)
        {
            this.contextId    = contextId;
            this.flags        = flags;
            this.serialNumber = serialNumber;
        }

        public void Dispose()
        {
            try
            {
                client.FinalizeUserContext(new FiniTargetClientContextRequest() { ContextId = this.contextId, SerialNumber = this.serialNumber });
            }
            catch (Exception)
            {
                /* ... */
            }
        }

        public async Task<(TargetResult, PortEvent?)> GetPortEventAsync(CancellationToken ct = default)
        {
            var reply = await TargetProxy.client.GetHtcsPortUpdateAsync(new GetHtcsPortUpdateRequest { ContextId = this.contextId, SerialNumber = serialNumber }, new CallOptions(cancellationToken: ct));
            if (reply.Result == TargetResult.Success)
                return (reply.Result, reply.Event);
            return (reply.Result, null);
        }

        public async Task CloseAsync()
        {
            await TargetProxy.client.FinalizeUserContextAsync(new FiniTargetClientContextRequest() { SerialNumber = this.serialNumber, ContextId = this.contextId });
        }
    }
    
    public static void Initialize(GrpcChannel channel)
    {
        client = new TargetService.TargetServiceClient(channel);
    }
    
    public TargetProxy(string serialNumber)
    {
        SerialNumber = serialNumber;
    }
    
    public async Task<TargetStatus> GetStatus()
    {
        // TODO
        return TargetStatus.Connected;
    }

    public async Task<(TargetResult, TargetInfo)> ConnectAsync()
    {
        var reply = await client.ConnectAsync(
            new ConnectTargetRequest
            {
                SerialNumber = SerialNumber
            }
        );
        
        return (reply.Result, reply.Info);
    }

    public async Task<TargetResult> DisconnectAsync()
    {
        var reply = await client.DisconnectAsync(new DisconnectTargetRequest { SerialNumber = SerialNumber });
        return reply.Result;
    }

    public async Task<(TargetResult, ITarget.IUserContext?)> InitializeUserContextAsync(UInt64 flags)
    {
        var reply = await client.InitializeUserContextAsync(new InitTargetClientContextRequest() { SerialNumber = SerialNumber, Flags = flags });
        if (reply.Result != TargetResult.Success)
            return (reply.Result, null);
        return (reply.Result, new UserContext(reply.ContextId, flags, this.SerialNumber));
    }

    public async Task<(TargetResult, int)> QueryPortCountAsync()
    {
        var reply = await client.QueryHtcsPortCountAsync(new QueryHtcsPortCountRequest { SerialNumber = SerialNumber });
        return (reply.Result, reply.Count);
    }

    public async Task<(TargetResult, List<htcs.PortInfo>)> QueryHtcsPortInfosAsync(int maxCount)
    {
        var reply = await client.QueryHtcsPortInfosAsync(new QueryHtcsPortInfosRequest
        {
            SerialNumber = SerialNumber,
            MaxCount = maxCount
        });

        return (reply.Result, reply.Infos.ToList());
    }
}