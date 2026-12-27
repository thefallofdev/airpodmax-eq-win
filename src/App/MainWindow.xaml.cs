using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using AirpodMaxEq.Core;
using Forms = System.Windows.Forms;

namespace AirpodMaxEq;

public partial class MainWindow : Window
{
    private const string EnginePage = "https://sourceforge.net/projects/equalizerapo/";
    private const string HotkeyText = "Ctrl + Alt + E";
    private static readonly string SettingsPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "airpodmax-eq-win", "settings.json");

    private readonly DispatcherTimer _write = new() { Interval = TimeSpan.FromMilliseconds(40) };
    private readonly DispatcherTimer _save = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private readonly DispatcherTimer _poll = new() { Interval = TimeSpan.FromSeconds(2) };
    private readonly Forms.NotifyIcon _tray;
    private readonly Forms.ToolStripMenuItem _trayPower;
    private Settings _settings = Settings.Load(SettingsPath);
    private Headset? _headset;
    private string? _error;
    private bool _comparing, _updating, _quitting;

    public MainWindow()
    {
        InitializeComponent();

        _write.Tick += (_, _) => { _write.Stop(); WriteEngine(); };
        _save.Tick += (_, _) => { _save.Stop(); SaveSettings(); };
        _poll.Tick += (_, _) => RefreshHeadset();
        Curve.Edited += p => Change(_settings with { Profile = p }, animate: false);
        Curve.SelectionChanged += ShowReadout;

        _trayPower = new Forms.ToolStripMenuItem("EQ on", null, (_, _) => SetPower(!_settings.Enabled));
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Open", null, (_, _) => Reveal());
        menu.Items.Add(_trayPower);
        var startup = new Forms.ToolStripMenuItem("Start with Windows");
        startup.Click += (_, _) => SetStartup(!startup.Checked);
        menu.Items.Add(startup);
        menu.Opening += (_, _) => startup.Checked = StartWithWindows.Enabled; // It can also be changed in Windows.
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Quit (sound settings stay active)", null, (_, _) => Quit());
        using var icon = Application.GetResourceStream(new Uri("icon.ico", UriKind.Relative)).Stream;
        _tray = new Forms.NotifyIcon { Icon = new System.Drawing.Icon(icon), Text = "airpodmax-eq-win", ContextMenuStrip = menu, Visible = true };
        _tray.MouseClick += (_, e) => { if (e.Button == Forms.MouseButtons.Left) Reveal(); };

        BuildPresets();
        RefreshHeadset();
        ShowAll(animate: false);
        WriteEngine();
        _poll.Start();
    }

    // ---- Changing and showing state ----

    private void Change(Settings next, bool animate)
    {
        _settings = next;
        _comparing = false;
        ShowAll(animate);
        _write.Start(); // Not restarted on every move, so dragging is heard as it happens.
        _save.Stop();
        _save.Start();
    }

    private void ShowAll(bool animate)
    {
        _updating = true;
        var p = _settings.Profile;
        Power.IsChecked = _trayPower.Checked = _settings.Enabled;
        Correction.IsChecked = p.Correction;
        Crossfeed.IsChecked = p.Crossfeed;
        LowVolume.Value = Math.Round(p.LowVolume * 100);
        Balance.Value = Math.Round(p.Balance * 100);
        LowVolumeValue.Text = p.LowVolume == 0 ? "Off" : $"{p.LowVolume * 100:0}%";
        int balance = (int)Math.Round(p.Balance * 100);
        BalanceValue.Text = balance == 0 ? "Centre" : balance < 0 ? $"Left {-balance}" : $"Right {balance}";
        Compare.IsChecked = _comparing;
        Compare.IsEnabled = _settings.Enabled;
        Compare.Content = _comparing ? "Hearing original" : "Compare";
        string legend = p.Correction || p.LowVolume > 0 ? "Dashed line includes your tools" : "";
        string headroom = p.Preamp == 0 ? "" : $"Headroom −{-p.Preamp:0.0} dB";
        Headroom.Text = string.Join("   ·   ", new[] { legend, headroom }.Where(t => t != ""));
        Curve.Dimmed = !_settings.Enabled || _comparing;
        Curve.Show(p, animate);
        foreach (var b in Presets.Children.OfType<RadioButton>())
            b.IsChecked = b.Tag is Preset preset && IsCurrent(preset);
        ShowReadout();
        _updating = false;
    }

    private bool IsCurrent(Preset preset) =>
        preset.Gains.SequenceEqual(_settings.Profile.Gains) && Widths(preset).SequenceEqual(_settings.Profile.Qs);

    private static double[] Widths(Preset preset) => preset.Qs is null ? new Profile().Qs : [.. preset.Qs];

    private void ShowReadout()
    {
        int i = Curve.Selected;
        var p = _settings.Profile;
        string gain = i < 0 ? "" : $"{p.Gains[i]:+0.0;−0.0;0.0} dB";
        Readout.Text = i < 0
            ? "Drag a point to shape the sound. Scroll on it to change its width."
            : $"{Frequency(Profile.Frequencies[i])}   {gain}   Width {1 / p.Qs[i]:0.0}";
        if (i >= 0) AutomationProperties.SetItemStatus(Curve, Readout.Text);
    }

    private static string Frequency(double hz) => hz >= 1000 ? $"{hz / 1000:0.##} kHz" : $"{hz:0} Hz";

    private void BuildPresets()
    {
        Presets.Children.Clear();
        foreach (var preset in Profile.BuiltIn.Concat(_settings.Saved))
        {
            var button = new RadioButton { Content = preset.Name, Tag = preset, GroupName = "presets" };
            button.Checked += (_, _) =>
            {
                if (_updating) return;
                Change(_settings with
                {
                    Enabled = true,
                    Profile = _settings.Profile with { Gains = [.. preset.Gains], Qs = Widths(preset) },
                }, animate: true);
            };
            if (!Profile.BuiltIn.Contains(preset))
            {
                var delete = new MenuItem { Header = $"Delete “{preset.Name}”" };
                delete.Click += (_, _) =>
                {
                    Change(_settings with { Saved = [.. _settings.Saved.Where(s => s != preset)] }, animate: false);
                    BuildPresets();
                    ShowAll(animate: false);
                };
                button.ContextMenu = new ContextMenu { Items = { delete } };
                button.ToolTip = "Right-click to delete";
            }
            Presets.Children.Add(button);
        }
        var add = new Button { Content = "+ Save", Foreground = (Brush)FindResource("Muted") };
        add.Click += (_, _) => OpenSave();
        Presets.Children.Add(add);
    }

    private void SetPower(bool on) => Change(_settings with { Enabled = on }, animate: false);

    private void ToggleCompare()
    {
        if (!_settings.Enabled) return;
        _comparing = !_comparing;
        ShowAll(animate: false);
        WriteEngine();
    }

    // ---- Engine, headphones and settings file ----

    private void WriteEngine()
    {
        if (_headset?.ConfigFolder is not { } folder) return;
        try
        {
            EngineConfig.Write(folder, _settings.Profile, !_settings.Enabled ? Mode.Off : _comparing ? Mode.MatchedBypass : Mode.On);
            SetError(null);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            SetError("Your change could not be sent to Equalizer APO. " + e.Message);
        }
    }

    private void SaveSettings()
    {
        try { _settings.Save(SettingsPath); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            SetError("Your settings could not be saved. " + e.Message);
        }
    }

    private void SetError(string? error)
    {
        if (_error == error) return;
        _error = error;
        ShowHeadset();
    }

    private void RefreshHeadset()
    {
        var now = Headset.Read();
        if (now == _headset) return;
        bool engineAppeared = _headset is { ConfigFolder: null } && now.ConfigFolder is not null;
        _headset = now;
        ShowHeadset();
        if (engineAppeared) WriteEngine();
    }

    private void ShowHeadset()
    {
        if (_headset is not { } h) return;
        bool ready = h.State == HeadsetState.Ready;
        Dot.Fill = (Brush)FindResource(ready ? "Good" : h.State == HeadsetState.NotConnected ? "Track" : "Warn");
        Status.Text = h.State == HeadsetState.NotConnected ? "Not connected" : h.Detail;
        (string text, string button) = h.State switch
        {
            _ when _error is not null => (_error, "Try again"),
            HeadsetState.EngineMissing => ("One free install is needed first. Equalizer APO is what applies your curve to every app.", "Get Equalizer APO"),
            HeadsetState.EngineNotEnabled => ("Equalizer APO is installed but not switched on for these headphones. Tick them in its device list.", "Open device list"),
            _ => ("", ""),
        };
        Notice.Visibility = text == "" ? Visibility.Collapsed : Visibility.Visible;
        (NoticeText.Text, NoticeButton.Content) = (text, button);
    }

    private void Notice_Click(object sender, RoutedEventArgs e)
    {
        if (_error is not null) { SetError(null); SaveSettings(); WriteEngine(); return; }
        string target = _headset is { State: HeadsetState.EngineNotEnabled, InstallFolder: { } folder }
            ? Path.Combine(folder, "DeviceSelector.exe") : EnginePage;
        try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); }
        catch (Win32Exception) { /* The user said no to the Windows prompt. */ }
    }

    // ---- Controls ----

    // These listen for the state changing, not for clicks: assistive tools switch controls without clicking.
    private void Power_Changed(object sender, RoutedEventArgs e) { if (!_updating) SetPower(Power.IsChecked == true); }
    private void Compare_Changed(object sender, RoutedEventArgs e) { if (!_updating) ToggleCompare(); }

    private void Tool_Changed(object sender, RoutedEventArgs e)
    {
        if (_updating) return;
        Change(_settings with
        {
            Profile = _settings.Profile with { Correction = Correction.IsChecked == true, Crossfeed = Crossfeed.IsChecked == true },
        }, animate: false);
    }

    private void Slider_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_updating || !IsInitialized) return;
        double balance = Math.Abs(Balance.Value) < 3 && Mouse.LeftButton == MouseButtonState.Pressed ? 0 : Math.Round(Balance.Value);
        Change(_settings with
        {
            Profile = _settings.Profile with { LowVolume = Math.Round(LowVolume.Value) / 100, Balance = balance / 100 },
        }, animate: false);
    }

    private void Balance_Reset(object sender, MouseButtonEventArgs e) => Balance.Value = 0;

    private void OpenSave()
    {
        SavePanel.Visibility = Visibility.Visible;
        SaveName.Text = "";
        SaveHint.Text = "Saves the curve. Tools below it stay as they are.";
        SaveName.Focus();
    }

    private void CloseSave() => SavePanel.Visibility = Visibility.Collapsed;
    private void SaveCancel_Click(object sender, RoutedEventArgs e) => CloseSave();
    private void SaveConfirm_Click(object sender, RoutedEventArgs e) => ConfirmSave();

    private void SaveName_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) ConfirmSave();
        else if (e.Key == Key.Escape) CloseSave();
    }

    private void ConfirmSave()
    {
        string name = SaveName.Text.Trim();
        if (name == "") { SaveHint.Text = "Give it a name first."; return; }
        if (Profile.BuiltIn.Concat(_settings.Saved).Any(p => p.Name.Equals(name, StringComparison.CurrentCultureIgnoreCase)))
        {
            SaveHint.Text = "That name is already used. Pick another.";
            return;
        }
        var preset = new Preset(name, [.. _settings.Profile.Gains], [.. _settings.Profile.Qs]);
        _settings = _settings with { Saved = [.. _settings.Saved, preset] };
        BuildPresets();
        CloseSave();
        Change(_settings, animate: false);
    }

    // ---- Window, tray and hotkey ----

    public void Reveal()
    {
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }

    private void Minimise_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_quitting) { e.Cancel = true; Hide(); }
        base.OnClosing(e);
    }

    private void SetStartup(bool on)
    {
        try { StartWithWindows.Enabled = on; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            SetError("Starting with Windows could not be changed. " + e.Message);
            Reveal();
        }
    }

    private void Quit()
    {
        _quitting = true;
        // Never leave the headphones stuck on the comparison sound.
        _comparing = false;
        WriteEngine();
        SaveSettings();
        _tray.Dispose();
        Application.Current.Shutdown();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var handle = new WindowInteropHelper(this).Handle;
        int round = 2, dark = 1;
        DwmSetWindowAttribute(handle, 33, ref round, 4);
        DwmSetWindowAttribute(handle, 20, ref dark, 4);
        HwndSource.FromHwnd(handle)!.AddHook(Hook);
        bool hotkey = RegisterHotKey(handle, 1, 0x4003 /* Ctrl + Alt, no repeat */, (uint)KeyInterop.VirtualKeyFromKey(Key.E));
        Compare.ToolTip = "Hear the original sound at the same loudness, so louder doesn't simply seem better."
            + (hotkey ? $" Works anywhere with {HotkeyText}." : $" The {HotkeyText} shortcut is being used by another app.");
        Application.Current.SessionEnding += (_, _) => Quit();
    }

    private IntPtr Hook(IntPtr hwnd, int message, IntPtr w, IntPtr l, ref bool handled)
    {
        if (message == 0x0312) { ToggleCompare(); handled = true; }
        return IntPtr.Zero;
    }

    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
    [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);
}
