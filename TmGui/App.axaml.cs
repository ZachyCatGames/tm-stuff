using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using TmGui.ViewModels;
using TmGui.Views;
using Grpc.Net.Client;
using TmGui.Services.MessageBox;
using TmGui.Services.Rpc;
using TmLibrary;
using TmGui.Services;
using System;
using System.Threading.Tasks;
using System.Threading;
using static FFmpeg.AutoGen.ffmpeg;
using FFmpeg.AutoGen;

namespace TmGui;

public partial class App : Application
{
    private GrpcChannel? channel = null;
    private TargetManagerProxy? managerProxy = null;

    private TargetConnectionManager? connManager = null;

    private MainViewModel? mainViewModel = null;
    
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override async void OnFrameworkInitializationCompleted()
    {
        Thread.Sleep(2000);

        // TODO
        ffmpeg.RootPath = "/home/zachary/ffmpeg_build/lib/";

        /* Setup grpc channel. */
        channel = GrpcChannel.ForAddress("http://localhost:5138"); // 5138
        
        /* Setup static vars for proxy objects. */
        TargetManagerProxy.Initialize(channel);
        TargetProxy.Initialize(channel);
        
        /* Setup manager proxy. */
        this.managerProxy = new TargetManagerProxy();

        /* Setup connection manager. */
        this.connManager = TargetConnectionManager.Create(this.managerProxy);
        
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.Exit += this.OnExit;

            this.mainViewModel = new(this.connManager, new MessageBoxFactoryForGui());
            desktop.MainWindow = new MainWindow
            {
                DataContext = this.mainViewModel,
            };
        }

        base.OnFrameworkInitializationCompleted();
    }

    private void OnExit(object? sender, ControlledApplicationLifetimeExitEventArgs e)
    {
        if (this.connManager != null)
        {
            this.connManager.Dispose();
            this.connManager = null;
        }
        ShellClient.FinalizeManager();
    }
}