using System.IO;
using System.Windows;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using GameHub.Core;

namespace GameHub.App;

public partial class App : Application
{
    /// <summary>That of the project file, without the zeros at the end.</summary>
    public static string Version { get; } = typeof(App).Assembly.GetName().Version is { } v ? v.Build > 0 ? v.ToString(3) : v.ToString(2) : "";

    // With a data folder of its own, it runs beside the usual one.
    // Still the name from before it was called Desklean, so that a copy of then and one of now never write the same data at once.
    private static readonly string InstanceName = "DesktopGameHub.Instance" + (HubStore.OwnFolder is { } own ? "." + own.ToLowerInvariant().Replace('\\', '/') : "");
    private EventWaitHandle? _openSignal;
    private Hub _hub = null!;
    private Desk? _desk;
    private StageWindow? _stage;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        _openSignal = new EventWaitHandle(false, EventResetMode.AutoReset, InstanceName, out var first);
        if (!first)
        {
            // Opening the app again just opens the bar of the running one, ready to search.
            _openSignal.Set();
            Shutdown();
            return;
        }
        ThreadPool.RegisterWaitForSingleObject(_openSignal, (_, _) => Dispatcher.BeginInvoke(() => _desk?.Search()), null, -1, false);
        DispatcherUnhandledException += OnUnhandled;
        // WPF animates at 60 frames per second unless told otherwise.
        Timeline.DesiredFrameRateProperty.OverrideMetadata(typeof(Timeline), new FrameworkPropertyMetadata(Native.RefreshRate()));

        _hub = new Hub(new HubStore(HubStore.DefaultFolder));
        if (HubStore.OwnFolder is null) Hub.RenameStartup();
        Sounds.Follow(_hub);
        _hub.Launched += () => { Sounds.Play(Cue.Launch); CloseStage(); };
        _desk = new Desk(_hub);
        _desk.LibraryRequested += OpenStage;
        _desk.Start();
        if (_hub.Settings.WelcomePending) _desk.Welcome();
        await Task.WhenAll(_hub.RescanAsync(), _hub.RescanItemsAsync());
        _desk.TidySoon();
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
        _hub?.Notify(L.T("Algo falló. El detalle está en errors.log, en la carpeta de datos."));
    }

    private void OpenStage(string? gameId, bool settings)
    {
        if (_stage is not null)
        {
            if (settings) _stage.ShowSettings(); else if (gameId is null) _stage.Leave(); else _stage.Select(gameId);
            return;
        }
        _stage = new StageWindow(_hub, gameId);
        _stage.Closed += (_, _) =>
        {
            _stage = null;
            _desk?.Under(0);
            // The large backgrounds are gone now; hand their memory back while the hub is idle.
            _desk?.TidySoon();
        };
        // The bars go under the library before it shows, so it never appears behind their glass.
        _desk?.Under(new System.Windows.Interop.WindowInteropHelper(_stage).EnsureHandle());
        _stage.Present();
        if (settings) _stage.ShowSettings();
    }

    private void CloseStage() => _stage?.Dismiss();

    protected override void OnExit(ExitEventArgs e)
    {
        _hub?.Save();
        _hub?.SaveNotes();
        _desk?.Dispose();
        base.OnExit(e);
    }
}
