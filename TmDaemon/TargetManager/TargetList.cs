namespace Test.TargetManager;

public class TargetList : List<Target.Target>, IDisposable
{
    public TargetList() {}
    
    public TargetList(List<Target.Target> list) : base(list) {}

    public void Dispose()
    {
        foreach (var target in this)
        {
            target.Dispose();
        }
    }
}