using System;
using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using TmLibrary;

namespace TmGui.Services.RemoteVideo;

public class StreamManager
{
    private StreamReceiver receiver;
    private IStreamProcessor videoProcessor;

    private Task? readerTask;

    private CancellationToken cancel = default;

    private string LogPrefix => "[RemoteVideo] ";

    public StreamManager(StreamReceiver receiver, IStreamProcessor videoProcessor)
    {
        this.receiver = receiver;
        this.videoProcessor = videoProcessor;
    }

    public static async Task<StreamManager> Create(DecoderContext decoder, IPEndPoint videoIp, CancellationToken ct)
    {
        var recv = await StreamReceiver.Create(videoIp, ct);
        var vid = new H264DecoderProcessor(decoder);

        return new StreamManager(recv, vid);
    }

    public void Start(CancellationToken ct = default)
    {
        this.cancel = ct;
        this.readerTask = this.ReaderTask();

        /* Start receiver task. */
        this.receiver.Start(ct);

        /* Start the video processor. */
        this.videoProcessor.Start(ct);
    }

    public async Task ReaderTask()
    {
        try
        {
            while (true)
            {
                /* Wait for a packet. */
                var packet = await this.receiver.GetNextPacket(this.cancel);

                /* Forward it to the appropriate location. */
                if (packet.Type == StreamType.Video)
                    this.videoProcessor.ProcessPacket(packet);
                else
                    packet.Buffer.Release();
            }
        }
        catch (OperationCanceledException)
        {
            /* Ignore */
        }
        catch (Exception e)
        {
            Debug.WriteLine(LogPrefix + "unknown exception in ReaderTask:\n" + e);
            DebugUtil.DebugBreak();
        }

    }
}