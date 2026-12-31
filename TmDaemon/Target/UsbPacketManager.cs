using System.Diagnostics;
using LibUsbDotNet;
using LibUsbDotNet.Info;
using LibUsbDotNet.LibUsb;
using Test.Packets;
using Test.Services;
using Test.TargetManager;

namespace Test.Target;

public class UsbPacketManager : IPacketManager
{
    private Task sendTask;
    private Task recvTask;

    private readonly UsbTargetProvider parent;
    
    private readonly ServiceManager serviceManager;

    private UsbInterface? usbIf;
    private CancellationTokenSource usbCts = new();

    private const int     abruptThreadCount = 2;
    private int           curAbruptThreadCount = 0;
    private readonly Lock abruptDisconnectLock    = new();

    private SemaphoreSlim cancelSem = new(0);
    private bool cancelForAbrupt = false;

    private string LogPrefix => string.Format("[usbmgr {0}] ", this.SerialNumber);

    public LocationId UsbLocationId { get; init; }

    private bool isSuspended = false;

    public string SerialNumber { get; init; }
    
    public UsbPacketManager(UsbDevice usb, ServiceManager mgr, UsbTargetProvider parent, string serialNumber)
    {
        this.serviceManager = mgr;
        this.parent         = parent;

        /* Setup usb stuff. */
        usbIf         = new UsbInterface(usb);
        UsbLocationId = usbIf.UsbLocationId;

        /* Assign serial number. */
        this.SerialNumber = serialNumber;
        
        /* Start the send and receive threads. */
        this.StartTasks();
    }

    public void Dispose()
    {
        /* Stop send and recv threads if needed. */
        if (this.usbIf != null)
        {
            StopThreads();
            this.usbIf.Dispose();
        }
        
        /* Tell our parent that we're done. */
        parent.NotifyClose(this);
    }

    public async Task NotifySuspendAsync()
    {
        /* Indicate we're suspended. */
        this.isSuspended = true;
        
        /* Lock the service manager send queue. */
        this.serviceManager.SendLock = true;
    }
    
    public async Task NotifyResumeAsync(object obj)
    {
        Console.WriteLine("[usb] resuming");
        
        Debug.Assert(obj is UsbDevice);
        UsbDevice dev = (UsbDevice)obj;
        
        /* Update our usb interface. */
        Debug.Assert(this.usbIf == null);
        this.usbIf = new UsbInterface(dev);
        
        /* Start the work threads. */
        this.StartTasks();
        
        /* Clear suspended flag. */
        this.isSuspended = false;
        
        /* Clear the send lock. */
        this.serviceManager.SendLock = false;
        
        Console.WriteLine("[usb] resumed");
    }

    private void StartTasks()
    {
        /* Create a new cancelation token. */
        this.usbCts = new();
        this.cancelSem = new(0);
        this.cancelForAbrupt = false;
        
        /* Start 'em. */
        this.sendTask = this.SendThread(this.usbCts.Token);
        Console.WriteLine("[usb] Started USB send task");
        this.recvTask = this.RecvThread(this.usbCts.Token);
        Console.WriteLine("[usb] Started USB recv task");
    }

    private void OnAbruptClose()
    {
        using var l = this.abruptDisconnectLock.EnterScope();

        Debug.WriteLine(LogPrefix + "abrupt close");
        
        /* Signal the cts if this is the first thread. */
        int count = Interlocked.Increment(ref this.curAbruptThreadCount);
        if (count == 1)
        {
            cancelForAbrupt = true;
            usbCts.Cancel();
        }

        /* Peform cleanup on the last thread. */
        if (this.curAbruptThreadCount != abruptThreadCount)
            return;
        
        /* Clear abrupt thread count for next time. */
        this.curAbruptThreadCount = 0;
        
        /* Clear our usb interface. */
        Debug.Assert(this.usbIf != null);
        this.usbIf.Dispose();
        this.usbIf = null;
        
        /* Notify parent so it can do cleanup. */
        if (!isSuspended)
            this.parent.NotifyAbruptClose(this);
    }
    
    private async Task<Error> RecvPacketAsync(Packet pkt, CancellationToken ct)
    {
        /* Receive the packet. */
        Debug.Assert(this.usbIf != null);
        var (err, sz) = await this.usbIf.ReadWaitAsync(pkt.GetBuffer(), 0, Packets.Packet.ActualBufferSize, ct);

        return err;
    }

    private async Task<Error> SendPacketImplAsync(Packet pkt, CancellationToken ct)
    {
        /* First, send the header. */
        Debug.Assert(this.usbIf != null);
        byte[] buf = pkt.GetBuffer();
        var (err, sz)  = await this.usbIf.WriteWaitAsync(buf, 0, Packets.Packet.HeaderSize, ct);
        if (err != Error.Success)
            return err;
        //Console.WriteLine("sendidx = {0}, {1} bytes", j++, pkt.dataSize);

        /* Then the data. */
        //Console.WriteLine(pkt.GetDataSize());
        (err, sz) = await this.usbIf.WriteWaitAsync(buf, Packets.Packet.HeaderSize, pkt.dataSize, ct);

        return err;
    }

    private void StopThreads()
    {
        /* Cancel current transfers. */
        Debug.Assert(this.usbIf != null);
        this.usbCts.Cancel();
        
        /* Wait for both threads to exit. */
        this.cancelSem.Wait();
        this.cancelSem.Wait();
        
        /* Join them. */
        this.recvTask.Wait();
        this.sendTask.Wait();
    }
    
    int j =0;
    private async Task SendThread(CancellationToken ct)
    {
        while (true)
        {
            /* Pop a packet. */
            Packets.Packet pkt;
            try
            {
                pkt = await this.serviceManager.PopSendPacketAsync(usbCts.Token);
            }
            catch(AggregateException)
            {
                Debug.WriteLine(LogPrefix + "send thread cancelled");
                this.cancelSem.Release();
                if (cancelForAbrupt)
                    this.OnAbruptClose();
                return;
            }

            //File.Open(String.Format("send_{0}", j), FileMode.Create).Write(pkt.GetBuffer());
            //pkt.Print();

            /* Send it. */
            Error err = await SendPacketImplAsync(pkt, ct);
            if (this.usbCts.Token.IsCancellationRequested)
            {
                Debug.WriteLine(LogPrefix + "send thread cancelled");
                this.cancelSem.Release();
                return;
            }

            /* Treat other errors as an abrupt disconnect. */
            if (err != Error.Success)
            {
                Debug.WriteLine(LogPrefix + "send thread error: " + err);
                this.cancelSem.Release();
                this.OnAbruptClose();
                return;
            }

            /* Release the packet. */
            pkt.Release();
        }
    }

    private unsafe void PrintUnsafe(Packet pkt)
    {
            fixed (byte* b = &pkt.GetBuffer()[0])
                Console.Error.WriteLine($"pkt addr: " + (IntPtr)b);
    }

    int i = 0;
    private async Task RecvThread(CancellationToken ct)
    {
        while (true)
        {
            /* Allocate a recv packet. */
            Packets.Packet pkt = await this.serviceManager.AllocRecvPacketAsync();
            //PrintUnsafe(pkt);

            /* Wait for a message. */
            Error err = await this.RecvPacketAsync(pkt, ct);
            pkt.ParseHeader();
            Debug.WriteLine($"[usbmgr] packet: err={err}, task_id={pkt.taskId}, type={pkt.taskType}, size={pkt.dataSize}");
            if (ct.IsCancellationRequested)
            {
                Debug.WriteLine(LogPrefix + "recv thread cancelled");
                this.cancelSem.Release();
                return;
            }
            
            /* Treat other errors as an abrupt disconnect. */
            if (err != Error.Success)
            {
                Debug.WriteLine(LogPrefix + "recv thread error: " + err);
                this.cancelSem.Release();
                this.OnAbruptClose();
                return;
            }

            /* Send it to the ServiceManager. */
            //Console.WriteLine("Recv {0}", i);
            //File.Open(String.Format("recv_{0}", i++), FileMode.Create).Write(pkt.GetBuffer());
            await this.serviceManager.OnRecvPacketAsync(pkt);
        }
    }
}
