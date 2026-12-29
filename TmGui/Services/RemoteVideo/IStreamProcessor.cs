using System;

namespace TmGui.Services.RemoteVideo;

public interface IStreamProcessor
{
    public void ProcessPacket(StreamPacket packet);
}