using TmLibrary.nn;

namespace TmLibrary;


public interface ICommandShell : IDisposable
{
    public Task<Result> LaunchProgramFromHost(string path, string args, string unknownStr, UInt32 launchFlags);
    public Task<Result> LaunchInstalledSystemProgram(UInt64 programId, string args);

    public Task<Result> TerminateProcesses();

    public Task<Result> Reboot();
    public Task<Result> Shutdown();
}