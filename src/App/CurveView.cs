using System.Globalization;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Input;
using System.Windows.Media;
using AirpodMaxEq.Core;

namespace AirpodMaxEq;

/// <summary>The sound curve. Beads sit on the line; dragging one bends the line through the pointer.</summary>
public sealed class CurveView : FrameworkElement
{
    private const double Left = 60, Right = 28, Top = 34, Bottom = 34, Range = 14;
    private static readonly Brush Ink = Freeze(new SolidColorBrush(Color.FromRgb(0xEC, 0xE6, 0xDA)));
    private static readonly Brush Muted = Freeze(new SolidColorBrush(Color.FromRgb(0x8B, 0x90, 0x99)));
    private static readonly Brush Back = Freeze(new SolidColorBrush(Color.FromRgb(0x0F, 0x11, 0x15)));
    private static readonly Pen Hair = Freeze(new Pen(new SolidColorBrush(Color.FromRgb(0x1D, 0x21, 0x27)), 1));
    private static readonly Pen Zero = Freeze(new Pen(new SolidColorBrush(Color.FromRgb(0x30, 0x35, 0x3D)), 1));
    private static readonly Pen Line = Freeze(new Pen(Ink, 2.25) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round });
    private static readonly Pen Result = Freeze(new Pen(Muted, 1.25) { DashStyle = new DashStyle([3, 4], 0), LineJoin = PenLineJoin.Round });
    private static readonly Typeface Face = new("Segoe UI Variable Text, Segoe UI");

    private Profile _profile = new();
    private double[] _shown = new double[Profile.Frequencies.Length], _from = new double[Profile.Frequencies.Length];
    private long _start;
    private bool _animating, _dragging;
    private int _hover = -1;

    public CurveView()
    {
        Focusable = true;
        FocusVisualStyle = null; // Focus is drawn on the selected bead instead.
        Unloaded += (_, _) => StopAnimation();
    }

    public event Action<Profile>? Edited;
    public event Action? SelectionChanged;
    public int Selected { get; private set; } = -1;
    public bool Dimmed { get; set; }

    public void Show(Profile profile, bool animate)
    {
        bool moved = !profile.Gains.SequenceEqual(_profile.Gains);
        _profile = profile;
        if (animate && moved && SystemParameters.ClientAreaAnimation)
        {
            // Start from what is on screen now, so quick preset changes never jump.
            _from = [.. _shown];
            _start = Environment.TickCount64;
            if (!_animating) { _animating = true; CompositionTarget.Rendering += Step; }
        }
        else if (moved || !_animating)
        {
            StopAnimation();
            _shown = [.. profile.Gains];
        }
        InvalidateVisual();
    }

    private void Step(object? sender, EventArgs e)
    {
        double t = Math.Min(1, (Environment.TickCount64 - _start) / 220.0), eased = 1 - Math.Pow(1 - t, 3);
        for (int i = 0; i < _shown.Length; i++) _shown[i] = _from[i] + (_profile.Gains[i] - _from[i]) * eased;
        if (t >= 1) StopAnimation();
        InvalidateVisual();
    }

    private void StopAnimation()
    {
        if (_animating) CompositionTarget.Rendering -= Step;
        _animating = false;
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new FrameworkElementAutomationPeer(this);

    private double X(double hz) => Left + (ActualWidth - Left - Right) * Math.Log(hz / 20) / Math.Log(1000);
    private double Y(double db) => Top + (ActualHeight - Top - Bottom) * (Range - db) / (2 * Range);
    private double Db(double y) => Range - (y - Top) * 2 * Range / (ActualHeight - Top - Bottom);

    private Filter[] ShownFilters() =>
        [.. Profile.Frequencies.Select((f, i) => new Filter(FilterKind.Peak, f, _shown[i], _profile.Qs[i]))];

    private Point Bead(int i, Filter[] filters) =>
        new(X(Profile.Frequencies[i]), Y(Math.Clamp(Profile.Sum(filters, Profile.Frequencies[i]), -Range, Range)));

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize)); // Makes the whole area clickable.
        foreach (int db in new[] { 12, 6, 0, -6, -12 })
        {
            double y = Math.Round(Y(db)) + 0.5;
            dc.DrawLine(db == 0 ? Zero : Hair, new Point(Left, y), new Point(ActualWidth - Right, y));
            var label = Text(db > 0 ? $"+{db}" : db < 0 ? $"−{-db}" : "0", Muted);
            dc.DrawText(label, new Point(Left - 10 - label.Width, y - label.Height / 2));
        }

        var filters = ShownFilters();
        dc.PushOpacity(Dimmed ? 0.35 : 1);

        bool extras = _profile.Correction || _profile.LowVolume > 0;
        if (extras)
        {
            var user = _profile.UserFilters.ToHashSet();
            var all = _profile.AllFilters.Where(f => !user.Contains(f)).Concat(filters).ToArray();
            dc.DrawGeometry(null, Result, Curve(all, false));
        }

        var fill = new LinearGradientBrush(Color.FromArgb(0x2E, 0xEC, 0xE6, 0xDA), Color.FromArgb(0, 0xEC, 0xE6, 0xDA), 90);
        dc.DrawGeometry(fill, null, Curve(filters, true));
        dc.DrawGeometry(null, Line, Curve(filters, false));

        for (int i = 0; i < _shown.Length; i++)
        {
            var c = Bead(i, filters);
            bool active = i == Selected && (IsKeyboardFocused || _dragging), hot = i == _hover || active;
            if (active) dc.DrawEllipse(null, Result, c, 13, 13);
            dc.DrawEllipse(hot ? Ink : Back, Line, c, hot ? 7 : 5.5, hot ? 7 : 5.5);
            var label = Text(Label(Profile.Frequencies[i]), hot ? Ink : Muted);
            dc.DrawText(label, new Point(c.X - label.Width / 2, ActualHeight - label.Height - 4));
        }
        dc.Pop();
    }

    private StreamGeometry Curve(Filter[] filters, bool closed)
    {
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            Point At(double hz) => new(X(hz), Y(Math.Clamp(Profile.Sum(filters, hz), -Range, Range)));
            var points = Dsp.Grid.Select(At).ToList();
            ctx.BeginFigure(points[0], closed, closed);
            ctx.PolyLineTo(points.Skip(1).ToList(), true, true);
            if (closed)
            {
                ctx.LineTo(new Point(points[^1].X, ActualHeight - Bottom), false, false);
                ctx.LineTo(new Point(points[0].X, ActualHeight - Bottom), false, false);
            }
        }
        g.Freeze();
        return g;
    }

    private FormattedText Text(string s, Brush brush) =>
        new(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Face, 11.5, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);

    public static string Label(double hz) => hz >= 1000 ? $"{hz / 1000:0.##}k" : $"{hz:0}";

    private int Hit(Point p)
    {
        var filters = ShownFilters();
        int best = Enumerable.Range(0, _shown.Length).MinBy(i => (Bead(i, filters) - p).Length);
        return (Bead(best, filters) - p).Length <= 24 ? best : -1;
    }

    public void Select(int i)
    {
        Selected = i;
        SelectionChanged?.Invoke();
        InvalidateVisual();
    }

    private void SetGain(int i, double gain)
    {
        double[] gains = [.. _profile.Gains];
        gains[i] = Math.Round(Math.Clamp(gain, -Profile.MaxGain, Profile.MaxGain), 1);
        Edited?.Invoke(_profile with { Gains = gains });
    }

    private void SetQ(int i, double q)
    {
        double[] qs = [.. _profile.Qs];
        qs[i] = Math.Round(Math.Clamp(q, 0.3, 6), 2);
        Edited?.Invoke(_profile with { Qs = qs });
    }

    private void Reset(int i)
    {
        double[] gains = [.. _profile.Gains], qs = [.. _profile.Qs];
        (gains[i], qs[i]) = (0, Profile.DefaultQ);
        Edited?.Invoke(_profile with { Gains = gains, Qs = qs });
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        Focus();
        int i = Hit(e.GetPosition(this));
        Select(i);
        if (i < 0) return;
        if (e.ClickCount == 2) { Reset(i); return; }
        _dragging = CaptureMouse();
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var p = e.GetPosition(this);
        if (_dragging)
        {
            // Move the bead by whatever is still missing between the line and the pointer.
            double now = Profile.Sum(_profile.UserFilters, Profile.Frequencies[Selected]);
            SetGain(Selected, _profile.Gains[Selected] + Db(p.Y) - now);
            return;
        }
        int hit = Hit(p);
        if (hit == _hover) return;
        _hover = hit;
        Cursor = hit >= 0 ? Cursors.SizeNS : null;
        InvalidateVisual();
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) => ReleaseMouseCapture();
    protected override void OnLostMouseCapture(MouseEventArgs e) { _dragging = false; InvalidateVisual(); }
    protected override void OnMouseLeave(MouseEventArgs e) { _hover = -1; InvalidateVisual(); }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        int i = Hit(e.GetPosition(this));
        if (i < 0) return;
        Select(i);
        SetQ(i, _profile.Qs[i] * (e.Delta > 0 ? 1.12 : 1 / 1.12));
        e.Handled = true;
    }

    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        if (Selected < 0 && Mouse.LeftButton == MouseButtonState.Released) Select(0);
        InvalidateVisual();
    }

    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e) => InvalidateVisual();

    protected override void OnKeyDown(KeyEventArgs e)
    {
        int i = Math.Max(0, Selected);
        double step = Keyboard.Modifiers == ModifierKeys.Shift ? 0.1 : 0.5;
        switch (e.Key)
        {
            case Key.Left: Select(Math.Max(0, i - 1)); break;
            case Key.Right: Select(Math.Min(_shown.Length - 1, i + 1)); break;
            case Key.Up: Select(i); SetGain(i, _profile.Gains[i] + step); break;
            case Key.Down: Select(i); SetGain(i, _profile.Gains[i] - step); break;
            case Key.PageUp: Select(i); SetQ(i, _profile.Qs[i] * 1.12); break;
            case Key.PageDown: Select(i); SetQ(i, _profile.Qs[i] / 1.12); break;
            case Key.Delete: Select(i); Reset(i); break;
            default: return;
        }
        e.Handled = true;
    }

    private static T Freeze<T>(T f) where T : Freezable { f.Freeze(); return f; }
}
