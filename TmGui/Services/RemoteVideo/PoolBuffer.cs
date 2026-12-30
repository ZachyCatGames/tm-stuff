

using System;
using System.Buffers;
using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Threading;

namespace TmGui.Services.RemoteVideo;

public class PoolBuffer
{
    private static ArrayPool<byte> pool = ArrayPool<byte>.Shared;
    private static ConcurrentBag<PoolBuffer> instances = new();

    private int refCount = 1;

    public byte[]? Buffer { get; private set; }
    public int Length { get; private set; }

    public Span<byte> Span => new Span<byte>(this.Buffer, 0, this.Length);
    public ArraySegment<byte> ArraySegment => new ArraySegment<byte>(this.Buffer!, 0, this.Length);

    private static PoolBuffer GetInstance()
    {
        if(instances.TryTake(out var inst))
            return inst;
        
        return new PoolBuffer();
    }

    private void Rent(int length)
    {
        this.Buffer = pool.Rent(length);
        this.Length = length;
    }

    private void Free()
    {
        pool.Return(this.Buffer!);
        this.Length = 0;
        instances.Add(this);
    }

    public static PoolBuffer Create(int length)
    {
        var inst = GetInstance();
        inst.AddReference();

        inst.Rent(length);

        return inst;
    }

    public void AddReference() => Interlocked.Increment(ref this.refCount);
    public void Release()
    {
        if (Interlocked.Decrement(ref this.refCount) == 0)
        {
            this.Free();
            instances.Add(this);
        }
    }
}

public struct PoolBufferRef : IDisposable
{
    public PoolBuffer InnerBuffer { get; }

    public byte[]? Buffer => this.InnerBuffer.Buffer;
    public int Length => this.InnerBuffer.Length;

    public PoolBufferRef(PoolBuffer buffer)
    {
        this.InnerBuffer = buffer;
        this.InnerBuffer.AddReference();
    }

    public void Dispose()
    {
        this.InnerBuffer.Release();
    }
}