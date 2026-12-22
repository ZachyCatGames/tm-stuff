using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using TmLibrary;

namespace Test.RemoteVideo;

/*
 * I'll eventually implement a video player in the gui that natively works w/ the output
 * from `cs`, but in the meantime this produces a tcp stream compatible w/ ffplay.
 * The following ffplay command seems to work fine for playing from this feed:
 * ffplay -f h264 -vf setpts=N/30/TB -fflags nobuffer tcp://127.0.0.1:$PORT
 */
public class RemoteVideoServer : IDisposable
{
    private struct FrameInfo
    {
        public int DataSize;
    }
    
    private readonly byte[] h264_SPS = {
        0x00, 0x00, 0x00, 0x01, 0x67, 0x64, 0x0C, 0x20, 0xAC, 0x2B, 0x40, 0x28, 0x02, 0xDD, 0x35, 0x01, 
        0x0D, 0x01, 0xE0, 0x80, 
    };
    
    private readonly byte[] h264_PPS = {
        0x00, 0x00, 0x00, 0x01, 0x68, 0xEE, 0x3C, 0xB0, 
    };

    private const int MaxPartialFrameSize = 0x1000;

    private readonly Socket destPort;
    private readonly Socket srcSocket;
    
    private readonly RingBuffer videoBuffer = new(0x20000);
    private readonly ConcurrentQueue<FrameInfo> frameList = new();
    private readonly Lock videoBufferLock = new();

    private readonly Task readerTask;
    private readonly Task writerTask;

    private readonly SemaphoreSlim frameCounter = new(0);

    private readonly SemaphoreSlim readerRelease = new(0);
    
    private readonly SemaphoreSlim readerStallRelease = new(0);
    private bool readerStalled = false;

    private readonly CancellationTokenSource cts = new();

    private readonly List<IEventObserver> eventObservers = new();

    public RemoteVideoServer(Socket destPort, Socket srcSocket)
    {
        /* Assign the sockets. */
        this.destPort  = destPort;
        this.srcSocket = srcSocket;
        
        /* Start the reader. */
        this.readerTask = Reader(cts.Token);

        /* Start the writer. */
        this.writerTask = Writer(cts.Token);
        
        Console.WriteLine("[RemoteVideo] started server at {0}", this.destPort.LocalEndPoint.ToString());
    }

    public void Dispose()
    {
        /* Cancel everything. */
        cts.Cancel();
        
        /* Wait for the reader and writer to finish. */
        try
        {
            this.readerTask.Wait();
        }
        catch (Exception e)
        {
            Debug.WriteLine(e.ToString());
        }

        try
        {
            this.writerTask.Wait();
        }
        catch (Exception e)
        {
            Debug.WriteLine(e.ToString());
        }
        
        /* Dispose the src and dest sockets. */
        this.srcSocket.Dispose();
        this.destPort.Dispose();
    }

    public void RegisterObserver(IEventObserver observer) => this.eventObservers.Add(observer);

    public IPEndPoint GetPortEndpoint() => (IPEndPoint)this.destPort.LocalEndPoint;
    
    private async Task Reader(CancellationToken ct)
    {
        int headerSize = Unsafe.SizeOf<StreamFrameHeader>();
        var hdrBuf = new byte[headerSize];
        while (true)
        {
            /* Wait for the writer to have a connection. */
            await this.readerRelease.WaitAsync(ct);
            
            /* Send a byte to indicate we're ready. */
            await SocketUtil.SendExactAsync(this.srcSocket, new ArraySegment<byte>(h264_PPS, 0, 1));
            
            while (true)
            {
                /* Wait for a frame to come in. */
                int offset = 0;
                while (offset < headerSize)
                {
                    int r = await this.srcSocket.ReceiveAsync(new ArraySegment<byte>(hdrBuf, offset, headerSize - offset), ct);
                    if (r < 1)
                    {
                        /* TODO: Cleanup. */
                    }

                    offset += r;
                }

                /* Parse the header. */
                ref var hdr = ref Unsafe.As<byte, StreamFrameHeader>(ref hdrBuf[0]);
                var bodySize = (int)hdr.DataSize;
                var ts = (long)hdr.StartTimestamp;
                
                /* Begin reading body data. */
                int remaining = (int)bodySize;
                offset = 0;
                while (offset < bodySize)
                {
                    using (var l = videoBufferLock.EnterScope())
                    {
                        if (this.videoBuffer.IsFull)
                            readerStalled = false;
                    }

                    if (readerStalled)
                        await readerStallRelease.WaitAsync(ct);
                        
                    
                    /* Write the body into the video ring buffer. */
                    int received = await videoBuffer.WriteAsync(async buf =>
                    {
                        int size = Math.Min(Math.Min(buf.Count, remaining), MaxPartialFrameSize);

                        int r = await this.srcSocket.ReceiveAsync(buf[..size], ct);
                        if (r < 1)
                        {
                            /* TODO: cleanup. */
                        }

                        offset += r;
                        remaining -= r;

                        return r;
                    });
                    
                    /* Add a record of the frame. */
                    this.frameList.Enqueue(new FrameInfo()
                    {
                        DataSize = received
                    });
                    
                    /* Advance the frame counter. */
                    frameCounter.Release();
                }
            }
        }
    }

    private async Task Writer(CancellationToken ct)
    {
        while (true)
        {
            /* Wait for a client. */
            using var destSock = await this.destPort.AcceptAsync();
            
            /* Release the reader. */
            this.readerRelease.Release();
            
            /* Send PPS and SPS NALs. */
            await SocketUtil.SendExactAsync(destSock, h264_SPS);
            await SocketUtil.SendExactAsync(destSock, h264_PPS);

            while (true)
            {
                /* Wait for a new frame. */
                await this.frameCounter.WaitAsync(ct);
                
                /* Pop off a frame record. */
                this.frameList.TryDequeue(out FrameInfo info);

                /* Try to send the frame. */
                int offset = 0;
                int remaining = (int)info.DataSize;
                while (remaining > 0)
                {
                    await this.videoBuffer.ReadAsync(async buf =>
                    {
                        int size = Math.Min(buf.Count, remaining);

                        int r = await destSock.SendAsync(buf[..size], ct);

                        offset += r;
                        remaining -= r;

                        return r;
                    });

                    using (var l = this.videoBufferLock.EnterScope())
                    {
                        if (this.readerStalled)
                            this.readerStallRelease.Release();
                    }
                }
            }
        }
    }

    public static async Task<RemoteVideoServer> Create(IPEndPoint sourceIp, IPEndPoint destIp)
    {
        /* Create a session for the cs remote video port. */
        var sock = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        await sock.ConnectAsync(sourceIp);
        
        /* Setup the dest/output port. */
        var port = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        port.Bind(destIp);
        port.Listen();
        
        /* Create the remote video server. */
        return new RemoteVideoServer(port, sock);
    }
}