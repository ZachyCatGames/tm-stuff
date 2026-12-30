

using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using TmLibrary;
using TmLibrary.nn.cs;

namespace TmGui.Services.RemoteVideo;

public class StreamReceiver
{
    private Socket videoSource;

    private Channel<StreamPacket> receivedPackets = Channel.CreateBounded<StreamPacket>(
        new BoundedChannelOptions(50)
        {
            SingleWriter = false,
            SingleReader = true,
            FullMode = BoundedChannelFullMode.DropOldest
        }
    );

    private Task? videoTask = null;
    private CancellationToken cancel = default;

    public StreamReceiver(Socket videoSource)
    {
        this.videoSource = videoSource;
    }

    public static async Task<StreamReceiver> Create(IPEndPoint address, CancellationToken ct = default)
    {
        var sock = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.IP);
        await sock.ConnectAsync(address, ct);
        return new StreamReceiver(sock);
    }

    public void Start(CancellationToken ct)
    {
        this.cancel = ct;
        this.videoTask = this.ReceiverTask(StreamType.Video, this.videoSource);
    }

    public async Task<StreamPacket> GetNextPacket(CancellationToken ct) => await this.receivedPackets.Reader.ReadAsync(ct);

    private async Task ReceiverTask(StreamType type, Socket source)
    {
        var header = new byte[Unsafe.SizeOf<StreamFrameHeader>()];
        while (true)
        {
            /* Read the frame header. */
            int recv = await SocketUtil.ReceiveExactAsync(source, header, this.cancel);
            if (recv != 0x14)
            {
                Debug.WriteLine("TODO");
                DebugUtil.DebugBreak();
            }



            /* Parse the header. */
            ref var hdr = ref Unsafe.As<byte, StreamFrameHeader>(ref header[0]);
            var packet = new StreamPacket(type, ref hdr);

            Debug.WriteLine($"[RemoteVideo] Packet: size={hdr.DataSize}, ts={hdr.StartTimestamp}, frames={hdr.NumFrames}");

            /* Read stream data. */
            recv = await SocketUtil.ReceiveExactAsync(source, packet.Buffer.ArraySegment!, this.cancel);
            if (recv != packet.Buffer.Length)
            {
                Debug.WriteLine("TODO");
                DebugUtil.DebugBreak();
            }

            Debug.WriteLine("[RemoteVideo] Received");

            /* Stash it. */
            await this.receivedPackets.Writer.WriteAsync(packet, this.cancel);

            Debug.WriteLine("[RemoteVideo] Saved");
        }
    }
}