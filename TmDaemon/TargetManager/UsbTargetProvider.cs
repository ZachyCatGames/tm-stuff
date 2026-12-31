using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Threading.Channels;
using LibUsbDotNet;
using LibUsbDotNet.Info;
using LibUsbDotNet.LibUsb;
using Test.Packets;
using Test.Services;
using Test.Target;
using Test.Htcs;

namespace Test.TargetManager;

public class UsbTargetProvider : ITargetProvider
{
    class TargetInfoReader : IDisposable
    {
        // connect + beacon reply
        private const UInt32 InitializeServiceId     = 0xcd5ed1b8;
        // disconnect + no reply
        private const UInt32 FinalizeServiceId       = 0xf97fe6b9;
        // beacon reply
        private const UInt32 QueryAgentInfoServiceId = 0x3a8ddd94;
        // send host info + no reply
        private const UInt32 SendHostInfoServiceId   = 0x4d4a6c24;
        
        private readonly UsbInterface usbIf;

        private async Task<bool> SendPacket(Packet pkt)
        {
            /* Send the header. */
            var (err, sent) = await usbIf.WriteAsync(pkt.GetBuffer(), 0, Packet.HeaderSize);
            if (err != Error.Success)
            {
                return false;
            }
            
            /* Send the body. */
            (err, sent) = await usbIf.WriteAsync(pkt.GetBuffer(), Packet.HeaderSize, pkt.dataSize);
            if (err != Error.Success)
            {
                return false;
            }

            return true;
        }

        private async Task<bool> ReceivePacket(Packet pkt)
        {
            /* Receive the whole packet. */
            var (err, received) = await usbIf.ReadAsync(pkt.GetBuffer(), 0, Packet.PacketMaxSize);
            return err == Error.Success;
        }
        
        private async Task<BeaconPacket?> GetBeaconImpl(uint serviceId)
        {
            var pkt = new Packet();
            pkt.Reset();
            pkt.serviceId = serviceId;
            pkt.Write(4);
            pkt.WriteHeader();

            if (!await this.SendPacket(pkt))
                return null;

            if (!await this.ReceivePacket(pkt))
                return null;
            
            /* Parse the reply. */
            pkt.ParseHeader();
            string beaconStr = pkt.ReadString(0x1000);
            return new BeaconPacket(beaconStr);
        }
        
        public TargetInfoReader(UsbDevice dev)
        {
            this.usbIf = new UsbInterface(dev, 500, false);
        }

        public void Dispose() => usbIf.Dispose();

        public async Task<BeaconPacket?> GetBeacon()
        {
            for (int i = 0; i < 5; i++)
            {
                var reply = await this.GetBeaconImpl(QueryAgentInfoServiceId);
                if (reply != null)
                    return reply;
            }

            return null;
        }

        public async Task<BeaconPacket?> Connect()
        {
            for (int i = 0; i < 5; i++)
            {
                var reply = await this.GetBeaconImpl(InitializeServiceId);
                if (reply != null)
                    return reply;
            }

            return null;
        }

        public async Task SendHostBeacon(int bcid, int ps)
        {
            string beacon = string.Format("\nBCID: {0}\nPS: {1}\n", bcid, ps);
            var pkt = new Packet();
            pkt.Reset();
            pkt.serviceId = SendHostInfoServiceId;
            pkt.Write((UInt32)beacon.Length + 1);
            pkt.Write(beacon);
            pkt.WriteHeader();

            await this.SendPacket(pkt);
        }
    }

    const int SdkProductId = 0x3000;
    const int SdkVendorId = 0x57E;

    private const int TmipcBcidVersionCurrent = 96;

    private ITargetManager     parent;
    private IHostSocketManager socketManager;

    private SemaphoreSlim asyncLock = new(1);

    private Dictionary<string, Target.Target> connectedBySerial = new();
    private Dictionary<string, Target.Target> connectedByBusId = new();

    private UsbContext context;

    private Task? hotplugMonitor;
    private CancellationTokenSource? hotplugCts;
    private readonly Channel<DeviceEventArgs> hotplugEvents = Channel.CreateUnbounded<DeviceEventArgs>();
    private readonly Dictionary<string, TargetInfo> attachedByBusId = new();
    private readonly Dictionary<string, (TargetInfo, string)> attachedBySerial = new();
    private bool discoveryEnabled = false;

    private string LogPrefix => "[usb provider] ";

    public UsbTargetProvider(ITargetManager parent, IHostSocketManager socketManager)
    {
        this.parent        = parent;
        this.socketManager = socketManager;
        
        /* Setup USB Context */
        this.context = new UsbContext();
        this.context.SetDebugLevel(LibUsbDotNet.LogLevel.Debug);
    }

    public void Dispose()
    {
        /* Stop hotplug. */
        if (this.hotplugMonitor != null)
            this.EndTargetHotplug();
        
        /* Destroy our usb context. */
        this.context.Dispose();
        
        /* The manager _should_ have already closed all targets. */
        Debug.Assert(this.connectedBySerial.Count == 0);
    }
    
    private async Task<BeaconPacket?> GetBeaconPacket(UsbDevice device)
    {
        using (var reader = new TargetInfoReader((UsbDevice)device))
        {
            return await reader.GetBeacon();
        }
    }
    
    public async Task<int> QueryDisconnectedCountAsync()
    {
        using var l = await AsyncLockHolder.EnterAsync(asyncLock);
        return this.attachedByBusId.Count;
    }

    public async Task<List<TargetInfo>> QueryDisconnectedInfosAsync()
    {
        using var l = await AsyncLockHolder.EnterAsync(asyncLock);
        return this.attachedByBusId.Values.ToList();
    }

    public async Task<int> QueryConnectedCountAsync()
    {
        using var l = await AsyncLockHolder.EnterAsync(asyncLock);
        return this.connectedBySerial.Count;
    }

    public async Task<List<TargetInfo>> QueryConnectedInfosAsync()
    {
        using var l = await AsyncLockHolder.EnterAsync(asyncLock);
        
        var list = new List<TargetInfo>();
        foreach (var target in this.connectedBySerial.Values)
            list.Add(target.Info);

        return list;
    }

    private async Task<bool> StartConnectionImpl(TargetInfoReader reader, bool forResume)
    {
        /* Send host info. */
        await reader.SendHostBeacon(TmipcBcidVersionCurrent, forResume ? 1 : 0);
                
        /* Connect. */
        if (await reader.Connect() == null)
            return false;

        return true;
    }
    
    private async Task<bool> StartConnection(UsbDevice dev, bool forResume)
    {
        using (var reader = new TargetInfoReader(dev))
        {
            return await this.StartConnectionImpl(reader, forResume);
        }
    }
    
    public async Task<Target.Target?> ConnectAsync(string serialNumber)
    {
        using var l = await AsyncLockHolder.EnterAsync(asyncLock);

        if (connectedBySerial.TryGetValue(serialNumber, out var target))
            return target;

        if (!attachedBySerial.TryGetValue(serialNumber, out var info))
            return null;

        var (targInfo, id) = info;
        targInfo.Status = TargetStatus.Connected;

        using (var dev = (UsbDevice)context.Find(x => x.LocationId.ToString() == id))
        {
            var srvMgr = new ServiceManager();

            if (!await this.StartConnection((UsbDevice)dev.Clone(), false))
            {
                srvMgr.Dispose();
                return null;
            }
        
            /* Setup packet manager. */
            UsbPacketManager pktMgr;
            try
            {
                pktMgr = new UsbPacketManager((UsbDevice)dev.Clone(), srvMgr, this, targInfo.SerialNumber);
            }
            catch (Exception e)
            {
                srvMgr.Dispose();
                return null;
            }

            /* Setup Target. */
            Target.Target targ;
            try
            {
                targ = new Target.Target(this.parent, this.socketManager, srvMgr, pktMgr, targInfo);
            }
            catch (Exception e)
            {
                srvMgr.Dispose();
                pktMgr.Dispose();
                return null;
            }
            
            /* Add the target to the target list. */
            this.connectedBySerial[serialNumber] = targ;
            this.connectedByBusId[targ.Info.Address] = targ;

            return targ;
        }
    }

    public void BeginTargetHotplug()
    {
        if (this.context.IsUsingHotplug)
            return;

        Debug.Assert(this.attachedByBusId.Count == 0);
        Debug.Assert(this.attachedBySerial.Count == 0);
        Debug.Assert(this.hotplugMonitor == null);
        Debug.Assert(this.hotplugCts == null);
        
        /* Register an event listener. */
        this.context.DeviceEvent += this.HotplugCallback;
        
        /* Start the hotplug monitor. */
        this.hotplugCts = new();
        this.hotplugMonitor = this.HotplugWorker();
        
        /* Begin usb hotplug. */
        this.context.RegisterHotPlug();
    }

    public void EndTargetHotplug()
    {
        Debug.Assert(hotplugCts != null);
        Debug.Assert(hotplugMonitor != null);
        
        /* Stop hotplug. */
        this.context.UnregisterHotPlug();
        
        /* Signal that we're done. */
        this.hotplugCts.Cancel();
#if !DEBUG
        try
#endif
        {
            this.hotplugMonitor.Wait();
        }
#if !DEBUG
        catch (Exception e)
        {
            Console.WriteLine("HotplugMonitor threw an exception:\n{0}", e);
        }
#endif

        /* Remove ourself as an event listen. */
        this.context.DeviceEvent -= this.HotplugCallback;

        /* Cleanup. */
        this.attachedByBusId.Clear();
        this.attachedBySerial.Clear();
        this.hotplugCts.Dispose();
        this.hotplugCts = null;
        this.hotplugMonitor = null;

        Debug.WriteLine(LogPrefix + "stopped hotplug");
    }
    
    private void HotplugCallback(object? sender, DeviceEventArgs e)
    {
        this.hotplugEvents.Writer.TryWrite(e);
    }

    private async Task HandleDevicePlugged(DeviceArrivedEventArgs e)
    {
        using UsbDevice dev = e.Device;
        LocationId id = dev.LocationId;
        string idStr = id.ToString();

        Debug.WriteLine(LogPrefix + "device connected, busid: " + idStr);
        
        /* Do nothing if this is already registered. */
        if (this.attachedByBusId.ContainsKey(idStr))
            return;
        
        /* Check if the device corresponds to an already-connected, awake device. */
        if (this.connectedByBusId.TryGetValue(id.ToString(), out var foundTarg) && !foundTarg.IsSuspended)
        {
            Debug.Assert(this.connectedBySerial.ContainsKey(foundTarg.Info.SerialNumber));

            Debug.WriteLine(LogPrefix + "device is an already registered target: " + foundTarg.Info.SerialNumber);
            
            var info = new TargetInfo()
            {
                Address        = idStr,
                ConnectionType = "USB",
                SerialNumber   = foundTarg.Info.SerialNumber,
                Status         = TargetStatus.Connected,
                BcidVersion    = foundTarg.Info.BcidVersion
            };
            
            /* Register the connected device's info. */
            this.attachedByBusId.Add(idStr, info);
            this.attachedBySerial.Add(foundTarg.Info.SerialNumber, (info, idStr));
            
            /* Notify parent. */
            this.parent.NotifyDiscoveryEvent(foundTarg.Info, true);
            return;
        }

        /* Ignore it if it's not a NintendoSDK device. */
        if (dev.ProductId == SdkProductId || dev.VendorId == SdkVendorId)
        {
            Debug.WriteLine(LogPrefix + "device is a target");

            bool reconnect = false;
            Target.Target? target;
            BeaconPacket? beacon;
            using (var reader = new TargetInfoReader((UsbDevice)dev.Clone()))
            {
                Debug.WriteLine(LogPrefix + "reading beacon packet");

                beacon = await reader.GetBeacon();
                if (beacon is null)
                    return;
                
                /* Check if this is an asleep connected target. */
                var isConnected = this.connectedBySerial.TryGetValue(beacon!.SN, out target);
                reconnect = isConnected && target!.Info.Status == TargetStatus.Asleep && beacon!.PS != 0;
                if (reconnect)
                {
                    Debug.WriteLine(LogPrefix + "device is a target resuming from sleep: " + target!.Info.SerialNumber);

                    /* Start the connection. */
                    if (!await this.StartConnectionImpl(reader, true))
                        return;
                }
                else if (isConnected && target!.Info.Status == TargetStatus.Asleep)
                {
                    Debug.WriteLine(LogPrefix + "device was disconnected while suspended, starting new connection");

                    /* This happens if the target was disconnected during sleep. */
                    /* Disconnect the current instance. */
                    await this.parent.DisconnectTargetAsync(target!);
                }
                else
                {
                    Debug.WriteLine(LogPrefix + "device is a new target");
                }
            }

            Debug.Assert(beacon != null);
            if (reconnect)
            {
                Debug.Assert(target is not null);

                /* Give the device to the target. */
                await target.NotifyResume((UsbDevice)dev.Clone());

                /* Register the device as attached. */
                this.attachedByBusId.Add(idStr, target.Info);
                this.attachedBySerial.Add(target.Info.SerialNumber, (target.Info, idStr));
            }
            else
            {
                /* Parse the beacon packet. */
                var info = new TargetInfo()
                {
                    Address        = idStr,
                    ConnectionType = "USB",
                    SerialNumber   = beacon!.SN,
                    Status         = TargetStatus.Disconnected,
                    BcidVersion    = (int)beacon!.BCID
                };

                /* Add target info. */
                this.parent.NotifyDiscoveryEvent(info, true);
                this.attachedByBusId.Add(idStr, info);
                this.attachedBySerial.Add(info.SerialNumber, (info, idStr));
            }
        }
        else
        {
            Debug.WriteLine(LogPrefix + "device is not a target");
        }
    }

    private void HandleDeviceUnplugged(DeviceLeftEventArgs e)
    {
        /* Bail if this device isn't registered as attached. */
        var devInfo = e.DeviceInfo.PortInfo.ToString();
        if (!this.attachedByBusId.TryGetValue(devInfo, out var info))
            return;

        /* Remove it. */
        parent.NotifyDiscoveryEvent(this.attachedByBusId[devInfo], false);
        this.attachedBySerial.Remove(info.SerialNumber);
        this.attachedByBusId.Remove(devInfo);
    }
    
    private async Task HotplugWorker()
    {
        while (true)
        {
            DeviceEventArgs e;
            try
            {
                Debug.Assert(this.hotplugCts != null);
                e = await this.hotplugEvents.Reader.ReadAsync(this.hotplugCts.Token);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            
            if (e is DeviceArrivedEventArgs)
            {
#if !DEBUG
                try 
#endif
                {
                    await this.HandleDevicePlugged((DeviceArrivedEventArgs)e);
                }
#if !DEBUG
                catch (Exception except)
                {
                    Console.WriteLine("HandleDevicePlugged threw an exception:\n{0}", except);
                }
#endif
                
            }
            else if (e is DeviceLeftEventArgs)
            {
#if !DEBUG
                try
#endif
                {
                    this.HandleDeviceUnplugged((DeviceLeftEventArgs)e);
                }
#if !DEBUG
                catch (Exception except)
                {
                    Console.WriteLine("HandleDeviceUnplugged threw an exception:\n{0}", except);
                }
#endif
            }
        }

    }

    public void NotifyClose(UsbPacketManager child)
    {
        //using var l = AsyncLockHolder.Enter(asyncLock);
        
        /* Do nothing if it isn't registered. */
        var id = child.SerialNumber;
        if (!this.connectedBySerial.ContainsKey(id))
            return;
        
        /* Remove it from our target list. */
        this.connectedByBusId.Remove(child.UsbLocationId.ToString());
        this.connectedBySerial.Remove(id);
    }

    public void NotifyAbruptClose(UsbPacketManager child)
    {
        //using var l = AsyncLockHolder.Enter(asyncLock);

        /* Do nothing if it isn't a registered target. */
        var id = child.SerialNumber;
        if (!this.connectedBySerial.ContainsKey(id))
            return;

        /* Notify the parent target. */
        this.parent.NotifyAbruptDisconnectEvent(this.connectedBySerial[id]);
    }
}