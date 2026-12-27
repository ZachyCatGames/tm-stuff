using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using TmGui.ViewModels;
using TmGui.Views;
using Grpc.Net.Client;
using TmGui.Services.MessageBox;
using TmGui.Services.Rpc;
using TmLibrary;

namespace TmGui;

public partial class App : Application
{
    private GrpcChannel? channel = null;
    private TargetManagerProxy? managerProxy = null;
    private MainViewModel? mainViewModel = null;
    
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        /* Setup grpc channel. */
        channel = GrpcChannel.ForAddress("http://localhost:5138");
        
        /* Setup static vars for proxy objects. */
        TargetManagerProxy.Initialize(channel);
        TargetProxy.Initialize(channel);
        
        /* Setup manager proxy. */
        managerProxy = new();
        
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.Exit += this.OnExit;

            this.mainViewModel = new(managerProxy, new MessageBoxFactoryForGui());
            desktop.MainWindow = new MainWindow
            {
                DataContext = this.mainViewModel,
            };
        }

        base.OnFrameworkInitializationCompleted();
    }

    private void OnExit(object? sender, ControlledApplicationLifetimeExitEventArgs e)
    {
        if (this.mainViewModel != null)
        {
            this.mainViewModel.Dispose();
            this.mainViewModel = null;
        }
        ShellClient.FinalizeManager();
    }
}