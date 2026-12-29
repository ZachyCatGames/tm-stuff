using System;
using System.Diagnostics;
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

    private CancellationTokenSource cts = new();

    private string LogPrefix => "[RemoteVideo] ";

    public StreamManager(StreamReceiver receiver, IStreamProcessor videoProcessor)
    {
        this.receiver = receiver;
        this.videoProcessor = videoProcessor;
    }

    public void Start()
    {
        this.readerTask = this.ReaderTask();
    }

    public async Task ReaderTask()
    {
        try
        {
            while (true)
            {
                /* Wait for a packet. */
                var packet = await this.receiver.GetNextPacket(this.cts.Token);

                /* Forward it to the appropriate location. */
                if (packet.Type == StreamType.Video)
                    this.videoProcessor.ProcessBytes(packet.Buffer.Buffer!);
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