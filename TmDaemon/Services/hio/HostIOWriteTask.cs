namespace Test.Services.hio;

public class HostIOWriteTask : ServiceTask
{
    HostFilesystemManager mgr;

    public HostIOWriteTask(IService parent, HostFilesystemManager mgr, uint taskId) : base(parent, TaskType.WriteFile, taskId, 0)
    {
        this.mgr = mgr;
    }

    protected override async Task Run()
    {
        Int32 totalWritten = 0;

        HioErrorCode err = HioErrorCode.SuccessContinue;
        bool done = false;
        while (!done)
        {
            /* Get and parse a packet. */
            Int64 fd, offset;
            Int32 size;
            bool atEnd;
            using (var pktRef = await this.WaitForPacketByRef())
            {
                /* Parse the packet. */
                var pkt = pktRef.Packet;
                try
                {
                    pkt.Read(out fd);
                    pkt.Read(out offset);
                    pkt.Read(out size);
                    pkt.Read(out atEnd);
                }
                catch (IndexOutOfRangeException)
                {
                    /* Setup our reply. */
                    Packets.Packet r = await this.AllocSendPacketAsync();
                    r.isInitiate = false;
                    r.Write(0); // unused
                    r.Write(HioErrorCode.InvalidArgument);

                    /* Send the reply. */
                    await this.SendPacketAsync(r);
                    return;
                }

                Console.WriteLine("[hio] WriteFile, fd={0}, offs={1}, size={2}", fd, offset, size);

                /* Try to read the file. */
                err = HioErrorCode.SuccessContinue;
                try
                {
                    await this.mgr.WriteFileAsync((int)fd, pkt.GetBuffer(), offset, Packets.Packet.HeaderSize + 0xD, size, GetCancelToken());
                }
                catch (HioException excpt)
                {
                    err = excpt.error;
                    size = 0;
                }
                catch (Exception excpt)
                {
                    Console.WriteLine(excpt);
                }
            }

            /* Advance total written size. */
            totalWritten += size;

            if (atEnd)
                err = HioErrorCode.SuccessEnd;

            /* Send SuccessEnd if this is the final packet. */
            if (err != HioErrorCode.SuccessContinue || atEnd)
                done = true;
        }

        /* Setup our reply. */
        /*
         * NOTE: The totalWritten field is treated similarly to 
         * the total read field in ReadTask, but isn't actually
         * returned over the hipc interface, _shrugs_.
         * It's effectiely unused and this is my guess at its intent.
         */
        Packets.Packet reply = await this.AllocSendPacketAsync();
        reply.isInitiate = false;
        reply.Write(totalWritten); // unused
        reply.Write(err);

        /* Send the reply. */
        await this.SendPacketAsync(reply);
    }
}