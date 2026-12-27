using System.Windows;
using System.Windows.Interop;

namespace AirpodMaxEq;

public partial class App : Application
{
    private const string Id = "airpodmax-eq-win";
    private Mutex? _single;
    private EventWaitHandle? _show;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        _show = new EventWaitHandle(false, EventResetMode.AutoReset, Id + ".show");
        _single = new Mutex(true, Id + ".single", out bool first);
        if (!first)
        {
            // Already running: bring that window forward instead, unless Windows started this copy.
            if (!e.Args.Contains(StartWithWindows.TrayArgument)) _show.Set();
            Shutdown();
            return;
        }
        var window = new MainWindow();
        ThreadPool.RegisterWaitForSingleObject(_show, (_, _) => Dispatcher.BeginInvoke(window.Reveal), null, -1, false);
        if (e.Args.Contains(StartWithWindows.TrayArgument))
            new WindowInteropHelper(window).EnsureHandle(); // The hotkey needs a window, even a hidden one.
        else
            window.Show();
    }
}
