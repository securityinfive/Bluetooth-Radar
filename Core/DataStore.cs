using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace BluetoothRadar.Core;

/// <summary>
/// JSON storage under %LOCALAPPDATA%\BluetoothRadar:
///   settings.json, tags.json, snapshots\snapshot-*.json, exports\
/// </summary>
public sealed class DataStore
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public string Root { get; }
    public string SnapshotDir => Path.Combine(Root, "snapshots");
    public string ExportDir => Path.Combine(Root, "exports");
    private string TagsPath => Path.Combine(Root, "tags.json");
    private string SettingsPath => Path.Combine(Root, "settings.json");

    public Dictionary<string, DeviceTag> Tags { get; private set; } = new();
    public AppSettings Settings { get; private set; } = new();

    public DataStore(string? root = null)
    {
        Root = root ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BluetoothRadar");
        Directory.CreateDirectory(Root);
        Directory.CreateDirectory(SnapshotDir);
        Directory.CreateDirectory(ExportDir);
    }

    public void Load()
    {
        Settings = ReadJson<AppSettings>(SettingsPath) ?? new AppSettings();
        var list = ReadJson<List<DeviceTag>>(TagsPath) ?? new List<DeviceTag>();
        Tags = list.Where(t => !string.IsNullOrEmpty(t.Key))
                   .GroupBy(t => t.Key).ToDictionary(g => g.Key, g => g.Last());
    }

    public void SaveSettings() => WriteJson(SettingsPath, Settings);

    public void SaveTags() => WriteJson(TagsPath, Tags.Values.OrderBy(t => t.Name).ToList());

    public void UpsertTag(DeviceTag tag)
    {
        tag.UpdatedUtc = DateTime.UtcNow;
        Tags[tag.Key] = tag;
        SaveTags();
    }

    public void RemoveTag(string key)
    {
        if (Tags.Remove(key)) SaveTags();
    }

    /// <summary>Moves a tag to a new device key (used when a private address rotates).</summary>
    public void RekeyTag(DeviceTag tag, string newKey, string newAddress)
    {
        Tags.Remove(tag.Key);
        tag.Key = newKey;
        tag.LastAddress = newAddress;
        tag.UpdatedUtc = DateTime.UtcNow;
        Tags[newKey] = tag;
        SaveTags();
    }

    public string SaveSnapshot(Snapshot snap)
    {
        var safeLoc = new string((snap.Location ?? "").Select(c => char.IsLetterOrDigit(c) ? c : '-').ToArray()).Trim('-');
        if (safeLoc.Length > 30) safeLoc = safeLoc[..30];
        var name = $"snapshot-{snap.TakenUtc.ToLocalTime():yyyyMMdd-HHmmss}{(safeLoc.Length > 0 ? "-" + safeLoc : "")}.json";
        var path = Path.Combine(SnapshotDir, name);
        WriteJson(path, snap);
        return path;
    }

    public List<Snapshot> LoadSnapshots()
    {
        var result = new List<Snapshot>();
        foreach (var f in Directory.EnumerateFiles(SnapshotDir, "snapshot-*.json"))
        {
            var s = ReadJson<Snapshot>(f);
            if (s != null) result.Add(s);
        }
        return result.OrderBy(s => s.TakenUtc).ToList();
    }

    /// <summary>Per device key: number of snapshots and the set of location labels it appeared at.</summary>
    public static Dictionary<string, (int Count, HashSet<string> Locations)> BuildHistory(IEnumerable<Snapshot> snaps)
    {
        var map = new Dictionary<string, (int, HashSet<string>)>();
        foreach (var s in snaps)
            foreach (var d in s.Devices)
            {
                if (!map.TryGetValue(d.Key, out var entry)) entry = (0, new HashSet<string>(StringComparer.OrdinalIgnoreCase));
                entry.Item1++;
                if (!string.IsNullOrWhiteSpace(s.Location)) entry.Item2.Add(s.Location.Trim());
                map[d.Key] = entry;
            }
        return map;
    }

    public static string ToCsv(IEnumerable<SnapshotDevice> devices)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Key,Address,AddressKind,Transport,DisplayName,TagName,LocalName,Maker,Kind,TrackerType,Category,RawRssi,SmoothedRssi,EstDistanceM,TxPower,Connectable,Paired,Connected,AdvType,ServiceUuids,ManufacturerData,ServiceData,Notes,Fingerprint,FirstSeenUtc,LastSeenUtc");
        foreach (var d in devices)
        {
            var cells = new object?[]
            {
                d.Key, d.Address, d.AddressKind, d.Transport, d.DisplayName, d.TagName, d.LocalName, d.Maker, d.Kind,
                d.TrackerType, d.Category, d.RawRssi, d.SmoothedRssi, d.EstimatedDistanceM, d.TxPower, d.IsConnectable,
                d.IsPaired, d.IsConnected, d.AdvertisementType, string.Join(" | ", d.ServiceUuids),
                string.Join(" | ", d.ManufacturerData), string.Join(" | ", d.ServiceData), string.Join(" | ", d.DecodeNotes),
                d.Fingerprint, d.FirstSeenUtc.ToString("o"), d.LastSeenUtc.ToString("o"),
            };
            sb.AppendLine(string.Join(",", cells.Select(Csv)));
        }
        return sb.ToString();
    }

    public static string ToJson<T>(T value) => JsonSerializer.Serialize(value, Json);

    private static string Csv(object? v)
    {
        var s = v switch
        {
            null => "",
            double dbl => dbl.ToString(System.Globalization.CultureInfo.InvariantCulture),
            _ => v.ToString() ?? "",
        };
        // Neutralize spreadsheet formula injection from device-supplied names.
        if (s.Length > 0 && "=+-@".Contains(s[0]) && !double.TryParse(s, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out _))
            s = "'" + s;
        return s.Contains(',') || s.Contains('"') || s.Contains('\n') ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
    }

    private static T? ReadJson<T>(string path) where T : class
    {
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<T>(File.ReadAllText(path)) : null;
        }
        catch (Exception)
        {
            // Corrupt file: keep a copy for inspection and start fresh.
            try { File.Copy(path, path + ".corrupt", true); } catch { }
            return null;
        }
    }

    private static void WriteJson<T>(string path, T value)
    {
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(value, Json));
        File.Move(tmp, path, true);
    }
}
