using System.IO;
using System.Windows;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using GameHub.Core;

namespace GameHub.App;

public partial class App : Application
{
    private const string InstanceName = "DesktopGameHub.Instance";
    private EventWaitHandle? _openSignal;
    private Hub _hub = null!;
    private StripWindow? _strip;
    private StageWindow? _stage;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        _openSignal = new EventWaitHandle(false, EventResetMode.AutoReset, InstanceName, out var first);
        if (!first)
        {
            // Opening the app again just brings up the library of the running one.
            _openSignal.Set();
            Shutdown();
            return;
        }
        ThreadPool.RegisterWaitForSingleObject(_openSignal, (_, _) => Dispatcher.BeginInvoke(() => OpenStage()), null, -1, false);
        DispatcherUnhandledException += OnUnhandled;
        // WPF animates at 60 frames per second unless told otherwise.
        Timeline.DesiredFrameRateProperty.OverrideMetadata(typeof(Timeline), new FrameworkPropertyMetadata(Native.RefreshRate()));

        _hub = new Hub(new HubStore(HubStore.DefaultFolder));
        _hub.Launched += CloseStage;
        _strip = new StripWindow(_hub);
        _strip.OpenRequested += OpenStage;
        _strip.Prepare();
        await _hub.RescanAsync();
        if (!e.Args.Contains("--background") && !_hub.Settings.StripVisible) OpenStage();
    }

    private void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(HubStore.DefaultFolder);
            File.AppendAllText(Path.Combine(HubStore.DefaultFolder, "errors.log"), $"{DateTime.Now:s} {e.Exception}\n\n");
        }
        catch (IOException) { }
        e.Handled = true;
        _hub?.Notify("Algo falló. El detalle está en errors.log, en la carpeta de datos.");
    }

    private void OpenStage(string? gameId = null)
    {
        if (_stage is not null)
        {
            if (gameId is null) _stage.Dismiss(); else _stage.Select(gameId);
            return;
        }
        _stage = new StageWindow(_hub, gameId);
        _stage.Closed += (_, _) =>
        {
            _stage = null;
            // The large backgrounds are gone now; hand their memory back while the hub is idle.
            Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () => GC.Collect(2, GCCollectionMode.Aggressive, true, true));
        };
        _stage.Present();
    }

    private void CloseStage() => _stage?.Dismiss();

    protected override void OnExit(ExitEventArgs e)
    {
        _hub?.Save();
        base.OnExit(e);
    }
}
