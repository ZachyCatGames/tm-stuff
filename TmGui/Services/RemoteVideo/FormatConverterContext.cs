using FFmpeg.AutoGen;

namespace TmGui.Services.RemoteVideo;

unsafe public struct FormatConverterContext
{
    public SwsContext* ConverterContext { get; init; }
    public AVFrame* Frame { get; init; }
}