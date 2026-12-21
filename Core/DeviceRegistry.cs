using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace BluetoothRadar.Core;

/// <summary>
/// Owns every device seen this session. Call Upsert from the UI thread.
/// </summary>
public sealed class DeviceRegistry
{
    private readonly Dictionary<string, DeviceViewModel> _map = new();
    private readonly DataStore _store;
    private Dictionary<string, (int Count, HashSet<string> Locations)> _history = new();

    public ObservableCollection<DeviceViewModel> Devices { get; } = new();

    public DeviceRegistry(DataStore store) => _store = store;

    public static string KeyFor(AdvertisementInfo a) =>
        (a.Transport == Transport.Classic ? "BT:" : "LE:") + AdvertisementDecoder.FormatAddress(a.Address);

    public static bool IsRotating(AddressKind k) => k is AddressKind.RandomResolvable or AddressKind.RandomNonResolvable;

    public DeviceViewModel? Get(string key) => _map.TryGetValue(key, out var d) ? d : null;

    public DeviceViewModel Upsert(AdvertisementInfo a)
    {
        var key = KeyFor(a);
        var decode = AdvertisementDecoder.Decode(a);
        var fp = AdvertisementDecoder.Fingerprint(a);

        if (!_map.TryGetValue(key, out var vm))
        {
            vm = new DeviceViewModel(key, a);
            _map[key] = vm;
            if (_store.Tags.TryGetValue(key, out var tag)) vm.Tag = tag;
            ApplyHistory(vm);
            Devices.Add(vm);
        }

        vm.Apply(a, decode, fp, _store.Settings);

        // Rotating private address with no tag yet: try to carry over a tag by fingerprint.
        if (vm.Tag is null && IsRotating(vm.AddressKind) && vm.SightingCount <= 10)
            TryRelink(vm, a.TimestampUtc);

        if (vm.Tag != null && IsRotating(vm.AddressKind) && vm.Tag.Fingerprint != vm.Fingerprint && !string.IsNullOrEmpty(vm.Fingerprint))
        {
            vm.Tag.Fingerprint = vm.Fingerprint;
            _store.UpsertTag(vm.Tag);
        }

        vm.Category = TrackerDetector.Categorize(vm, _store.Settings);
        return vm;
    }

    private void TryRelink(DeviceViewModel vm, DateTime now)
    {
        if (string.IsNullOrEmpty(vm.Fingerprint)) return;
        var candidates = _store.Tags.Values
            .Where(t => t.Fingerprint == vm.Fingerprint && t.Key != vm.Key)
            .Where(t =>
            {
                // Only take a tag whose current holder has gone quiet.
                var holder = Get(t.Key);
                return holder is null || (now - holder.LastSeenUtc).TotalSeconds > 20;
            })
            .ToList();
        if (candidates.Count != 1) return; // ambiguous or none: do not guess

        var tag = candidates[0];
        var old = Get(tag.Key);
        if (old != null) { old.Tag = null; old.Category = TrackerDetector.Categorize(old, _store.Settings); old.Refresh(); }
        _store.RekeyTag(tag, vm.Key, vm.AddressText);
        vm.Tag = tag;
        vm.AutoLinked = true;
    }

    public void SetTag(DeviceViewModel vm, DeviceTag? tag)
    {
        if (tag is null)
        {
            _store.RemoveTag(vm.Key);
            vm.Tag = null;
        }
        else
        {
            tag.Key = vm.Key;
            tag.Fingerprint = vm.Fingerprint;
            tag.LastAddress = vm.AddressText;
            _store.UpsertTag(tag);
            vm.Tag = tag;
        }
        vm.AutoLinked = false;
        vm.Category = TrackerDetector.Categorize(vm, _store.Settings);
        vm.Refresh();
    }

    public void LoadHistory(IEnumerable<Snapshot> snaps)
    {
        _history = DataStore.BuildHistory(snaps);
        foreach (var vm in _map.Values) ApplyHistory(vm);
    }

    private void ApplyHistory(DeviceViewModel vm)
    {
        if (_history.TryGetValue(vm.Key, out var h))
        {
            vm.SnapshotCount = h.Count;
            vm.SnapshotLocations = new HashSet<string>(h.Locations, StringComparer.OrdinalIgnoreCase);
        }
    }

    /// <summary>Periodic pass: recompute categories and push change notifications.</summary>
    public void Tick()
    {
        foreach (var vm in _map.Values)
        {
            vm.Category = TrackerDetector.Categorize(vm, _store.Settings);
            vm.Refresh();
        }
    }

    public IEnumerable<DeviceViewModel> Active(int staleSeconds) => _map.Values.Where(d => d.AgeSeconds <= staleSeconds);

    public IEnumerable<DeviceViewModel> PossibleTrackers(int staleSeconds) =>
        Active(staleSeconds).Where(d => d.Category == DeviceCategory.PossibleTracker);

    public void Clear()
    {
        _map.Clear();
        Devices.Clear();
    }
}
