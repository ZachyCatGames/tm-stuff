using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using TmGui.htcs;

namespace TmGui.Services;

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
    public Task<(TargetResult, List<htcs.PortInfo>)> QueryHtcsPortInfosAsync(int maxCount);
}