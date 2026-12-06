namespace TmLibrary;

public class CommandShellBuilderImpl : ICommandShellBuilder
{
    public const string CsName          = "iywys@$cs";
    public const string CsForRunnerName = "iywys@&csForRunnerTools";

    public bool IsValidShellNameForManager(string name) => name == CsName;
    
    public bool IsValidShellName(string name) => name == CsForRunnerName;

    public ICommandShell OpenShell(string name, int port)
    {
        throw new NotImplementedException();
    }
}