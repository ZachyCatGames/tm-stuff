using System;
using System.Threading;

namespace TmGui.Services.RemoteVideo;

public interface IStreamProcessor
{
    public void Start(CancellationToken ct);
    public void ProcessPacket(StreamPacket packet);
}