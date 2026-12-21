using System.Net.Sockets;

namespace TmLibrary;

public static class SocketUtil
{
    public static async Task<int> ReceiveExactAsync(Socket socket, ArraySegment<byte> buffer)
    {
        int recvd = 0;
        int target = buffer.Count;
        while (recvd < target)
        {
            int cur = await socket.ReceiveAsync(buffer);
            if (cur <= 0)
            {
                return cur;
            }

            recvd += cur;
            buffer = buffer[cur..];
        }

        return recvd;
    }
    
    public static async Task<int> SendExactAsync(Socket socket, ArraySegment<byte> buffer)
    {
        int recvd = 0;
        int target = buffer.Count;
        while (recvd < target)
        {
            int cur = await socket.SendAsync(buffer);
            if (cur <= 0)
            {
                return cur;
            }

            recvd += cur;
            buffer = buffer[cur..];
        }

        return recvd;
    }
}