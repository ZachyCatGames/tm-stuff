using System.Runtime.InteropServices;

namespace TmLibrary.nn.cs;

[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct StreamFrameHeader
{
    public UInt32 Unknown_0x0;
    public UInt32 NumFrames;
    public UInt64 StartTimestamp;
    public UInt32 DataSize;
}
