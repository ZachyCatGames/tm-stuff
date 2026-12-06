namespace TmLibrary.nn.cs;

public enum CommandType : UInt32
{
    LaunchProgramFromHost        = 1,
    TerminateProcesses           = 2,
    Reboot                       = 4,
    Shutdown                     = 8,
    LaunchInstalledSystemProgram = 14,
}

public enum ReplyResult : UInt32
{
    Success = 1,
    Error   = 2,
}

public struct CommandHeader
{
    public UInt64 cmdNumber;
    public CommandType type;
    public UInt32 size;
}

public struct ReplyHeader
{
    public UInt64 cmdNumber;
    public ReplyResult result;
    public UInt32 size;
}
