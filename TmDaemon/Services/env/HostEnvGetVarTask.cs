

using System.Text;

namespace Test.Services.env;

public class HostEnvGetVarTask : ServiceTask
{
    public HostEnvGetVarTask(IService parent, uint taskId) : base(parent, TaskType.GetVar, taskId, 0)
    {}

    protected override async Task Run()
    {
        /* Wait for a packet. */
        string? varName;
        using (var pktRef = await this.WaitForPacketByRef())
        {
            try
            {
                varName = pktRef.Packet.ReadString(Packets.Packet.DataMaxSize);
            }
            catch (IndexOutOfRangeException)
            {
                varName = null;
            }
        }

        Console.WriteLine("[env] GetEnvVar");
        
        /* Get the env var if the given name is valid. */
        string? varValue = null;
        if (varName != null)
            varValue = HostEnvManager.GetEnvironmentVariable(varName);
        
        /* Setup a reply. */
        Packets.Packet reply = await this.AllocSendPacketAsync();
        reply.isInitiate = false;

        /* Check if a var was found. */
        if (varValue is string value)
        {
            reply.Write((Int32)EnvErrorCode.Success);
            reply.Write(Encoding.UTF8.GetBytes(value));
        }
        else if (varName != null)
        {
            reply.Write((Int32)EnvErrorCode.NotFound);
        }
        else
        {
            reply.Write(EnvErrorCode.MiscError);
        }

        /* Send it. */
        await this.SendPacketAsync(reply);
    }
}