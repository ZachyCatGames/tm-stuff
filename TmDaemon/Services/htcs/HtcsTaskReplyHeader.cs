using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Test.Services.htcs;

[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct HtcsTaskReplyHeader
{
    public int FileDescriptor;
    public int ReturnValue;
    public int ErrorCode;

    public HtcsTaskReplyHeader(int fd, int retval, int error)
    {
        Debug.Assert(Unsafe.SizeOf<HtcsTaskReplyHeader>() == 0xC);
        this.FileDescriptor = fd;
        this.ReturnValue = retval;
        this.ErrorCode = error;
    }
}
