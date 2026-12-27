using System;
using System.Collections.Generic;
using System.Threading.Tasks;


namespace TmGui.Services.Rpc;

public interface ITargetManager
{
    public interface IUserContext : IDisposable
    {
        public bool HasTargetEvent    { get; }
        public bool HasDiscoverTarget { get; }

        public Task<GetTargetUpdateReply> GetTargetUpdateAsync();

        public Task<DiscoverTargetReply> DiscoverTargetAsync();

        public Task CloseAsync();
    }
    
    public Task<IUserContext> InitializeUserContextAsync(UInt64 flags);

    public ITarget CreateTarget(string serialNum);

    public Task<(TargetResult, int)> QueryTargetCount(QueryType type);
    public Task<(TargetResult, List<TargetInfo>)> QueryTargetInfo(QueryType type, int maxCount);
}