using System;

namespace BluetoothRadar.Core;

/// <summary>
/// Unwanted-tracker rules. A device is flagged as a possible tracker when:
///   1. its advertisement matches a known tracker format (Find My, Tile, SmartTag, Google FMDN), and
///   2. you have not marked it as yours, and
///   3. it has been near you continuously for N minutes, OR it appears in saved snapshots
///      from at least M different location labels.
/// A laptop usually sits still, so rule 3b (snapshots across locations) is the strongest signal.
/// </summary>
public static class TrackerDetector
{
    public static DeviceCategory Categorize(DeviceViewModel d, AppSettings s)
    {
        if (d.Tag?.Trusted == true) return DeviceCategory.Tagged;

        if (d.TrackerType != null)
        {
            bool longPresence = d.ContinuousSinceUtc.HasValue
                && d.AgeSeconds < 120
                && (d.LastSeenUtc - d.ContinuousSinceUtc.Value).TotalMinutes >= s.TrackerPresenceMinutes;
            bool multiLocation = d.SnapshotLocations.Count >= s.TrackerLocationThreshold;
            if (longPresence || multiLocation) return DeviceCategory.PossibleTracker;
        }

        if (d.Tag?.Watch == true) return DeviceCategory.Watching;
        if (d.Tag != null && !string.IsNullOrWhiteSpace(d.Tag.Name)) return DeviceCategory.Tagged;
        return DeviceCategory.Unknown;
    }

    public static string Explain(DeviceViewModel d, AppSettings s)
    {
        if (d.Category != DeviceCategory.PossibleTracker) return "";
        var minutes = d.ContinuousSinceUtc.HasValue ? (d.LastSeenUtc - d.ContinuousSinceUtc.Value).TotalMinutes : 0;
        var parts = $"{d.TrackerType} not marked as yours.";
        if (minutes >= s.TrackerPresenceMinutes) parts += $" Near you for {minutes:0} minutes.";
        if (d.SnapshotLocations.Count >= s.TrackerLocationThreshold)
            parts += $" Seen in snapshots at {d.SnapshotLocations.Count} locations ({string.Join(", ", d.SnapshotLocations)}).";
        return parts;
    }
}
