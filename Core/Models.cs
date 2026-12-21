using System;
using System.Collections.Generic;

namespace BluetoothRadar.Core;

public enum Transport { BLE, Classic }

public enum AddressKind { Public, RandomStatic, RandomResolvable, RandomNonResolvable, Unknown }

public enum DeviceCategory { Unknown, Tagged, Watching, PossibleTracker }

public enum Trend { Steady, Closer, Farther }

/// <summary>Manufacturer-specific data block (AD type 0xFF).</summary>
public sealed record ManufacturerBlock(ushort CompanyId, byte[] Data);

/// <summary>Service data block (AD type 0x16, 16-bit UUID).</summary>
public sealed record ServiceDataBlock(ushort Uuid16, byte[] Data);

/// <summary>One sighting reported by a scanner. Platform-neutral.</summary>
public sealed class AdvertisementInfo
{
    public ulong Address { get; init; }
    public AddressKind AddressKind { get; init; } = AddressKind.Unknown;
    public Transport Transport { get; init; } = Transport.BLE;
    public short? Rssi { get; init; }
    public string? LocalName { get; init; }
    public List<Guid> ServiceUuids { get; init; } = new();
    public List<ManufacturerBlock> Manufacturer { get; init; } = new();
    public List<ServiceDataBlock> ServiceData { get; init; } = new();
    public short? TxPower { get; init; }
    public bool? IsConnectable { get; init; }
    public string? AdvertisementType { get; init; }
    public bool? IsPaired { get; init; }
    public bool? IsConnected { get; init; }
    public DateTime TimestampUtc { get; init; } = DateTime.UtcNow;
}

/// <summary>User-assigned tag. Persisted in tags.json.</summary>
public sealed class DeviceTag
{
    public string Key { get; set; } = "";
    public string Name { get; set; } = "";
    public string Notes { get; set; } = "";
    /// <summary>True means "this is mine". Mine is never flagged as a tracker.</summary>
    public bool Trusted { get; set; }
    public bool Watch { get; set; }
    public string Fingerprint { get; set; } = "";
    public string LastAddress { get; set; } = "";
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedUtc { get; set; } = DateTime.UtcNow;
}

public sealed class SnapshotDevice
{
    public string Key { get; set; } = "";
    public string Address { get; set; } = "";
    public string AddressKind { get; set; } = "";
    public string Transport { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string? TagName { get; set; }
    public string? LocalName { get; set; }
    public string Maker { get; set; } = "";
    public string Kind { get; set; } = "";
    public string? TrackerType { get; set; }
    public string Category { get; set; } = "";
    public int? RawRssi { get; set; }
    public double? SmoothedRssi { get; set; }
    public double? EstimatedDistanceM { get; set; }
    public int? TxPower { get; set; }
    public bool? IsConnectable { get; set; }
    public bool? IsPaired { get; set; }
    public bool? IsConnected { get; set; }
    public string? AdvertisementType { get; set; }
    public List<string> ServiceUuids { get; set; } = new();
    public List<string> ManufacturerData { get; set; } = new();
    public List<string> ServiceData { get; set; } = new();
    public List<string> DecodeNotes { get; set; } = new();
    public string Fingerprint { get; set; } = "";
    public DateTime FirstSeenUtc { get; set; }
    public DateTime LastSeenUtc { get; set; }
}

public sealed class Snapshot
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public DateTime TakenUtc { get; set; } = DateTime.UtcNow;
    public string Location { get; set; } = "";
    public string Note { get; set; } = "";
    public string Machine { get; set; } = Environment.MachineName;
    public List<SnapshotDevice> Devices { get; set; } = new();
}

public sealed class AppSettings
{
    public string Location { get; set; } = "Home";
    /// <summary>Path-loss exponent. 2.0 open space, 2.5 to 3.0 typical home, 3.5+ through walls.</summary>
    public double PathLossExponent { get; set; } = 2.7;
    /// <summary>Expected RSSI at 1 meter when the device does not advertise TX power.</summary>
    public double DefaultRssiAt1m { get; set; } = -59;
    /// <summary>Seconds without a sighting before a device drops off the radar.</summary>
    public int RadarStaleSeconds { get; set; } = 45;
    /// <summary>Minutes of continuous presence before an untagged tracker is flagged.</summary>
    public int TrackerPresenceMinutes { get; set; } = 10;
    /// <summary>Distinct snapshot locations before an untagged tracker is flagged.</summary>
    public int TrackerLocationThreshold { get; set; } = 2;
    public bool ShowAllLabels { get; set; } = false;
    public int MinRssi { get; set; } = -100;
}
