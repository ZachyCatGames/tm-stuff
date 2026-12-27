using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Text;
using TmLibrary.nn.cs;
using Result = TmLibrary.nn.Result;

namespace TmLibrary;

public class ScsShell : ICommandShell
{
    private ShellClient shellClient;

    private ScsShell(ShellClient client)
    {
        this.shellClient = client;
    }

    public static async Task<ScsShell> Create(IPEndPoint address, CancellationToken ct)
    {
        return new ScsShell(await ShellClient.Create(address, ct));
    }

    public static async Task<ScsShell> Create(IPEndPoint address, int timeoutMs)
    {
        return new ScsShell(await ShellClient.Create(address, timeoutMs));
    }

    public void Dispose()
    {
        this.shellClient.Dispose();
    }
    
    protected nn.Result GetReplyResult(ShellClientManager.ReplyInfo? r)
    {
        if (r == null)
            return nn.cs.Result.InvalidCommand(); // TODO
        
        /* Ensure the buffer is large enough to hold the main header. */
        var reply = (ShellClientManager.ReplyInfo)r;
        if (reply.buffer.Length < Unsafe.SizeOf<nn.cs.ReplyHeader>())
            return nn.cs.Result.InvalidCommand(); // TODO
        
        /* Parse the header, check if the command was successful. */
        ref var header = ref Unsafe.As<byte, nn.cs.ReplyHeader>(ref reply.buffer[0]);
        if (header.result == ReplyResult.Success)
            return nn.Result.Success();
        
        /* Otherwise, check if the buffer is large enough to hold an error reply. */
        if (reply.buffer.Length < Unsafe.SizeOf<nn.cs.CommandReplyError>())
            return nn.cs.Result.InvalidCommand(); // TODO
        
        /* If it is, return the result. */
        ref var errorHeader = ref Unsafe.As<byte, nn.cs.CommandReplyError>(ref reply.buffer[0]);
        return errorHeader.result;
    }
    
    /* NOTE: Some htc:tenv call fatals w/ an fs error if a non-zero length null str is passed for unknownStr. */
    public async Task<nn.Result> LaunchProgramFromHost(string path, string args, string unknownStr, UInt32 launchFlags)
    {
        string adjustedPath = PathConversion.HostToHio(path);
        int pathLength    = Encoding.UTF8.GetByteCount(adjustedPath);
        int argsLength    = Encoding.UTF8.GetByteCount(args);
        int unkLength     = Encoding.UTF8.GetByteCount(unknownStr);
        int bodyHdrLength = Unsafe.SizeOf<nn.cs.CommandBodyLaunchProgramFromHost>();
        int bodyLength    = bodyHdrLength + pathLength + argsLength + unkLength;
        
        /* Allocate the body buffer. */
        byte[] buffer = new byte[bodyLength];
        
        /* Setup the body header. */
        Debug.Assert(buffer.Length >= Unsafe.SizeOf<nn.cs.CommandBodyLaunchProgramFromHost>());
        ref var bodyHdr = ref Unsafe.As<byte, nn.cs.CommandBodyLaunchProgramFromHost>(ref buffer[0]);
        bodyHdr.unknown_0x0         = 0;
        bodyHdr.pathLength          = (uint)pathLength;
        bodyHdr.argsLength          = (uint)argsLength;
        bodyHdr.launchFlags         = launchFlags;
        bodyHdr.unknownStringLength = (uint)unkLength;
        
        /* Write the strings. */
        Encoding.UTF8.GetBytes(adjustedPath, new Span<byte>(buffer, bodyHdrLength,                           pathLength));
        Encoding.UTF8.GetBytes(args,         new Span<byte>(buffer, bodyHdrLength + pathLength,              argsLength));
        Encoding.UTF8.GetBytes(unknownStr,   new Span<byte>(buffer, bodyHdrLength + pathLength + argsLength, unkLength));

        /* Run the command. */
        var reply = await this.shellClient.DoCommandAsync(nn.cs.CommandType.LaunchProgramFromHost, buffer);

        return this.GetReplyResult(reply);
    }

    public async Task<nn.Result> LaunchInstalledSystemProgram(UInt64 programId, string args)
    {
        return nn.cs.Result.InvalidCommand();
    }

    public async Task<Result> TerminateProcesses()
    {
        /* Run the command. */
        var reply = await this.shellClient.DoCommandAsync(nn.cs.CommandType.TerminateProcesses, new byte[0]);
        return this.GetReplyResult(reply);
    }

    public async Task<Result> Reboot()
    {
        /* Run the command. */
        var reply = await this.shellClient.DoCommandAsync(nn.cs.CommandType.Reboot, new byte[0]);
        return this.GetReplyResult(reply);
    }

    public async Task<Result> Shutdown()
    {
        /* Run the command. */
        var reply = await this.shellClient.DoCommandAsync(nn.cs.CommandType.Shutdown, new byte[0]);
        return this.GetReplyResult(reply);
    }
}