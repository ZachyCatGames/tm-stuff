

using System;
using TmLibrary.nn.cs;

namespace TmGui.Services.RemoteVideo;

public struct StreamPacket
{
    public StreamType Type;
    public UInt32 NumFrames;
    public UInt64 StartTimestamp;

    public PoolBuffer Buffer;

    public StreamPacket(StreamType type, ref StreamFrameHeader hdr)
    {
        this.Type = type;
        this.NumFrames = hdr.NumFrames;
        this.StartTimestamp = hdr.StartTimestamp;
        this.Buffer = PoolBuffer.Create((int)hdr.DataSize);
    }
}