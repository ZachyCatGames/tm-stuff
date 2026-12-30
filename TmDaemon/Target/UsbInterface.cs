using LibUsbDotNet;
using LibUsbDotNet.Info;
using LibUsbDotNet.LibUsb;
using LibUsbDotNet.Main;

namespace Test.Target;

public class UsbInterface : IDisposable
{
    private readonly UsbDevice         device;
    private readonly UsbEndpointWriter writer;
    private readonly UsbEndpointReader reader;

    public LocationId UsbLocationId => device.LocationId;
    
    public int Timeout { get; set; }

    public UsbInterface(UsbDevice dev)
    {
        this.device = dev;
        this.device.Open();

        this.device.ClaimInterface(this.device.Configs[0].Interfaces[0].Number);

        this.writer = device.OpenEndpointWriter(WriteEndpointID.Ep01);
        this.reader = device.OpenEndpointReader(ReadEndpointID.Ep01);

        this.Timeout  = 1000;
    }
    
    public UsbInterface(UsbDevice dev, int timeout, bool timeoutLoop)
    {
        this.device = dev;
        this.device.Open();
        
        this.device.SetConfiguration(1);
        this.device.ClaimInterface(this.device.Configs[0].Interfaces[0].Number);

        this.writer = device.OpenEndpointWriter(WriteEndpointID.Ep01);
        this.reader = device.OpenEndpointReader(ReadEndpointID.Ep01);

        this.Timeout  = timeout;
    }

    public void Dispose()
    {
        //device.Close();
        this.device.Dispose();
    }

    public void SetTimeout(int Timeout) => this.Timeout = Timeout;

    public Task<(Error, int)> ReadAsync(byte[] buf, int offs, int size) => this.reader.ReadAsync(buf, offs, size, Timeout);

    public async Task<(Error, int)> ReadWaitAsync(byte[] buf, int offs, int size, CancellationToken ct)
    {
        Error err = Error.Timeout;
        int count = -1;
        while (!ct.IsCancellationRequested && err == Error.Timeout)
            (err, count) = await this.reader.ReadAsync(buf, offs, size, 500);

        if (ct.IsCancellationRequested)
            throw new OperationCanceledException();

        return (err, count);
    }

    public Task<(Error, int)> WriteAsync(byte[] buf, int offs, int size) => this.writer.WriteAsync(buf, offs, size, Timeout);

    public async Task<(Error, int)> WriteWaitAsync(byte[] buf, int offs, int size, CancellationToken ct)
    {
        Error err = Error.Timeout;
        int count = -1;
        while (!ct.IsCancellationRequested && err == Error.Timeout)
            (err, count) = await this.writer.WriteAsync(buf, offs, size, 500);

        if (ct.IsCancellationRequested)
            throw new OperationCanceledException();

        return (err, count);
    }
}
