namespace Test.Htcs;

public class RingBuffer
{
    private byte[] buffer;
    private int used;
    private int writeOffset;
    private int readOffset;

    public int Size => this.buffer.Length;
    public int Free => this.Size - this.used;
    public int Used => this.used;
    
    public RingBuffer(int size)
    {
        this.buffer      = new byte[size];
        this.used        = 0;
        this.writeOffset = 0;
        this.readOffset  = 0;
    }

    public int Write(ArraySegment<byte> data)
    {
        /* Min of end segment, free size, and out size. */
        int endSize = Math.Min(Math.Min(this.Size - this.writeOffset, data.Count), this.Free);
        
        data.CopyTo(new ArraySegment<byte>(buffer, this.writeOffset, endSize));
        this.writeOffset += endSize;
        this.used        += endSize;
        if (this.writeOffset == this.Size)
            this.writeOffset = 0;
        
        if (endSize <= data.Count || this.Free == 0)
            return endSize;

        int startSize = Math.Min(this.Free, data.Count - endSize);
        data.CopyTo(new ArraySegment<byte>(buffer, 0, startSize));
        this.writeOffset += startSize;
        this.used        += startSize;
        
        return startSize + endSize;
    }

    public int Read(ArraySegment<byte> outBuf)
    {
        int endSize = Math.Min(Math.Min(this.Size - this.readOffset, outBuf.Count), this.Used);
        
        var startSegment = new ArraySegment<byte>(buffer, this.readOffset, endSize);
        startSegment.CopyTo(outBuf);
        this.readOffset += endSize;
        this.used       -= endSize;
        if (this.readOffset >= this.Size)
            this.readOffset = 0;
        
        if (endSize <= outBuf.Count || this.Used == 0)
            return endSize;

        int startSize = Math.Min(this.Used, outBuf.Count - endSize);
        outBuf.CopyTo(new ArraySegment<byte>(buffer, 0, startSize));
        this.readOffset += startSize;
        this.used       -= startSize;
        
        return startSize + endSize;
    }
}