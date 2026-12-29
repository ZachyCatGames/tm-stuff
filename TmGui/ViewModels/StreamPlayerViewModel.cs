

using System;
using System.Net;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using SkiaSharp;
using TmGui.Views;
using TmGui.Services.RemoteVideo;
using Avalonia.Threading;
using Avalonia.Controls;

namespace TmGui.ViewModels;

public partial class StreamPlayerViewModel : ViewModelBase
{
    private DispatcherTimer? timer = default;

    /*
    private SKBitmap bitmap1;
    private SKBitmap bitmap2;

    public SKBitmap CurrentBitmap { get; set; }
    */
    public StreamPlayer? Player { get; private set; } = null;
    private StreamManager? manager = null;
    private CancellationTokenSource cancel = new();

    private Control? control = null;

    public StreamPlayerViewModel(IPEndPoint ip, CancellationToken ct)
    {
        _ = this.InitializeAsync(ip, ct);
    }

    private async Task InitializeAsync(IPEndPoint ip, CancellationToken ct)
    {
        //this.Player = new StreamPlayer(null);
        //this.manager = await StreamManager.Create(Player.Decoder, ip, ct);

        /* Start the manager. */
        //this.manager.Start(this.cancel.Token);

        this.timer = new DispatcherTimer(TimeSpan.FromSeconds(1d / 5), DispatcherPriority.Render, this.OnRedraw);
    }

    public void SetControl(Control control)
    {
        this.control = control;
    }

    public void ClearControl() => this.control = null;

    private void OnRedraw(object? sender, EventArgs a)
    {
        this.control?.InvalidateVisual();
    }
}