using System;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using TmGui.Services;
using TmLibrary;

namespace TmGui.ViewModels;

using System.Threading.Tasks;
using System.Collections.Generic;

public class TargetViewModel
{
    private const int ConnectTimeoutMs = 20 * 1000;

    private readonly ITargetManager manager;

    private readonly Action onTimeoutAction;
    private readonly Action onConnectDoneAction;

    private readonly Task connectTimeoutTask;
    private readonly CancellationTokenSource connectTimeoutCts = new();

    public ITarget? TargetProxy { get; private set; } = null;
    public ITarget.IUserContext? UserContext { get; private set; } = null;
    
    public ICommandShell? Shell { get; private set; } = null;
    public IPEndPoint? ShellAddress { get; private set; } = null;

    public TargetConnection(ITargetManager mgr, Action onTimeoutAction, Action onConnectDoneAction)
    {
        this.manager = mgr;
        this.onTimeoutAction = onTimeoutAction;
        this.onConnectDoneAction = onConnectDoneAction;

        /* Start the timeout task. */
        this.connectTimeoutTask = this.ConnectTimeoutFunc();
    }

    private async Task ConnectTimeoutFunc()
    {
        /* Wait until the timeout or the connection finishes. */
        try
        {
            await Task.Delay(ConnectTimeoutMs, this.connectTimeoutCts.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        /* Notify parent that we hit the timeout. */
        this.onTimeoutAction();
    }

    public void Dispose()
    {
        
    }

    public void OnConnectionEvent()
    {
        
    }

    public void OnHtcsPortAdded(HtcsEndPoint ep)
    {
        if (ep.PortName == CommandShellBuilderImpl.CsName)
        {
            
        }
    }


}