using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;

namespace BluetoothRadar.Core;

/// <summary>Live state for one device during this session.</summary>
public sealed class DeviceViewModel : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    private readonly KalmanFilter _filter = new();
    private readonly Queue<(DateTime T, double Rssi)> _history = new();

    public DeviceViewModel(string key, AdvertisementInfo first)
    {
        Key = key;
        Address = first.Address;
        AddressKind = first.AddressKind;
        Transport = first.Transport;
        FirstSeenUtc = first.TimestampUtc;
        Angle = AngleFromKey(key);
    }

    public string Key { get; }
    public ulong Address { get; private set; }
    public string AddressText => AdvertisementDecoder.FormatAddress(Address);
    public AddressKind AddressKind { get; private set; }
    public Transport Transport { get; }
    public string? LocalName { get; private set; }
    public string Maker { get; private set; } = "Unknown maker";
    public string Kind { get; private set; } = "Unknown device";
    public string? TrackerType { get; private set; }
    public List<string> ServiceUuids { get; private set; } = new();
    public List<string> ManufacturerData { get; private set; } = new();
    public List<string> ServiceData { get; private set; } = new();
    public List<string> DecodeNotes { get; private set; } = new();
    public string Fingerprint { get; private set; } = "";
    public short? TxPower { get; private set; }
    public bool? IsConnectable { get; private set; }
    public bool? IsPaired { get; private set; }
    public bool? IsConnected { get; private set; }
    public string? AdvertisementType { get; private set; }
    public int? RawRssi { get; private set; }
    public double? SmoothedRssi => _filter.Value;
    public double? DistanceM { get; private set; }
    public Trend Trend { get; private set; } = Trend.Steady;
    public DateTime FirstSeenUtc { get; }
    public DateTime LastSeenUtc { get; private set; }
    public DateTime? ContinuousSinceUtc { get; private set; }
    public int SightingCount { get; private set; }
    public DeviceTag? Tag { get; set; }
    public bool AutoLinked { get; set; }
    public DeviceCategory Category { get; set; } = DeviceCategory.Unknown;
    public HashSet<string> SnapshotLocations { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public int SnapshotCount { get; set; }
    /// <summary>Fixed radar angle in degrees, derived from the key. Bluetooth gives no direction.</summary>
    public double Angle { get; }

    public string DisplayName =>
        !string.IsNullOrWhiteSpace(Tag?.Name) ? Tag!.Name :
        !string.IsNullOrWhiteSpace(LocalName) ? LocalName! :
        Kind != "Unknown device" ? (Maker.StartsWith("Unknown") ? Kind : $"{Kind} ({Maker})") :
        AddressText;

    public string RssiText => RawRssi.HasValue ? $"{RawRssi} dBm" : "n/a";
    public string SmoothedText => SmoothedRssi.HasValue ? $"{SmoothedRssi:0}" : "n/a";
    public string DistanceText => DistanceM.HasValue ? (DistanceM < 10 ? $"{DistanceM:0.0} m" : $"{DistanceM:0} m") : "n/a";
    public string TrendText => Trend switch { Trend.Closer => "↑ Closer", Trend.Farther => "↓ Farther", _ => "→ Steady" };
    public string CategoryText => Category switch
    {
        DeviceCategory.Tagged => Tag?.Trusted == true ? "Mine" : "Tagged",
        DeviceCategory.Watching => "Watching",
        DeviceCategory.PossibleTracker => "Possible tracker",
        _ => "Unknown",
    };
    public string FirstSeenText => FirstSeenUtc.ToLocalTime().ToString("g");
    public string LastSeenText => LastSeenUtc.ToLocalTime().ToString("T");
    public double AgeSeconds => (DateTime.UtcNow - LastSeenUtc).TotalSeconds;
    public string AgeText => AgeSeconds < 2 ? "now" : AgeSeconds < 120 ? $"{AgeSeconds:0}s ago" : $"{AgeSeconds / 60:0}m ago";
    public string ServicesText => ServiceUuids.Count == 0 && ServiceData.Count == 0 ? "(none advertised)" : string.Join("\n", ServiceUuids.Concat(ServiceData));
    public string ManufacturerText => ManufacturerData.Count == 0 ? "(none)" : string.Join("\n", ManufacturerData);
    public string NotesText => DecodeNotes.Count == 0 ? "" : string.Join("\n", DecodeNotes);
    public string HistoryText => SnapshotCount == 0
        ? "Not in any saved snapshot"
        : $"{SnapshotCount} snapshot(s) at {SnapshotLocations.Count} location(s): {string.Join(", ", SnapshotLocations)}";
    public string AddressKindText => AddressKind switch
    {
        AddressKind.Public => "Public (fixed)",
        AddressKind.RandomStatic => "Random static (fixed until reset)",
        AddressKind.RandomResolvable => "Random private (rotates)",
        AddressKind.RandomNonResolvable => "Random non-resolvable",
        _ => "Unknown",
    };
    public string TransportText => Transport == Transport.BLE ? "Bluetooth LE" : "Classic (BR/EDR)";
    public string FlagsText
    {
        get
        {
            var parts = new List<string>();
            if (AdvertisementType != null) parts.Add(AdvertisementType);
            if (IsConnectable == true) parts.Add("connectable");
            if (TxPower.HasValue) parts.Add($"TX power {TxPower} dBm");
            if (IsPaired == true) parts.Add("paired");
            if (IsConnected == true) parts.Add("connected");
            if (AutoLinked) parts.Add("tag auto-relinked");
            return parts.Count == 0 ? "" : string.Join(" · ", parts);
        }
    }

    /// <summary>Recent smoothed RSSI samples for the sparkline, oldest first.</summary>
    public IReadOnlyList<(DateTime T, double Rssi)> History => _history.ToList();

    public void Apply(AdvertisementInfo a, DecodeResult d, string fingerprint, AppSettings s)
    {
        var now = a.TimestampUtc;
        if (ContinuousSinceUtc is null || (now - LastSeenUtc).TotalSeconds > 120) ContinuousSinceUtc = now;
        LastSeenUtc = now;
        SightingCount++;
        Address = a.Address;
        if (a.AddressKind != AddressKind.Unknown) AddressKind = a.AddressKind;
        if (!string.IsNullOrWhiteSpace(a.LocalName)) LocalName = a.LocalName;
        if (a.TxPower.HasValue) TxPower = a.TxPower;
        if (a.IsConnectable.HasValue) IsConnectable = a.IsConnectable;
        if (a.IsPaired.HasValue) IsPaired = a.IsPaired;
        if (a.IsConnected.HasValue) IsConnected = a.IsConnected;
        if (a.AdvertisementType != null) AdvertisementType = a.AdvertisementType;

        // Keep the richest decode we have seen. Scan responses carry different fields than adverts.
        if (d.Maker != "Unknown maker" && !d.Maker.StartsWith("Unknown (")) Maker = d.Maker;
        else if (Maker == "Unknown maker") Maker = d.Maker;
        if (d.Kind != "Unknown device" && d.Kind != "Classic Bluetooth device") Kind = d.Kind;
        else if (Kind == "Unknown device") Kind = d.Kind;
        if (d.TrackerType != null) TrackerType = d.TrackerType;
        foreach (var n in d.Notes) if (!DecodeNotes.Contains(n)) DecodeNotes.Add(n);
        if (DecodeNotes.Count > 12) DecodeNotes.RemoveRange(0, DecodeNotes.Count - 12);

        if (a.ServiceUuids.Count > 0)
            ServiceUuids = a.ServiceUuids.Select(AdvertisementDecoder.UuidLabel).Union(ServiceUuids).Distinct().ToList();
        if (a.ServiceData.Count > 0)
            ServiceData = a.ServiceData.Select(x => $"Service data 0x{x.Uuid16:X4}: {AdvertisementDecoder.Hex(x.Data)}").ToList();
        if (a.Manufacturer.Count > 0)
            ManufacturerData = a.Manufacturer.Select(m => $"0x{m.CompanyId:X4} {CompanyIds.Name(m.CompanyId)}: {AdvertisementDecoder.Hex(m.Data)}").ToList();
        if (string.IsNullOrEmpty(Fingerprint) || a.Manufacturer.Count > 0 || a.ServiceUuids.Count > 0) Fingerprint = fingerprint;

        if (a.Rssi.HasValue && a.Rssi.Value > -127 && a.Rssi.Value < 20)
        {
            RawRssi = a.Rssi.Value;
            double sm = _filter.Update(a.Rssi.Value);
            DistanceM = DistanceEstimator.Estimate(sm, TxPower, s.DefaultRssiAt1m, s.PathLossExponent);
            _history.Enqueue((now, sm));
            while (_history.Count > 0 && (now - _history.Peek().T).TotalMinutes > 5) _history.Dequeue();
            UpdateTrend(now);
        }
    }

    private void UpdateTrend(DateTime now)
    {
        var current = _filter.Value;
        if (current is null) return;
        var past = _history.Where(h => (now - h.T).TotalSeconds is >= 8 and <= 20).Select(h => h.Rssi).ToList();
        if (past.Count == 0) { Trend = Trend.Steady; return; }
        double delta = current.Value - past.Average();
        Trend = delta > 3 ? Trend.Closer : delta < -3 ? Trend.Farther : Trend.Steady;
    }

    public void Refresh() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));

    public SnapshotDevice ToSnapshot() => new()
    {
        Key = Key,
        Address = AddressText,
        AddressKind = AddressKind.ToString(),
        Transport = Transport.ToString(),
        DisplayName = DisplayName,
        TagName = Tag?.Name,
        LocalName = LocalName,
        Maker = Maker,
        Kind = Kind,
        TrackerType = TrackerType,
        Category = CategoryText,
        RawRssi = RawRssi,
        SmoothedRssi = SmoothedRssi.HasValue ? Math.Round(SmoothedRssi.Value, 1) : null,
        EstimatedDistanceM = DistanceM.HasValue ? Math.Round(DistanceM.Value, 2) : null,
        TxPower = TxPower,
        IsConnectable = IsConnectable,
        IsPaired = IsPaired,
        IsConnected = IsConnected,
        AdvertisementType = AdvertisementType,
        ServiceUuids = ServiceUuids.ToList(),
        ManufacturerData = ManufacturerData.ToList(),
        ServiceData = ServiceData.ToList(),
        DecodeNotes = DecodeNotes.ToList(),
        Fingerprint = Fingerprint,
        FirstSeenUtc = FirstSeenUtc,
        LastSeenUtc = LastSeenUtc,
    };

    private static double AngleFromKey(string key)
    {
        // FNV-1a hash so a device keeps the same angle across runs.
        uint h = 2166136261;
        foreach (char c in key) { h ^= c; h *= 16777619; }
        return h % 360;
    }
}
