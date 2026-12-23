using System.Windows;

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
            _show.Set(); // Already running: bring that window forward instead.
            Shutdown();
            return;
        }
        var window = new MainWindow();
        ThreadPool.RegisterWaitForSingleObject(_show, (_, _) => Dispatcher.BeginInvoke(window.Reveal), null, -1, false);
        window.Show();
    }
}
