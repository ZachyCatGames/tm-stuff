using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Test.RemoteVideo;

[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct StreamFrameHeader
{
    public UInt32 Unknown_0x0;
    public UInt32 NumFrames;
    public UInt64 StartTimestamp;
    public UInt32 DataSize;
}