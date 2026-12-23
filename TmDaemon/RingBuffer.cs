namespace Test;

public class RingBuffer
{
    private byte[] buffer;
    private int used;
    private int writeOffset;
    private int readOffset;

    public int Size => this.buffer.Length;
    public int Free => this.Size - this.used;
    public int Used => this.used;

    public bool IsEmpty => this.Used == 0;
    public bool IsFull => this.Free == 0;

    public delegate int Reader(ArraySegment<byte> buffer);
    public delegate int Writer(ArraySegment<byte> buffer);
    
    public delegate Task<int> AsyncReader(ArraySegment<byte> buffer);
    public delegate Task<int> AsyncWriter(ArraySegment<byte> buffer);
    
    public RingBuffer(int size)
    {
        this.buffer      = new byte[size];
        this.used        = 0;
        this.writeOffset = 0;
        this.readOffset  = 0;
    }

    public int Write(Writer writer)
    {
        /* Min of end segment, free size, and out size. */
        int endSize = Math.Min(this.Size - this.writeOffset, this.Free);

        int endWritten = writer(new ArraySegment<byte>(buffer, this.writeOffset, endSize));
        this.writeOffset += endWritten;
        this.used        += endWritten;
        if (this.writeOffset >= this.Size)
            this.writeOffset = 0;
        
        if (endWritten < endSize || this.IsFull)
            return endWritten;
        
        int startWritten = writer(new ArraySegment<byte>(buffer, 0, this.Free));
        this.writeOffset += startWritten;
        this.used        += startWritten;
        
        return startWritten + endWritten;
    }

    public int Read(Reader reader, bool peek = false)
    {
        int endSize = Math.Min(this.Size - this.readOffset, this.Used);

        int endRead = reader(new ArraySegment<byte>(buffer, this.readOffset, endSize));
        int startSize;
        if (!peek)
        {
            this.readOffset += endRead;
            startSize = Interlocked.Add(ref this.used, -endRead);
        }
        else
        {
            startSize = this.used - endRead;
        }

        if (this.readOffset >= this.Size && !peek)
            this.readOffset = 0;
        
        if (endRead < endSize || this.IsEmpty)
            return endRead;
        
        int startRead = reader(new ArraySegment<byte>(buffer, 0, startSize));
        if (!peek)
        {
            this.readOffset += startRead;
            Interlocked.Add(ref this.used, -startRead);
        }

        return startRead + endRead;
    }

    public async Task<int> WriteAsync(AsyncWriter writer)
    {
        /* Min of end segment, free size, and out size. */
        int endSize = Math.Min(this.Size - this.writeOffset, this.Free);

        int endWritten = await writer(new ArraySegment<byte>(buffer, this.writeOffset, endSize));
        Interlocked.Add(ref this.used, endWritten);
        this.writeOffset += endWritten;
        if (this.writeOffset >= this.Size)
            this.writeOffset = 0;
        
        if (endWritten < endSize || this.IsFull)
            return endWritten;
        
        int startWritten = await writer(new ArraySegment<byte>(buffer, 0, this.Free));
        Interlocked.Add(ref this.used, startWritten);
        this.writeOffset += startWritten;
        
        return startWritten + endWritten;
    }

    public async Task<int> ReadAsync(AsyncReader reader, bool peek = false)
    {
        int endSize = Math.Min(this.Size - this.readOffset, this.Used);

        int endRead = await reader(new ArraySegment<byte>(buffer, this.readOffset, endSize));
        int startSize;
        if (!peek)
        {
            this.readOffset += endRead;
            startSize = Interlocked.Add(ref this.used, -endRead);
        }
        else
        {
            startSize = this.used - endRead;
        }

        if (this.readOffset >= this.Size && !peek)
            this.readOffset = 0;
        
        if (endRead < endSize || this.IsEmpty)
            return endRead;
        
        int startRead = await reader(new ArraySegment<byte>(buffer, 0, startSize));
        if (!peek)
        {
            this.readOffset += startRead;
            Interlocked.Add(ref this.used, -startRead);
        }

        return startRead + endRead;
    }
    
    public int Discard(int count)
    {
        return this.Read(x =>
        {
            int curCount = Math.Min(x.Count, count);
            count -= curCount;
            return curCount;
        });
    }
}