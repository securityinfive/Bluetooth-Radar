using System;
using BluetoothRadar.Core;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Advertisement;
using Windows.Storage.Streams;

namespace BluetoothRadar.Services;

/// <summary>
/// Passive-listening BLE scanner built on BluetoothLEAdvertisementWatcher.
/// Active scanning mode asks devices for their scan response (often carries the name).
/// It never connects to a device.
/// </summary>
public sealed class BleScanner : IDisposable
{
    private readonly BluetoothLEAdvertisementWatcher _watcher;

    public event Action<AdvertisementInfo>? Sighting;
    /// <summary>Raised when the watcher stops. Empty string = stopped normally; otherwise the error.</summary>
    public event Action<string>? Stopped;

    public BleScanner()
    {
        _watcher = new BluetoothLEAdvertisementWatcher
        {
            ScanningMode = BluetoothLEScanningMode.Active,
        };
        _watcher.Received += OnReceived;
        _watcher.Stopped += OnStopped;
    }

    public bool Running => _watcher.Status == BluetoothLEAdvertisementWatcherStatus.Started;

    public void Start()
    {
        if (_watcher.Status != BluetoothLEAdvertisementWatcherStatus.Started) _watcher.Start();
    }

    public void Stop()
    {
        if (_watcher.Status == BluetoothLEAdvertisementWatcherStatus.Started) _watcher.Stop();
    }

    private void OnStopped(BluetoothLEAdvertisementWatcher sender, BluetoothLEAdvertisementWatcherStoppedEventArgs args)
    {
        Stopped?.Invoke(args.Error == BluetoothError.Success ? "" : args.Error.ToString());
    }

    private void OnReceived(BluetoothLEAdvertisementWatcher sender, BluetoothLEAdvertisementReceivedEventArgs e)
    {
        try
        {
            var adv = e.Advertisement;
            var kind = e.BluetoothAddressType switch
            {
                BluetoothAddressType.Public => AddressKind.Public,
                BluetoothAddressType.Random => AdvertisementDecoder.ClassifyRandom(e.BluetoothAddress),
                _ => AddressKind.Unknown,
            };

            var info = new AdvertisementInfo
            {
                Address = e.BluetoothAddress,
                AddressKind = kind,
                Transport = Transport.BLE,
                Rssi = e.RawSignalStrengthInDBm,
                LocalName = string.IsNullOrWhiteSpace(adv.LocalName) ? null : adv.LocalName.Trim(),
                TxPower = e.TransmitPowerLevelInDBm,
                IsConnectable = e.IsConnectable,
                AdvertisementType = e.AdvertisementType.ToString(),
                TimestampUtc = DateTime.UtcNow,
            };

            foreach (var uuid in adv.ServiceUuids) info.ServiceUuids.Add(uuid);

            foreach (var m in adv.ManufacturerData)
                info.Manufacturer.Add(new ManufacturerBlock(m.CompanyId, ToBytes(m.Data)));

            foreach (var section in adv.DataSections)
            {
                // 0x16 = Service Data, 16-bit UUID (little-endian UUID, then payload)
                if (section.DataType == 0x16)
                {
                    var b = ToBytes(section.Data);
                    if (b.Length >= 2) info.ServiceData.Add(new ServiceDataBlock((ushort)(b[0] | (b[1] << 8)), b[2..]));
                }
            }

            Sighting?.Invoke(info);
        }
        catch (Exception)
        {
            // A malformed advertisement must never take down the scanner.
        }
    }

    private static byte[] ToBytes(IBuffer? buffer)
    {
        if (buffer is null || buffer.Length == 0) return Array.Empty<byte>();
        var bytes = new byte[buffer.Length];
        using var reader = DataReader.FromBuffer(buffer);
        reader.ReadBytes(bytes);
        return bytes;
    }

    public void Dispose()
    {
        Stop();
        _watcher.Received -= OnReceived;
        _watcher.Stopped -= OnStopped;
    }
}
