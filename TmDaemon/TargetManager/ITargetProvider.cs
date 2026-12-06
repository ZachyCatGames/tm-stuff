namespace Test.TargetManager;

public interface ITargetProvider : IDisposable
{
    public Task<int> QueryDisconnectedCountAsync();
    public Task<List<TargetInfo>> QueryDisconnectedInfosAsync();
    
    public Task<int> QueryConnectedCountAsync();
    public Task<List<TargetInfo>> QueryConnectedInfosAsync();
    
    public Task<Target.Target?> ConnectAsync(string serialNumber);

    public void BeginTargetHotplug();
    public Task EndTargetHotplug();
}
