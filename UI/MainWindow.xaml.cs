using System;
using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Threading;
using BluetoothRadar.Core;
using BluetoothRadar.Services;
using Microsoft.Win32;

namespace BluetoothRadar.UI;

public partial class MainWindow : Window
{
    private readonly DataStore _store = new();
    private readonly BleScanner _ble = new();
    private readonly ClassicScanner _classic = new();
    private readonly ConcurrentQueue<AdvertisementInfo> _queue = new();
    private readonly DispatcherTimer _drain = new() { Interval = TimeSpan.FromMilliseconds(150) };
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromSeconds(1) };

    private DeviceRegistry _registry = null!;
    private ICollectionView _view = null!;
    private DeviceViewModel? _selected;
    private string _filter = "All";
    private string _search = "";
    private bool _scanning;
    private bool _syncingSelection;
    private int _tickCount;
    private FinderWindow? _finder;

    public MainWindow()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Closing += OnClosing;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        _store.Load();

        // Optional full company list: next to the exe, or in the data folder.
        int loaded = CompanyIds.LoadYaml(Path.Combine(AppContext.BaseDirectory, "company_identifiers.yaml"));
        if (loaded == 0) CompanyIds.LoadYaml(Path.Combine(_store.Root, "company_identifiers.yaml"));

        _registry = new DeviceRegistry(_store);
        _registry.LoadHistory(_store.LoadSnapshots());

        _view = CollectionViewSource.GetDefaultView(_registry.Devices);
        _view.Filter = o => o is DeviceViewModel d && Matches(d);
        _view.SortDescriptions.Add(new SortDescription(nameof(DeviceViewModel.SmoothedRssi), ListSortDirection.Descending));
        DeviceGrid.ItemsSource = _view;

        LocationBox.Text = _store.Settings.Location;
        LabelsCheck.IsChecked = _store.Settings.ShowAllLabels;
        Radar.ShowAllLabels = _store.Settings.ShowAllLabels;
        Radar.StaleSeconds = _store.Settings.RadarStaleSeconds;
        Radar.DeviceClicked += Select;

        _ble.Sighting += info => _queue.Enqueue(info);
        _classic.Sighting += info => _queue.Enqueue(info);
        _ble.Stopped += err => Dispatcher.InvokeAsync(() =>
        {
            if (_scanning && err.Length > 0)
            {
                StopScan();
                StatusText.Text = $"Scanner stopped ({err}). Check that Bluetooth is on, then click Start scan.";
            }
        });

        _drain.Tick += (_, _) => Drain();
        _tick.Tick += (_, _) => OnTick();
        _drain.Start();
        _tick.Start();

        var (ok, msg) = await BluetoothStatus.CheckAsync();
        if (ok)
        {
            StartScan();
        }
        else
        {
            UpdateScanButton();
            StatusText.Text = msg;
            MessageBox.Show(this, msg, "Bluetooth Radar", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        _drain.Stop();
        _tick.Stop();
        _ble.Dispose();
        _classic.Dispose();
        _store.Settings.Location = LocationBox.Text.Trim();
        _store.SaveSettings();
        _finder?.Close();
    }

    // ---------- Scanning ----------

    private void StartScan()
    {
        try
        {
            _ble.Start();
            _classic.Start();
            _scanning = true;
        }
        catch (Exception ex)
        {
            _scanning = false;
            StatusText.Text = "Could not start scanning: " + ex.Message;
        }
        UpdateScanButton();
    }

    private void StopScan()
    {
        _ble.Stop();
        _classic.Stop();
        _scanning = false;
        UpdateScanButton();
    }

    private void UpdateScanButton()
    {
        ScanButton.Content = _scanning ? "Pause scan" : "Start scan";
        StatusDot.Fill = new SolidColorBrush(_scanning ? Color.FromRgb(0x3F, 0xB9, 0x50) : Color.FromRgb(0x8B, 0x94, 0x9E));
    }

    private void ScanButton_Click(object sender, RoutedEventArgs e)
    {
        if (_scanning) StopScan();
        else StartScan();
    }

    private void Drain()
    {
        int n = 0;
        int min = _store.Settings.MinRssi;
        while (n < 5000 && _queue.TryDequeue(out var info))
        {
            n++;
            if (info.Rssi.HasValue && info.Rssi.Value < min) continue;
            _registry.Upsert(info);
        }
        Radar.Items = _registry.Active(_store.Settings.RadarStaleSeconds).Where(Matches).ToList();
        Radar.SelectedKey = _selected?.Key;
    }

    private void OnTick()
    {
        _tickCount++;
        _registry.Tick();
        if (_tickCount % 3 == 0) RefreshView();

        int stale = _store.Settings.RadarStaleSeconds;
        int active = _registry.Active(stale).Count();
        if (_scanning)
            StatusText.Text = $"Scanning BLE + Classic · {active} nearby · {_registry.Devices.Count} seen this session · Location: {LocationBox.Text.Trim()}";

        var trackers = _registry.PossibleTrackers(300).ToList();
        if (trackers.Count > 0)
        {
            AlertBanner.Visibility = Visibility.Visible;
            AlertBanner.Tag = trackers[0];
            AlertText.Text = TrackerDetector.Explain(trackers[0], _store.Settings)
                             + (trackers.Count > 1 ? $" (+{trackers.Count - 1} more)" : "");
        }
        else AlertBanner.Visibility = Visibility.Collapsed;

        UpdateDetails();
    }

    private void RefreshView()
    {
        _syncingSelection = true;
        try
        {
            _view.Refresh();
            if (_selected != null) DeviceGrid.SelectedItem = _selected;
        }
        finally { _syncingSelection = false; }
    }

    // ---------- Filtering and selection ----------

    private bool Matches(DeviceViewModel d)
    {
        bool cat = _filter switch
        {
            "Tagged" => d.Category == DeviceCategory.Tagged,
            "Unknown" => d.Category == DeviceCategory.Unknown,
            "Watching" => d.Category == DeviceCategory.Watching,
            "Trackers" => d.Category == DeviceCategory.PossibleTracker || d.TrackerType != null,
            _ => true,
        };
        if (!cat) return false;
        if (_search.Length == 0) return true;
        return Contains(d.DisplayName) || Contains(d.Maker) || Contains(d.Kind) || Contains(d.AddressText)
               || Contains(d.LocalName) || Contains(d.Tag?.Notes) || Contains(d.TrackerType);
    }

    private bool Contains(string? s) => s != null && s.Contains(_search, StringComparison.OrdinalIgnoreCase);

    private void Filter_Checked(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton rb && rb.Tag is string f)
        {
            _filter = f;
            if (_view != null) RefreshView();
        }
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        _search = SearchBox.Text.Trim();
        if (_view != null) RefreshView();
    }

    private void LabelsCheck_Click(object sender, RoutedEventArgs e)
    {
        Radar.ShowAllLabels = LabelsCheck.IsChecked == true;
        _store.Settings.ShowAllLabels = Radar.ShowAllLabels;
        _store.SaveSettings();
    }

    private void DeviceGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncingSelection) return;
        if (DeviceGrid.SelectedItem is DeviceViewModel d) Select(d);
    }

    private void Select(DeviceViewModel d)
    {
        _selected = d;
        Radar.SelectedKey = d.Key;
        DetailsPanel.DataContext = d;
        DetailsPanel.Visibility = Visibility.Visible;
        DetailsEmpty.Visibility = Visibility.Collapsed;
        if (!ReferenceEquals(DeviceGrid.SelectedItem, d))
        {
            _syncingSelection = true;
            DeviceGrid.SelectedItem = d;
            DeviceGrid.ScrollIntoView(d);
            _syncingSelection = false;
        }
        UpdateDetails();
    }

    private void UpdateDetails()
    {
        var d = _selected;
        if (d is null) return;
        MineButton.Content = d.Tag?.Trusted == true ? "Unmark as mine" : "Mark as mine";
        WatchButton.Content = d.Tag?.Watch == true ? "Stop watching" : "Add to watch list";

        var hist = d.History;
        double w = SparkCanvas.ActualWidth, h = SparkCanvas.ActualHeight;
        var pts = new PointCollection();
        if (hist.Count > 1 && w > 0 && h > 0)
        {
            var t0 = DateTime.UtcNow.AddMinutes(-5);
            foreach (var (t, rssi) in hist)
            {
                double x = Math.Clamp((t - t0).TotalSeconds / 300.0, 0, 1) * w;
                double y = h - Math.Clamp((rssi + 100) / 70.0, 0, 1) * h;
                pts.Add(new Point(x, y));
            }
        }
        Spark.Points = pts;
    }

    // ---------- Tagging ----------

    private DeviceTag CopyOrNewTag(DeviceViewModel d) => d.Tag is null
        ? new DeviceTag { Name = string.IsNullOrWhiteSpace(d.LocalName) ? d.DisplayName : d.LocalName! }
        : new DeviceTag
        {
            Key = d.Tag.Key, Name = d.Tag.Name, Notes = d.Tag.Notes, Trusted = d.Tag.Trusted, Watch = d.Tag.Watch,
            Fingerprint = d.Tag.Fingerprint, LastAddress = d.Tag.LastAddress, CreatedUtc = d.Tag.CreatedUtc,
        };

    private void EditTag_Click(object sender, RoutedEventArgs e)
    {
        if (_selected is null) return;
        var dlg = new TagWindow(_selected, CopyOrNewTag(_selected)) { Owner = this };
        if (dlg.ShowDialog() != true) return;
        _registry.SetTag(_selected, dlg.Removed ? null : dlg.Result);
        UpdateDetails();
    }

    private void Mine_Click(object sender, RoutedEventArgs e)
    {
        if (_selected is null) return;
        var tag = CopyOrNewTag(_selected);
        tag.Trusted = !tag.Trusted;
        _registry.SetTag(_selected, tag);
        UpdateDetails();
    }

    private void Watch_Click(object sender, RoutedEventArgs e)
    {
        if (_selected is null) return;
        var tag = CopyOrNewTag(_selected);
        tag.Watch = !tag.Watch;
        _registry.SetTag(_selected, tag);
        UpdateDetails();
    }

    private void AlertView_Click(object sender, RoutedEventArgs e)
    {
        if (AlertBanner.Tag is DeviceViewModel d) Select(d);
    }

    // ---------- Snapshots and export ----------

    private void Snapshot_Click(object sender, RoutedEventArgs e)
    {
        var location = LocationBox.Text.Trim();
        _store.Settings.Location = location;
        _store.SaveSettings();

        var devices = _registry.Active(_store.Settings.RadarStaleSeconds).Select(d => d.ToSnapshot()).ToList();
        var snap = new Snapshot { Location = location, Devices = devices };
        var path = _store.SaveSnapshot(snap);
        _registry.LoadHistory(_store.LoadSnapshots());
        _registry.Tick();
        MessageBox.Show(this, $"Saved {devices.Count} devices at \"{location}\".\n\n{path}", "Snapshot saved",
            MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void ExportCsv_Click(object sender, RoutedEventArgs e) => Export("csv");

    private void ExportJson_Click(object sender, RoutedEventArgs e) => Export("json");

    private void Export(string ext)
    {
        var dlg = new SaveFileDialog
        {
            InitialDirectory = _store.ExportDir,
            FileName = $"bluetooth-devices-{DateTime.Now:yyyyMMdd-HHmmss}.{ext}",
            Filter = ext == "csv" ? "CSV file (*.csv)|*.csv" : "JSON file (*.json)|*.json",
        };
        if (dlg.ShowDialog(this) != true) return;
        var devices = _registry.Devices.Select(d => d.ToSnapshot()).ToList();
        var content = ext == "csv"
            ? DataStore.ToCsv(devices)
            : DataStore.ToJson(new Snapshot { Location = LocationBox.Text.Trim(), Note = "Full session export", Devices = devices });
        File.WriteAllText(dlg.FileName, content);
        StatusText.Text = $"Exported {devices.Count} devices to {dlg.FileName}";
    }

    private void OpenFolder_Click(object sender, RoutedEventArgs e)
    {
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{_store.Root}\"") { UseShellExecute = true });
    }

    private void CopyDetails_Click(object sender, RoutedEventArgs e)
    {
        if (_selected is null) return;
        Clipboard.SetText(DataStore.ToJson(_selected.ToSnapshot()));
        StatusText.Text = "Device details copied to clipboard.";
    }

    private void LocationBox_LostFocus(object sender, RoutedEventArgs e)
    {
        _store.Settings.Location = LocationBox.Text.Trim();
        _store.SaveSettings();
    }

    // ---------- Finder ----------

    private void Finder_Click(object sender, RoutedEventArgs e)
    {
        if (_selected is null)
        {
            MessageBox.Show(this, "Select a device first, then open Finder mode.", "Finder mode",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        _finder?.Close();
        _finder = new FinderWindow(_registry, _selected.Key) { Owner = this };
        _finder.Closed += (_, _) => _finder = null;
        _finder.Show();
    }
}
