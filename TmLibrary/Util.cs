
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;

namespace Test;

public static class Util
{
    public static int StrLen(ReadOnlySpan<byte> p)
    {
        int len = 0;
        while (len < p.Length && p[len] == 0)
            len++;
        return len;
    }

    public static string NullTerminatedToString(ReadOnlySpan<byte> p)
    {
        int len = StrLen(p);
        return Encoding.UTF8.GetString(p[..len]);
    }

    public static int StringToNullTerminated(Span<byte> p, string str)
    {
        int len = Math.Min(Encoding.UTF8.GetByteCount(str), p.Length);
        int written = Encoding.UTF8.GetEncoder().GetBytes(str.ToArray(), p, true);
        p[len] = 0;
        return written;
    }
    
    public static int FindNullTerminator(ArraySegment<byte> bs)
    {
        for (int i = 0; i < bs.Count; i++)
        {
            if (bs[i] == 0)
                return i;
        }
        return bs.Count - 1;
    }
    
    public static int FindNullTerminator(byte[] bs, int index, int count)
    {
        return FindNullTerminator(new ArraySegment<byte>(bs, index, count));
    }
    
    public static int FindNullTerminator(byte[] bs)
    {
        return FindNullTerminator(new ArraySegment<byte>(bs));
    }
    
    public static string DecodeNullTerminatedString(Encoding enc, ArraySegment<byte> bs)
    {
        int term = FindNullTerminator(bs);
        return enc.GetString(bs[0..term]);
    }
    
    public static string DecodeNullTerminatedString(Encoding enc, byte[] bs)
    {
        return DecodeNullTerminatedString(enc, new ArraySegment<byte>(bs));
    }
    
    public static string DecodeNullTerminatedString(Encoding enc, byte[] bs, int index, int count)
    {
        return DecodeNullTerminatedString(enc, new ArraySegment<byte>(bs, index, count));
    }

    public static byte[] EncodeNullTerminatedString(Encoding enc, string s) => enc.GetBytes(s + "\00");

}