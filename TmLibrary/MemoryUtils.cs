using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace TmLibrary;

// Borrowed from libhac :)
public class MemoryUtils
{
    public static Span<T> CreateSpan<T>(ref T reference, int length)  where T: unmanaged
    {
        return MemoryMarshal.CreateSpan(ref reference, length);
    }

    public static ReadOnlySpan<T> CreateReadOnlySpan<T>(ref T reference, int length)
    {
        return MemoryMarshal.CreateReadOnlySpan(ref reference, length);
    }

    public static Span<byte> AsByteSpan<T>(ref T value) where T : unmanaged
    {
        return CreateSpan(ref Unsafe.As<T, byte>(ref value), Unsafe.SizeOf<T>());
    }

    public static ReadOnlySpan<byte> AsReadOnlyByteSpan<T>(ref T value) where T : unmanaged
    {
        return CreateReadOnlySpan(ref Unsafe.As<T, byte>(ref value), Unsafe.SizeOf<T>());
    }
}