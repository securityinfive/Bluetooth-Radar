using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace BluetoothRadar.Core;

/// <summary>
/// Bluetooth SIG company identifiers. A small built-in list covers common makers.
/// For the full list, drop the SIG's company_identifiers.yaml next to the exe
/// (see README). It loads automatically at startup.
/// </summary>
public static class CompanyIds
{
    private static readonly Dictionary<ushort, string> Map = new()
    {
        [0x0000] = "Ericsson",
        [0x0001] = "Nokia",
        [0x0002] = "Intel",
        [0x0006] = "Microsoft",
        [0x0008] = "Motorola",
        [0x000A] = "Qualcomm (CSR)",
        [0x000D] = "Texas Instruments",
        [0x000F] = "Broadcom",
        [0x001D] = "Qualcomm",
        [0x004C] = "Apple",
        [0x0055] = "Plantronics (Poly)",
        [0x0057] = "Harman (JBL)",
        [0x0059] = "Nordic Semiconductor",
        [0x0067] = "GN Netcom (Jabra)",
        [0x006B] = "Polar Electro",
        [0x0075] = "Samsung",
        [0x0087] = "Garmin",
        [0x009E] = "Bose",
        [0x00C4] = "LG Electronics",
        [0x00E0] = "Google",
        [0x012D] = "Sony",
        [0x0171] = "Amazon",
        [0x01DA] = "Logitech",
        [0x027D] = "Huawei",
        [0x02E5] = "Espressif",
        [0x038F] = "Xiaomi",
    };

    public static int Count => Map.Count;

    public static string Name(ushort id) =>
        Map.TryGetValue(id, out var n) ? n : $"Unknown maker (0x{id:X4})";

    public static bool Known(ushort id) => Map.ContainsKey(id);

    /// <summary>
    /// Loads the SIG assigned-numbers YAML. Expected entries:
    ///   - value: 0x004C
    ///     name: 'Apple, Inc.'
    /// Returns the number of entries loaded.
    /// </summary>
    public static int LoadYaml(string path)
    {
        if (!File.Exists(path)) return 0;
        int loaded = 0;
        ushort? pending = null;
        foreach (var rawLine in File.ReadLines(path))
        {
            var line = rawLine.Trim();
            if (line.StartsWith("- value:", StringComparison.Ordinal))
            {
                var v = line.Substring(8).Trim();
                if (v.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) v = v.Substring(2);
                pending = ushort.TryParse(v, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var id) ? id : null;
            }
            else if (line.StartsWith("name:", StringComparison.Ordinal) && pending.HasValue)
            {
                var name = line.Substring(5).Trim().Trim('\'', '"');
                Map[pending.Value] = name;
                pending = null;
                loaded++;
            }
        }
        return loaded;
    }
}
