namespace TmGui.Services.RemoteVideo;

public interface IStreamProcessor
{
    public void ProcessBytes(byte[] bytes);
}