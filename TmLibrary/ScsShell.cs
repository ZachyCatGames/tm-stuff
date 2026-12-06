using TmLibrary.nn;

namespace TmLibrary;

public class ScsShell : ICommandShell
{


    public async Task<nn.Result> LaunchProgramFromHost(string path, string args, string unknownStr, UInt32 launchFlags)
    {
        return nn.cs.Result.InvalidCommand();
    }

    public async Task<nn.Result> LaunchInstalledSystemProgram(UInt64 programId, string args)
    {
        return nn.cs.Result.InvalidCommand();
    }

    public async Task<Result> TerminateProcesses()
    {
        return nn.cs.Result.InvalidCommand();
    }

    public async Task<Result> Reboot()
    {
        return nn.cs.Result.InvalidCommand();
    }

    public async Task<Result> Shutdown()
    {
        return nn.cs.Result.InvalidCommand();
    }
}