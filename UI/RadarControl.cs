using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using BluetoothRadar.Core;

namespace BluetoothRadar.UI;

/// <summary>
/// Radar display drawn directly with DrawingContext (no third-party graphics library).
/// Distance from center = estimated range (non-linear rings at 1, 3, 10, 20 m).
/// Dot size = smoothed signal strength. Angle = fixed per device (Bluetooth has no direction).
/// </summary>
public sealed class RadarControl : FrameworkElement
{
    private static readonly (double Meters, double Fraction)[] Rings = { (0, 0), (1, 0.26), (3, 0.53), (10, 0.79), (20, 1.0) };

    private readonly DispatcherTimer _anim = new() { Interval = TimeSpan.FromMilliseconds(33) };
    private readonly List<(DeviceViewModel Device, Point Center, double Radius)> _hits = new();
    private double _sweep;

    public IReadOnlyList<DeviceViewModel> Items { get; set; } = Array.Empty<DeviceViewModel>();
    public string? SelectedKey { get; set; }
    public bool ShowAllLabels { get; set; }
    public int StaleSeconds { get; set; } = 45;

    public event Action<DeviceViewModel>? DeviceClicked;

    private static readonly Brush Bg = Frozen(Color.FromRgb(0x0B, 0x1A, 0x1A));
    private static readonly Pen RingPen = FrozenPen(Color.FromRgb(0x1F, 0x3B, 0x3A), 1);
    private static readonly Pen AxisPen = FrozenPen(Color.FromRgb(0x1A, 0x33, 0x32), 1);
    private static readonly Brush RingText = Frozen(Color.FromRgb(0x7F, 0xA9, 0xA5));
    private static readonly Brush Accent = Frozen(Color.FromRgb(0x2D, 0xD4, 0xBF));
    private static readonly Brush LabelBg = Frozen(Color.FromArgb(0xD9, 0x0E, 0x11, 0x16));
    private static readonly Brush LabelFg = Frozen(Color.FromRgb(0xDC, 0xE3, 0xEA));
    private static readonly Brush LabelMuted = Frozen(Color.FromRgb(0x9A, 0xA4, 0xAF));
    private static readonly Pen DotEdge = FrozenPen(Color.FromRgb(0x0B, 0x1A, 0x1A), 2);
    private static readonly Pen SelectRing = FrozenPen(Color.FromArgb(0xB0, 0xFF, 0xFF, 0xFF), 3);
    private static readonly Typeface Face = new("Segoe UI");
    private static readonly Typeface FaceBold = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

    public RadarControl()
    {
        ClipToBounds = true;
        Focusable = false;
        Cursor = Cursors.Arrow;
        _anim.Tick += (_, _) =>
        {
            // Respect the Windows "Animation effects" setting.
            if (SystemParameters.ClientAreaAnimation) _sweep = (_sweep + 2.4) % 360;
            InvalidateVisual();
        };
        Loaded += (_, _) => _anim.Start();
        Unloaded += (_, _) => _anim.Stop();
    }

    public static Brush CategoryBrush(DeviceCategory c) => c switch
    {
        DeviceCategory.Tagged => Frozen(Color.FromRgb(0x3F, 0xB9, 0x50)),
        DeviceCategory.Watching => Frozen(Color.FromRgb(0xD2, 0x99, 0x22)),
        DeviceCategory.PossibleTracker => Frozen(Color.FromRgb(0xF8, 0x51, 0x49)),
        _ => Frozen(Color.FromRgb(0x8B, 0x94, 0x9E)),
    };

    public static double FractionFor(double meters)
    {
        for (int i = 1; i < Rings.Length; i++)
        {
            if (meters <= Rings[i].Meters)
            {
                var a = Rings[i - 1];
                var b = Rings[i];
                return a.Fraction + (meters - a.Meters) / (b.Meters - a.Meters) * (b.Fraction - a.Fraction);
            }
        }
        return 1.0;
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w < 50 || h < 50) return;
        var c = new Point(w / 2, h / 2);
        double R = Math.Min(w, h) / 2 - 12;
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;

        dc.DrawEllipse(Bg, FrozenPen(Color.FromRgb(0x1F, 0x3B, 0x3A), 1), c, R, R);

        // Sweep trail: several wedges with falling opacity.
        for (int i = 0; i < 8; i++)
        {
            double start = _sweep - (i + 1) * 6, end = _sweep - i * 6;
            byte alpha = (byte)(70 - i * 8);
            dc.DrawGeometry(Frozen(Color.FromArgb(alpha, 0x2D, 0xD4, 0xBF)), null, Wedge(c, R, start, end));
        }

        dc.DrawLine(AxisPen, new Point(c.X - R, c.Y), new Point(c.X + R, c.Y));
        dc.DrawLine(AxisPen, new Point(c.X, c.Y - R), new Point(c.X, c.Y + R));

        foreach (var (m, f) in Rings.Skip(1))
        {
            dc.DrawEllipse(null, RingPen, c, R * f, R * f);
            var t = Text($"{m} m", 11, RingText, Face, dpi);
            dc.DrawText(t, new Point(c.X + 5, c.Y - R * f + 2));
        }

        // Laptop at the center.
        dc.DrawRoundedRectangle(Accent, null, new Rect(c.X - 16, c.Y - 11, 32, 22), 4, 4);
        var dark = FrozenPen(Color.FromRgb(0x04, 0x21, 0x1D), 1.6);
        dc.DrawRectangle(null, dark, new Rect(c.X - 9, c.Y - 7, 18, 10));
        dc.DrawLine(dark, new Point(c.X - 11, c.Y + 6), new Point(c.X + 11, c.Y + 6));

        _hits.Clear();
        var items = Items.Where(x => x.SmoothedRssi.HasValue && x.DistanceM.HasValue).ToList();
        var strongest = items.OrderByDescending(x => x.SmoothedRssi).Take(8).Select(x => x.Key).ToHashSet();

        // Draw weaker (farther) first so near devices sit on top.
        foreach (var d in items.OrderBy(x => x.SmoothedRssi))
        {
            double frac = FractionFor(d.DistanceM!.Value);
            double ang = (d.Angle - 90) * Math.PI / 180;
            var p = new Point(c.X + R * frac * Math.Cos(ang), c.Y + R * frac * Math.Sin(ang));
            double size = Math.Clamp(10 + (d.SmoothedRssi!.Value + 95) * 0.6, 10, 40);
            double r = size / 2;

            double fade = Math.Clamp(1 - d.AgeSeconds / Math.Max(StaleSeconds, 1) * 0.7, 0.3, 1);
            dc.PushOpacity(fade);
            dc.DrawEllipse(CategoryBrush(d.Category), DotEdge, p, r, r);
            bool selected = d.Key == SelectedKey;
            if (selected) dc.DrawEllipse(null, SelectRing, p, r + 4, r + 4);

            bool label = ShowAllLabels || selected || strongest.Contains(d.Key)
                         || d.Category is DeviceCategory.Tagged or DeviceCategory.Watching or DeviceCategory.PossibleTracker;
            if (label)
            {
                var name = Text(Trim(d.DisplayName, 28), 12, LabelFg, FaceBold, dpi);
                var rssi = Text($" {d.SmoothedRssi:0}", 12, LabelMuted, Face, dpi);
                double lw = name.Width + rssi.Width + 10, lh = Math.Max(name.Height, 16) + 2;
                bool left = p.X > c.X + R * 0.35;
                double lx = left ? p.X - r - 6 - lw : p.X + r + 6;
                lx = Math.Clamp(lx, 2, w - lw - 2);
                double ly = p.Y - lh / 2;
                dc.DrawRoundedRectangle(LabelBg, null, new Rect(lx, ly, lw, lh), 4, 4);
                dc.DrawText(name, new Point(lx + 5, ly + 1));
                dc.DrawText(rssi, new Point(lx + 5 + name.Width, ly + 1));
            }
            dc.Pop();
            _hits.Add((d, p, r));
        }

        if (items.Count == 0)
        {
            var t = Text("Listening for Bluetooth devices…", 14, LabelMuted, Face, dpi);
            dc.DrawText(t, new Point(c.X - t.Width / 2, c.Y + 30));
        }
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        var pos = e.GetPosition(this);
        DeviceViewModel? best = null;
        double bestDist = double.MaxValue;
        foreach (var (d, p, r) in _hits)
        {
            double dist = (p - pos).Length;
            if (dist <= Math.Max(r + 6, 12) && dist < bestDist) { best = d; bestDist = dist; }
        }
        if (best != null) DeviceClicked?.Invoke(best);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var pos = e.GetPosition(this);
        Cursor = _hits.Any(hit => (hit.Center - pos).Length <= Math.Max(hit.Radius + 6, 12)) ? Cursors.Hand : Cursors.Arrow;
    }

    private static Geometry Wedge(Point c, double r, double startDeg, double endDeg)
    {
        Point At(double deg)
        {
            double a = (deg - 90) * Math.PI / 180;
            return new Point(c.X + r * Math.Cos(a), c.Y + r * Math.Sin(a));
        }
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(c, true, true);
            ctx.LineTo(At(startDeg), false, false);
            ctx.ArcTo(At(endDeg), new Size(r, r), 0, false, SweepDirection.Clockwise, false, false);
        }
        g.Freeze();
        return g;
    }

    private static FormattedText Text(string s, double size, Brush brush, Typeface face, double dpi) =>
        new(s, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, face, size, brush, dpi);

    private static string Trim(string s, int max) => s.Length <= max ? s : s[..(max - 1)] + "…";

    private static SolidColorBrush Frozen(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    private static Pen FrozenPen(Color c, double thickness)
    {
        var p = new Pen(Frozen(c), thickness);
        p.Freeze();
        return p;
    }
}
