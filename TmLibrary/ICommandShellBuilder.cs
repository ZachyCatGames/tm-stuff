namespace TmLibrary;

public interface ICommandShellBuilder
{
    public bool IsValidShellNameForManager(string name);
    
    public bool IsValidShellName(string name);

    public ICommandShell OpenShell(string name, int port);
}