using System.Runtime.CompilerServices;
using System.Text;
using Test.Services;
using TmLibrary;

namespace Test.Packets;

public class Packet
{
    public const int HeaderSize    = 0x20;
    public const int DataMaxSize   = 0xE000;
    public const int PacketMaxSize = HeaderSize + DataMaxSize;
    public const int ActualBufferSize = 0xE800;

    private readonly PacketQueue? sourceQueue;

    private readonly byte[]             buffer;
    private readonly ArraySegment<byte> headerBuffer;
    private readonly ArraySegment<byte> dataBuffer;
    private int                         bufferPos;

    public UInt32   serviceId;
    public UInt32   taskId;
    public TaskType taskType;
    public bool     isInitiate;
    public int dataSize { get; private set; }

    public int BufferRemaining => PacketMaxSize - bufferPos;


    public Packet(PacketQueue srcQ)
    {
        this.sourceQueue  = srcQ;
        this.buffer       = new byte[ActualBufferSize];
        this.headerBuffer = new ArraySegment<byte>(buffer, 0, HeaderSize);
        this.dataBuffer   = new ArraySegment<byte>(buffer, HeaderSize, DataMaxSize);
        this.bufferPos    = HeaderSize;
    }

    public Packet()
    {
        this.sourceQueue = null;
        this.buffer       = new byte[ActualBufferSize];
        this.headerBuffer = new ArraySegment<byte>(buffer, 0, HeaderSize);
        this.dataBuffer   = new ArraySegment<byte>(buffer, HeaderSize, DataMaxSize);
        this.bufferPos    = HeaderSize;
    }

    public void Reset() => bufferPos = HeaderSize;

    public void ParseHeader()
    {
        var hdr    = new PacketHeader(buffer);
        serviceId  = hdr.serviceId;
        taskId     = hdr.taskId;
        taskType   = (TaskType)hdr.taskType;
        isInitiate = hdr.isInitiate != 0;
        dataSize   = hdr.dataSize;
    }

    public void WriteHeader()
    {
        dataSize = bufferPos - HeaderSize;
        
        var hdr = new PacketHeader(serviceId, taskId, (ushort)taskType, isInitiate ? (byte)1 : (byte)0, dataSize);
        hdr.WriteTo(buffer);
    }

    // NOTE: AsyncRelease shouldn't ever be needed
    public void Release()
    {
        /* Release ourself to our source queue. */
        if (this.sourceQueue != null)
            sourceQueue.Add(this);
    }

    public byte[] GetBuffer() => buffer;

    public void AdvancePosition(int amt) => bufferPos += amt;
    
    public int GetRemainingSize() => PacketMaxSize - bufferPos;

    public ArraySegment<byte> GetHeaderBuffer() => headerBuffer;

    public ArraySegment<byte> GetDataBuffer(int size) => new ArraySegment<byte>(buffer, HeaderSize, size);

    public ArraySegment<byte> GetDataBuffer(int offset, int size) => new ArraySegment<byte>(buffer, HeaderSize + offset, size);
    
    public ArraySegment<byte> GetDataBuffer() => dataBuffer;

    public int GetWrittenDataSize() => bufferPos - HeaderSize;

    public bool TryWrite<T>(T v) where T : unmanaged
    {
        var size = Unsafe.SizeOf<T>();
        if (size > this.BufferRemaining)
            return false;
        
        ReadOnlySpan<byte> vBytes = MemoryUtils.AsReadOnlyByteSpan(ref v);
        
        vBytes.CopyTo(new Span<byte>(this.buffer, this.bufferPos, size));

        bufferPos += size;
        
        return true;
    }
    
    public void Write<T>(T v) where T : unmanaged
    {
        var size = Unsafe.SizeOf<T>();
        if (size > this.BufferRemaining)
            throw new IndexOutOfRangeException();
        
        ReadOnlySpan<byte> vBytes = MemoryUtils.AsReadOnlyByteSpan(ref v);
        
        vBytes.CopyTo(new Span<byte>(this.buffer, this.bufferPos, size));

        bufferPos += size;
    }
    
    public void Write(byte[] bytes)
    {
        bytes.CopyTo(buffer, bufferPos);
        bufferPos += bytes.Length;
    }

    public bool TryRead<T>(out T? v) where T : unmanaged
    {
        var size = Unsafe.SizeOf<T>();
        if (size > this.BufferRemaining)
        {
            v = null;
            return false;
        }

        T tmp = new();
        Span<byte> vBytes = MemoryUtils.AsByteSpan(ref tmp);

        var bufSpan = new Span<byte>(this.buffer, bufferPos, size);
        bufSpan.CopyTo(vBytes);
        
        bufferPos += size;

        v = tmp;
        return true;
    }
    
    public void Read<T>(out T v) where T : unmanaged
    {
        var size = Unsafe.SizeOf<T>();
        if (size > this.BufferRemaining)
            throw new IndexOutOfRangeException();

        T tmp = new();
        Span<byte> vBytes = MemoryUtils.AsByteSpan(ref tmp);

        var bufSpan = new Span<byte>(this.buffer, bufferPos, size);
        bufSpan.CopyTo(vBytes);

        v = tmp;
        
        bufferPos += size;
    }
    
    public string ReadString(int maxLength)
    {
        /* Find terminator. */
        int size = Util.FindNullTerminator(buffer, bufferPos, Math.Min(this.GetRemainingSize(), maxLength));

        /* Actually convert the string. */
        string str = Encoding.UTF8.GetString(buffer, bufferPos, size);

        bufferPos += size + 1;
        return str;
    }

    public void Write(string s)
    {
        var bytes = Encoding.UTF8.GetBytes(s);
        bytes.CopyTo(buffer, bufferPos);
        bufferPos += bytes.Length + 1;
        Write((byte)0); // write 0
    }

    public ArraySegment<byte> Read(int c)
    {
        var off  = bufferPos - HeaderSize;
        var b = dataBuffer[off..(off + c)].ToArray();
        
        bufferPos  += c;
        
        return b;
    }

    public void Print()
    {
        Console.WriteLine("\tServiceId  = {0:X08}", serviceId);
        Console.WriteLine("\tTaskId     = {0:X}", taskId);
        Console.WriteLine("\tTaskType   = {0:X}", taskType);
        Console.WriteLine("\tIsInitiate = {0}", isInitiate);
        Console.WriteLine("\tDataSize   = {0:X08}", dataSize);
        Console.WriteLine("{0}", BitConverter.ToString(buffer, HeaderSize, dataSize));
    }
}
