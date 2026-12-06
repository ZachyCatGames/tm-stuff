namespace TmLibrary.nn.cs;

// cmd1
public struct CommandBodyLaunchProgramFromHost
{
    public UInt64 unknown_0x0;
    public UInt32 pathLength;
    public UInt32 argsLength;
    public UInt32 launchFlags;
    public UInt32 unknownStringLength;
}

// cmd2
public struct CommandBodyTerminateProcesses
{
} 

// cmd4
public struct CommandBodyReboot
{
} 

// cmd8
public struct CommandBodyShutdown
{
}

public struct CommandReplyDefaultSuccess
{
}

public struct CommandReplyError
{
    public nn.Result result;
}
