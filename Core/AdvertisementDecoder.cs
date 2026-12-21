using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace BluetoothRadar.Core;

public sealed class DecodeResult
{
    public string Maker { get; set; } = "Unknown maker";
    public string Kind { get; set; } = "Unknown device";
    /// <summary>Non-null when the advertisement matches a known item-tracker format.</summary>
    public string? TrackerType { get; set; }
    public List<string> Notes { get; } = new();
}

/// <summary>
/// Turns raw advertisement fields into human labels. Covers common formats:
/// Apple Continuity and Find My, Microsoft Swift Pair and CDP, Google Fast Pair,
/// Google Find My Device network, Tile, Samsung SmartTag, iBeacon, Eddystone.
/// </summary>
public static class AdvertisementDecoder
{
    private static readonly Guid BaseUuid = Guid.Parse("00000000-0000-1000-8000-00805F9B34FB");

    /// <summary>Returns the 16-bit form of a SIG base UUID, or null for a full 128-bit UUID.</summary>
    public static ushort? ToUuid16(Guid g)
    {
        var b = g.ToByteArray();
        var baseBytes = BaseUuid.ToByteArray();
        // Guid.ToByteArray: bytes 0-3 are Data1 little-endian. Compare everything after Data1,
        // and require the top 16 bits of Data1 to be zero.
        for (int i = 4; i < 16; i++) if (b[i] != baseBytes[i]) return null;
        if (b[2] != 0 || b[3] != 0) return null;
        return (ushort)(b[0] | (b[1] << 8));
    }

    public static string UuidLabel(Guid g)
    {
        var s = ToUuid16(g);
        if (s is null) return g.ToString();
        return KnownServices.TryGetValue(s.Value, out var name) ? $"0x{s:X4} {name}" : $"0x{s:X4}";
    }

    private static readonly Dictionary<ushort, string> KnownServices = new()
    {
        [0x1800] = "Generic Access",
        [0x1801] = "Generic Attribute",
        [0x180A] = "Device Information",
        [0x180D] = "Heart Rate",
        [0x180F] = "Battery",
        [0x1812] = "HID (keyboard/mouse)",
        [0x1816] = "Cycling Speed/Cadence",
        [0x1818] = "Cycling Power",
        [0x1826] = "Fitness Machine",
        [0xFD5A] = "Samsung SmartTag",
        [0xFD6F] = "Exposure Notification",
        [0xFE2C] = "Google Fast Pair",
        [0xFEAA] = "Eddystone / Google Find My Device",
        [0xFEEC] = "Tile",
        [0xFEED] = "Tile",
    };

    private static readonly Dictionary<byte, (string Label, string Kind)> AppleTypes = new()
    {
        [0x02] = ("iBeacon", "Beacon"),
        [0x05] = ("AirDrop", "Apple device"),
        [0x07] = ("Proximity Pairing (AirPods/Beats)", "Earbuds / headphones"),
        [0x09] = ("AirPlay target", "Apple TV / AirPlay speaker"),
        [0x0C] = ("Handoff", "Apple device"),
        [0x0F] = ("Nearby Action", "Apple device"),
        [0x10] = ("Nearby Info", "iPhone / iPad / Mac / Watch"),
        [0x12] = ("Find My (offline finding)", "Find My accessory or separated device"),
    };

    public static DecodeResult Decode(AdvertisementInfo a)
    {
        var r = new DecodeResult();

        if (a.Transport == Transport.Classic)
        {
            r.Kind = "Classic Bluetooth device";
            r.Maker = "Unknown (Classic)";
            if (a.IsPaired == true) r.Notes.Add("Paired with this PC");
            if (a.IsConnected == true) r.Notes.Add("Connected to this PC");
        }

        foreach (var m in a.Manufacturer)
        {
            r.Maker = CompanyIds.Name(m.CompanyId);
            DecodeManufacturer(m, r);
        }

        var uuids16 = a.ServiceUuids.Select(ToUuid16).Where(x => x.HasValue).Select(x => x!.Value).ToHashSet();
        foreach (var sd in a.ServiceData) uuids16.Add(sd.Uuid16);

        if (uuids16.Contains(0xFEED) || uuids16.Contains(0xFEEC))
        {
            r.Maker = "Tile";
            r.Kind = "Tracker tag";
            r.TrackerType = "Tile";
        }
        if (uuids16.Contains(0xFD5A))
        {
            r.Maker = "Samsung";
            r.Kind = "Tracker tag";
            r.TrackerType = "Samsung SmartTag";
        }
        foreach (var sd in a.ServiceData.Where(s => s.Uuid16 == 0xFEAA && s.Data.Length > 0))
        {
            byte frame = sd.Data[0];
            if (frame == 0x40 || frame == 0x41)
            {
                r.Kind = "Tracker tag";
                r.TrackerType = "Google Find My Device network tag";
                if (frame == 0x41) r.Notes.Add("Unwanted-tracking protection mode is active (tag is away from its owner)");
            }
            else if (frame == 0x00) r.Notes.Add("Eddystone-UID beacon");
            else if (frame == 0x10) r.Notes.Add("Eddystone-URL beacon");
            else if (frame == 0x20) r.Notes.Add("Eddystone-TLM beacon");
        }
        if (uuids16.Contains(0xFE2C) && r.Kind == "Unknown device")
        {
            r.Kind = "Fast Pair accessory (earbuds/speaker)";
            r.Notes.Add("Google Fast Pair");
        }
        if (uuids16.Contains(0x1812) && r.Kind == "Unknown device") r.Kind = "Keyboard / mouse / controller";
        if (uuids16.Contains(0x180D) && r.Kind == "Unknown device") r.Kind = "Fitness sensor / wearable";
        if ((uuids16.Contains(0x1826) || uuids16.Contains(0x1818) || uuids16.Contains(0x1816)) && r.Kind == "Unknown device")
            r.Kind = "Fitness equipment";
        if (uuids16.Contains(0xFD6F)) r.Notes.Add("Exposure Notification beacon (phone)");

        if (r.Kind == "Unknown device" && !string.IsNullOrWhiteSpace(a.LocalName)) r.Kind = GuessFromName(a.LocalName!);

        if (a.Transport == Transport.BLE)
        {
            switch (a.AddressKind)
            {
                case AddressKind.RandomResolvable:
                    r.Notes.Add("Private address that rotates (often every ~15 min). Tags auto-relink by fingerprint.");
                    break;
                case AddressKind.RandomNonResolvable:
                    r.Notes.Add("Non-resolvable random address. Identity is not stable across rotations.");
                    break;
            }
        }
        return r;
    }

    private static void DecodeManufacturer(ManufacturerBlock m, DecodeResult r)
    {
        var d = m.Data;
        switch (m.CompanyId)
        {
            case 0x004C: // Apple: one or more TLV entries [type][len][payload]
                int i = 0;
                while (i + 1 < d.Length)
                {
                    byte type = d[i];
                    int len = d[i + 1];
                    if (AppleTypes.TryGetValue(type, out var t))
                    {
                        r.Notes.Add("Apple " + t.Label);
                        if (r.Kind == "Unknown device" || r.Kind == "Apple device") r.Kind = t.Kind;
                        if (type == 0x12)
                        {
                            r.TrackerType = "Apple Find My";
                            r.Kind = t.Kind;
                        }
                    }
                    else r.Notes.Add($"Apple type 0x{type:X2}");
                    i += 2 + len;
                }
                if (r.Kind == "Unknown device") r.Kind = "Apple device";
                break;

            case 0x0006: // Microsoft
                if (d.Length > 0 && d[0] == 0x01) { r.Kind = "Windows PC"; r.Notes.Add("Microsoft CDP beacon"); }
                else if (d.Length > 0 && d[0] == 0x03) { r.Kind = "Swift Pair accessory"; r.Notes.Add("Microsoft Swift Pair (in pairing mode)"); }
                else r.Kind = "Microsoft device";
                break;

            case 0x0075:
                if (r.Kind == "Unknown device") r.Kind = "Samsung device";
                break;

            case 0x00E0:
                if (r.Kind == "Unknown device") r.Kind = "Google device";
                break;

            default:
                if (r.Kind == "Unknown device" && CompanyIds.Known(m.CompanyId)) r.Kind = CompanyIds.Name(m.CompanyId) + " device";
                break;
        }
    }

    private static string GuessFromName(string name)
    {
        var n = name.ToLowerInvariant();
        if (n.Contains("buds") || n.Contains("airpods") || n.Contains("headphone") || n.Contains("wh-") || n.Contains("wf-") || n.Contains("jabra") || n.Contains("beats")) return "Earbuds / headphones";
        if (n.Contains("watch") || n.Contains("band") || n.Contains("fitbit") || n.Contains("garmin")) return "Watch / wearable";
        if (n.Contains("tv") || n.Contains("roku") || n.Contains("fire")) return "TV / streaming device";
        if (n.Contains("mouse") || n.Contains("keyboard") || n.Contains("mx ") || n.Contains("k380")) return "Keyboard / mouse";
        if (n.Contains("speaker") || n.Contains("jbl") || n.Contains("sonos") || n.Contains("bose")) return "Speaker";
        if (n.Contains("car") || n.Contains("sync") || n.Contains("uconnect")) return "Vehicle";
        if (n.Contains("phone") || n.Contains("galaxy") || n.Contains("pixel")) return "Phone";
        return "Named device";
    }

    /// <summary>
    /// Stable-ish fingerprint from advertisement shape. Used to relink tags when a device
    /// rotates its private address. Two identical models can share a fingerprint.
    /// </summary>
    public static string Fingerprint(AdvertisementInfo a)
    {
        var sb = new StringBuilder();
        sb.Append(a.Transport).Append('|');
        foreach (var m in a.Manufacturer.OrderBy(x => x.CompanyId))
        {
            sb.Append(m.CompanyId.ToString("X4"));
            // Apple: the TLV types and lengths are stable; payload bytes are not.
            if (m.CompanyId == 0x004C)
            {
                int i = 0;
                while (i + 1 < m.Data.Length) { sb.Append(':').Append(m.Data[i].ToString("X2")).Append(m.Data[i + 1].ToString("X2")); i += 2 + m.Data[i + 1]; }
            }
            else sb.Append(':').Append(m.Data.Length).Append(':').Append(m.Data.Length > 0 ? m.Data[0].ToString("X2") : "");
            sb.Append(';');
        }
        sb.Append('|');
        foreach (var u in a.ServiceUuids.Select(x => x.ToString()).OrderBy(x => x)) sb.Append(u).Append(';');
        foreach (var s in a.ServiceData.Select(x => x.Uuid16).OrderBy(x => x)) sb.Append(s.ToString("X4")).Append(';');
        sb.Append('|').Append(a.LocalName ?? "");
        sb.Append('|').Append(a.TxPower?.ToString() ?? "");
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString()));
        return Convert.ToHexString(hash, 0, 8);
    }

    public static AddressKind ClassifyRandom(ulong address)
    {
        // Top two bits of the most significant byte define the random address subtype.
        int top = (int)((address >> 46) & 0b11);
        return top switch
        {
            0b11 => AddressKind.RandomStatic,
            0b01 => AddressKind.RandomResolvable,
            0b00 => AddressKind.RandomNonResolvable,
            _ => AddressKind.Unknown,
        };
    }

    public static string FormatAddress(ulong address)
    {
        var b = new string[6];
        for (int i = 0; i < 6; i++) b[5 - i] = ((address >> (8 * i)) & 0xFF).ToString("X2");
        return string.Join(":", b);
    }

    public static string Hex(byte[] data) => data.Length == 0 ? "" : BitConverter.ToString(data).Replace("-", " ");
}
