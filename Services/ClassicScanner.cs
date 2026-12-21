using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using BluetoothRadar.Core;
using Windows.Devices.Enumeration;

namespace BluetoothRadar.Services;

/// <summary>
/// Classic Bluetooth (BR/EDR) discovery through the Windows device-enumeration API.
/// Windows runs an inquiry when the watcher starts, so the watcher restarts every 30 s
/// to refresh results. Signal strength is often missing for Classic devices.
/// Paired devices show up from the Windows cache even when out of range, so a device
/// is only reported when it has a signal reading or is connected.
/// </summary>
public sealed class ClassicScanner : IDisposable
{
    // Protocol GUID for Bluetooth Classic association endpoints.
    private const string Aqs = "System.Devices.Aep.ProtocolId:=\"{e0cbf06c-cd8b-4647-bb8a-263b43f0f974}\"";

    private static readonly string[] Props =
    {
        "System.Devices.Aep.DeviceAddress",
        "System.Devices.Aep.IsConnected",
        "System.Devices.Aep.IsPaired",
        "System.Devices.Aep.SignalStrength",
    };

    private readonly ConcurrentDictionary<string, (ulong Address, string? Name, bool? Paired, bool? Connected, short? Rssi)> _known = new();
    private readonly object _gate = new();
    private DeviceWatcher? _watcher;
    private Timer? _restartTimer;
    private bool _running;

    public event Action<AdvertisementInfo>? Sighting;

    public void Start()
    {
        lock (_gate)
        {
            if (_running) return;
            _running = true;
            StartWatcher();
            _restartTimer = new Timer(_ => Restart(), null, TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(30));
        }
    }

    public void Stop()
    {
        lock (_gate)
        {
            _running = false;
            _restartTimer?.Dispose();
            _restartTimer = null;
            StopWatcher();
        }
    }

    private void Restart()
    {
        lock (_gate)
        {
            if (!_running) return;
            StopWatcher();
            StartWatcher();
        }
    }

    private void StartWatcher()
    {
        try
        {
            var w = DeviceInformation.CreateWatcher(Aqs, Props, DeviceInformationKind.AssociationEndpoint);
            w.Added += (s, info) => Report(info.Id, info.Name, info.Properties);
            w.Updated += (s, update) => Report(update.Id, null, update.Properties);
            w.Start();
            _watcher = w;
        }
        catch (Exception)
        {
            _watcher = null;
        }
    }

    private void StopWatcher()
    {
        var w = _watcher;
        _watcher = null;
        if (w is null) return;
        try
        {
            if (w.Status is DeviceWatcherStatus.Started or DeviceWatcherStatus.EnumerationCompleted) w.Stop();
        }
        catch (Exception) { }
    }

    private void Report(string id, string? name, IReadOnlyDictionary<string, object> props)
    {
        try
        {
            _known.TryGetValue(id, out var cur);

            if (props.TryGetValue("System.Devices.Aep.DeviceAddress", out var addrObj) && addrObj is string addrStr)
                cur.Address = ParseAddress(addrStr);
            if (!string.IsNullOrWhiteSpace(name)) cur.Name = name;
            if (props.TryGetValue("System.Devices.Aep.IsPaired", out var p) && p is bool paired) cur.Paired = paired;
            if (props.TryGetValue("System.Devices.Aep.IsConnected", out var c) && c is bool connected) cur.Connected = connected;
            if (props.TryGetValue("System.Devices.Aep.SignalStrength", out var r))
                cur.Rssi = r is null ? null : Convert.ToInt16(r, CultureInfo.InvariantCulture);

            _known[id] = cur;
            if (cur.Address == 0) return;
            if (cur.Rssi is null && cur.Connected != true) return; // cached entry, not proof the device is nearby

            Sighting?.Invoke(new AdvertisementInfo
            {
                Address = cur.Address,
                AddressKind = AddressKind.Public,
                Transport = Transport.Classic,
                Rssi = cur.Rssi,
                LocalName = cur.Name,
                IsPaired = cur.Paired,
                IsConnected = cur.Connected,
                TimestampUtc = DateTime.UtcNow,
            });
        }
        catch (Exception) { }
    }

    private static ulong ParseAddress(string s)
    {
        var hex = s.Replace(":", "").Replace("-", "");
        return ulong.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var v) ? v : 0;
    }

    public void Dispose() => Stop();
}
