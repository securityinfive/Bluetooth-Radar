using System;
using System.Threading.Tasks;
using BluetoothRadar.Core;
using Windows.Devices.Bluetooth;
using Windows.Devices.Radios;

namespace BluetoothRadar.Services;

public static class BluetoothStatus
{
    /// <summary>Checks for a BLE-capable adapter with its radio switched on.</summary>
    public static async Task<(bool Ok, string Message)> CheckAsync()
    {
        try
        {
            var adapter = await BluetoothAdapter.GetDefaultAsync();
            if (adapter is null)
                return (false, "No Bluetooth adapter found. Check Device Manager, or plug in a USB Bluetooth adapter.");
            if (!adapter.IsLowEnergySupported)
                return (false, "This Bluetooth adapter does not support Bluetooth Low Energy (needs Bluetooth 4.0 or newer).");

            var radio = await adapter.GetRadioAsync();
            if (radio is null)
                return (false, "Could not read the Bluetooth radio state.");
            if (radio.State != RadioState.On)
                return (false, $"Bluetooth is {radio.State}. Turn it on in Settings > Bluetooth & devices, then click Start scan.");

            return (true, $"Adapter {AdvertisementDecoder.FormatAddress(adapter.BluetoothAddress)} ready");
        }
        catch (Exception ex)
        {
            return (false, "Bluetooth check failed: " + ex.Message);
        }
    }
}
