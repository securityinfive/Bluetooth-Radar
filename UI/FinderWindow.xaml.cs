using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using BluetoothRadar.Core;

namespace BluetoothRadar.UI;

/// <summary>
/// Hot/cold finder for one device. Walk around with the laptop: the number rises and
/// the beeps speed up as you get closer. Bluetooth gives strength, not direction.
/// </summary>
public partial class FinderWindow : Window
{
    private readonly DeviceRegistry _registry;
    private readonly string _key;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(200) };
    private readonly CancellationTokenSource _cts = new();
    private double _rssiForSound = -200; // -200 = no signal
    private volatile bool _soundOn = true;

    public FinderWindow(DeviceRegistry registry, string key)
    {
        InitializeComponent();
        _registry = registry;
        _key = key;
        _timer.Tick += (_, _) => UpdateView();
        SoundCheck.Click += (_, _) => _soundOn = SoundCheck.IsChecked == true;
        Loaded += (_, _) =>
        {
            _timer.Start();
            UpdateView();
            Task.Run(() => BeepLoop(_cts.Token));
        };
        Closed += (_, _) => { _timer.Stop(); _cts.Cancel(); };
    }

    private void UpdateView()
    {
        var d = _registry.Get(_key);
        if (d is null) { NameText.Text = "Device not found"; return; }

        NameText.Text = d.DisplayName;
        SubText.Text = $"{d.Kind} · {d.Maker} · {d.AddressText}";

        bool fresh = d.AgeSeconds < 6 && d.SmoothedRssi.HasValue;
        if (!fresh)
        {
            BigRssi.Text = "--";
            HintText.Text = "No signal";
            HintText.Foreground = Brushes.Gray;
            DistText.Text = $"Last heard {d.AgeText}. Move around or check that the device is on and not in its case.";
            MeterFill.Width = 0;
            Volatile.Write(ref _rssiForSound, -200);
            return;
        }

        double rssi = d.SmoothedRssi!.Value;
        BigRssi.Text = rssi.ToString("0");
        DistText.Text = $"About {d.DistanceText} away · {d.TrendText}";

        (string hint, Color color) = rssi switch
        {
            >= -50 => ("Very close", Color.FromRgb(0x3F, 0xB9, 0x50)),
            >= -62 => ("Close", Color.FromRgb(0x2D, 0xD4, 0xBF)),
            >= -75 => ("Warmer", Color.FromRgb(0xD2, 0x99, 0x22)),
            _ => ("Far", Color.FromRgb(0xF8, 0x51, 0x49)),
        };
        HintText.Text = hint;
        HintText.Foreground = new SolidColorBrush(color);
        MeterFill.Background = new SolidColorBrush(color);
        double frac = Math.Clamp((rssi + 100) / 65.0, 0, 1);
        MeterFill.Width = Math.Max(0, MeterHost.ActualWidth * frac);
        Volatile.Write(ref _rssiForSound, rssi);
    }

    private async Task BeepLoop(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            double rssi = Volatile.Read(ref _rssiForSound);
            if (!_soundOn || rssi <= -150)
            {
                await Delay(300, ct);
                continue;
            }
            double frac = Math.Clamp((rssi + 100) / 65.0, 0, 1);
            int freq = (int)(500 + frac * 1100);
            int gap = (int)(1400 - frac * 1250); // 1400 ms far, 150 ms very close
            try { Console.Beep(freq, 60); } catch { }
            await Delay(gap, ct);
        }
    }

    private static async Task Delay(int ms, CancellationToken ct)
    {
        try { await Task.Delay(ms, ct); } catch (TaskCanceledException) { }
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
