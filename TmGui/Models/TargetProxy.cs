using System.Threading;
using Grpc.Core;
using TmGui.htcs;

namespace TmGui.Models;

using System;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Linq;
using Grpc.Net.Client;
using System.Reflection.Metadata;

public class TargetProxy
{
    public string SerialNumber { get; init; }

    private static TargetService.TargetServiceClient client;

    public class UserContext
    {
        private readonly TargetService.TargetServiceClient client;
        private readonly int contextId;
        private readonly UInt64 flags;
        private readonly string serialNumber;

        public bool HasHTCSEvent => (flags & TargetContextFlags.HTCS) != 0;

        public UserContext(TargetService.TargetServiceClient client, int contextId, UInt64 flags, string serialNumber)
        {
            this.client       = client;
            this.contextId    = contextId;
            this.flags        = flags;
            this.serialNumber = serialNumber;
        }

        public async Task<(TargetResult, PortEvent?)> GetPortEventAsync(CancellationToken ct = default)
        {
            var reply = await this.client.GetHtcsPortUpdateAsync(new GetHtcsPortUpdateRequest { ContextId = this.contextId, SerialNumber = serialNumber }, new CallOptions(cancellationToken: ct));
            if (reply.Result == TargetResult.Success)
                return (reply.Result, reply.Event);
            return (reply.Result, null);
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

    public async Task<(TargetResult, UserContext?)> InitializeUserContextAsync(UInt64 flags)
    {
        var reply = await client.InitializeUserContextAsync(new InitTargetClientContextRequest() { SerialNumber = SerialNumber, Flags = flags });
        if (reply.Result != TargetResult.Success)
            return (reply.Result, null);
        return (reply.Result, new UserContext(client, reply.ContextId, flags, this.SerialNumber));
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