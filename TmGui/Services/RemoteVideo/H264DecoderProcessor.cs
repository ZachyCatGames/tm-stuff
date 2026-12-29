using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using FFmpeg.AutoGen;
using TmLibrary;
using static FFmpeg.AutoGen.ffmpeg;

namespace TmGui.Services.RemoteVideo;

public class H264DecoderProcessor : IStreamProcessor
{
    private DecoderContext context;
    
    /* Frame duration */
    private int timebaseDen;

    unsafe AVPacket* packet;

    private Task? task;
    private CancellationToken cancel = default;

    private long firstTs = -1;

    private Channel<StreamPacket> packetQueue = Channel.CreateBounded<StreamPacket>(
        new BoundedChannelOptions(50)
        {
            SingleWriter = true,
            SingleReader = true,
            FullMode = BoundedChannelFullMode.DropOldest,
        }
    );

    public unsafe H264DecoderProcessor(DecoderContext context)
    {
        this.context = context;

        this.packet = av_packet_alloc();

        this.timebaseDen = context.CodecContext->time_base.den;
    }

    unsafe ~H264DecoderProcessor()
    {
        fixed (AVPacket** p = &this.packet)
            av_packet_free(p);
    }

    public void Start(CancellationToken ct)
    {
        this.cancel = ct;
        this.task = Task.Run(this.DecoderTask);
    }

    public void ProcessPacket(StreamPacket packet)
    {
        if (!this.packetQueue.Writer.TryWrite(packet))
            packet.Buffer.Release();
    }

    private async Task DecoderTask()
    {
        while (!this.cancel.IsCancellationRequested)
        {
            /* Wait for a packet. */
            var pkt = await this.packetQueue.Reader.ReadAsync(this.cancel);

            /* Try decoding the packet up to 5 times. */
            for (int i = 0 ; i < 5; i++)
            {
                /* Attempt decoding. */
                int res = this.DecodePacket(pkt.Buffer, pkt.StartTimestamp);

                if (res == AVERROR(EAGAIN))
                {
                    /* TODO */
                    //DebugUtil.DebugBreak();
                    await Task.Delay(16);
                }
                else if (res != 0)
                {
                    Debug.WriteLine("[RemoteVideo] DecodePacket failed: " + res);
                    DebugUtil.DebugBreak();
                    break;
                }
                else
                {
                    break;
                }
            }

            /* Release the packet. */
            pkt.Buffer.Release();
        }
    }

    public unsafe int DecodePacket(PoolBuffer data, UInt64 ts)
    {
        if (this.firstTs == -1)
            this.firstTs = (long)ts;

        fixed (byte* nalData = data.Span)
        {
            var pkt = this.packet;
            pkt->data = nalData;
            pkt->size = data.Length;
            pkt->pts = pkt->dts = (long)(((long)ts - firstTs) / 1E+6 * timebaseDen);

            lock (this.context.CodecLock)
                return avcodec_send_packet(this.context.CodecContext, pkt);
        }
    }
}