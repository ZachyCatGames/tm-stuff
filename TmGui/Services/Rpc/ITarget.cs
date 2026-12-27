using System;
using System.Collections.Generic;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using TmGui.Htcs;

namespace TmGui.Services.Rpc;

public interface ITarget
{
    public interface IUserContext : IDisposable
    {
        public bool HasHTCSEvent { get; }

        public Task<(TargetResult, PortEvent?)> GetPortEventAsync(CancellationToken ct = default);

        public Task CloseAsync();
    }
    
    public Task<TargetStatus> GetStatus();

    public Task<(TargetResult, TargetInfo)> ConnectAsync();
    public Task<TargetResult> DisconnectAsync();
    
    public Task<(TargetResult, IUserContext?)> InitializeUserContextAsync(UInt64 flags);

    public Task<(TargetResult, int)> QueryPortCountAsync();
    public Task<(TargetResult, List<HtcsEndPoint>)> QueryHtcsPortInfosAsync(int maxCount);

    public Task<(TargetResult, IPEndPoint?)> StartRemoteVideo();
    public Task<TargetResult> EndRemoteVideo();
}