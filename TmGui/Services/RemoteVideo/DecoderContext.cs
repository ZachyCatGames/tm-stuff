using System.Threading;
using FFmpeg;
using FFmpeg.AutoGen;

namespace TmGui.Services.RemoteVideo;

public unsafe class DecoderContext
{
    public AVCodecContext* CodecContext;
    public Lock CodecLock { get; init; } = new();

    public AVFrame* RenderFrame;
    public AVFrame* ReceiveFrame;

    public AVFrame* Frame1;
    public AVFrame* Frame2;
}
