# Bluetooth Radar

A Windows desktop app that listens for nearby Bluetooth devices and shows them on a radar. Stronger, closer devices appear bigger and nearer the center. Use it to find lost gear (phones, earbuds, tags) and to spot unknown trackers that may be following you.

The app is passive. It listens to advertisements and never connects to, pairs with, or sends anything to another device.

Version 0.1.0. C# / .NET 10 / WPF / Windows Runtime Bluetooth APIs. No third-party packages.

![Bluetooth Radar](preview.jfif)
---

## 1. Requirements

| Item | Requirement |
|---|---|
| OS | Windows 10 version 2004 (build 19041) or newer, or Windows 11 |
| Bluetooth | Built-in or USB adapter with Bluetooth 4.0+ (Low Energy). Nearly every laptop since 2015 qualifies. |
| SDK | .NET 10 SDK (x64) |
| Editor | VS Code with the **C# Dev Kit** extension (`ms-dotnettools.csdevkit`) |

Check the SDK:

```powershell
dotnet --list-sdks
```

You need a line that starts with `10.`. If not, install it:

```powershell
winget install Microsoft.DotNet.SDK.10
```

Then close and reopen your terminal and VS Code.

Check Bluetooth: Settings > Bluetooth & devices > Bluetooth must be **On**.

---

## 2. Open and run in VS Code

1. Unzip the package to a folder, for example `C:\dev\BluetoothRadar`.
2. In VS Code: File > Open Folder > select `BluetoothRadar`.
3. Accept the prompt to install the recommended C# Dev Kit extension if it appears.
4. Accept "Do you trust the authors" for this folder.
5. Press **F5**. VS Code runs the `build` task, then launches the app with the debugger attached.

To run from a terminal instead (VS Code: Terminal > New Terminal):

```powershell
cd C:\dev\BluetoothRadar
dotnet restore
dotnet build
dotnet run
```

The first build downloads the WPF and Windows SDK reference packs from NuGet. That needs internet access once.

---

## 3. Build a standalone .exe

Run the VS Code task (Terminal > Run Task > `publish (single exe)`), or:

```powershell
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true
```

Output:

```
bin\Release\net10.0-windows10.0.19041.0\win-x64\publish\BluetoothRadar.exe
```

That single file runs on any 64-bit Windows 10 2004+ / Windows 11 machine without .NET installed (about 70 to 150 MB because it carries the runtime).

For a much smaller exe on machines that already have the .NET 10 Desktop Runtime:

```powershell
dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true
```

For an ARM laptop (Snapdragon / Copilot+ PC), replace `win-x64` with `win-arm64`.

Copy the exe anywhere and double-click it. Pin it to Start or the taskbar if you like. No installer, no admin rights.

**SmartScreen:** an unsigned exe you built may trigger "Windows protected your PC". Click More info > Run anyway. Signing the exe with a code-signing certificate removes this.

---

## 4. Using the app

### Main window

| Area | What it does |
|---|---|
| Header | Scan status, location label, Pause/Start scan, Finder mode, Export CSV/JSON, Data folder, Take snapshot |
| Alert banner | Appears when an untagged tracker meets the tracker rules (section 6) |
| Radar | Rings at 1, 3, 10, 20 m. Click a dot to select it. Filter chips and search narrow what is shown. "All labels" labels every dot. |
| Details panel | Signal, estimated distance, trend, 5-minute signal graph, address and type, advertised services, raw manufacturer bytes, decoded notes, snapshot history, fingerprint |
| Device list | Every device seen this session, sorted by signal. Drag the splitter to resize. |

Colors: green = tagged or mine, gray = unknown, amber = watching, red = possible tracker.

### Tagging

Select a device, then:

- **Edit tag and notes**: give it a name ("Drew's earbuds"), add notes, mark it as mine, or watch it.
- **Mark as mine**: trusted. A device marked as mine is never flagged as a tracker. Do this for your own AirTags, Tiles and SmartTags first, or they will raise alerts.
- **Add to watch list**: highlight a device you want to keep an eye on.

Tags save immediately to `tags.json` and reload next time.

### Finding a lost item

1. Make sure the item is powered on and out of its case. Earbuds in a closed case, or earbuds connected to your phone, often stop advertising.
2. Select it on the radar or list (tag it first so it is easy to find next time).
3. Click **Find this device** or **Finder mode**.
4. Carry the laptop around. The number rises and beeps speed up as you get closer. Above about -55 dBm the item is usually within 1 to 2 m.

Bluetooth tells you strength, not direction. Turn slowly in place; your body blocks signal, so the reading drops when you face away from the item.

### Snapshots

1. Set the **Location** box (Home, Office, Car, Gym...).
2. Click **Take snapshot**. Every device heard in the last 45 seconds is saved with all its data to `snapshots\snapshot-<date>-<time>-<location>.json`.

Take snapshots at different places you go. The tracker rules use them to find a device that shows up in more than one location.

### Export

- **Export CSV** opens in Excel. One row per device seen this session, all fields.
- **Export JSON** holds the same data in a structured form.
- **Copy details as JSON** (details panel) copies one device to the clipboard.

---

## 5. Where data lives

```
%LOCALAPPDATA%\BluetoothRadar\
    settings.json        app settings (edit while the app is closed)
    tags.json            your tags
    snapshots\           one JSON file per snapshot
    exports\             default export folder
    error.log            written only if something crashes
```

Click **Data folder** in the app to open it. Delete the folder to reset everything.

### settings.json

| Setting | Default | Meaning |
|---|---|---|
| `Location` | Home | Label stamped on snapshots |
| `PathLossExponent` | 2.7 | Distance model. 2.0 open room, 2.5 to 3.0 typical house, 3.5+ through walls. Raise it if distances read too far; lower it if they read too close. |
| `DefaultRssiAt1m` | -59 | Expected signal at 1 m when a device does not advertise TX power. Calibrate: hold a known device 1 m away, read its smoothed RSSI, put that number here. |
| `RadarStaleSeconds` | 45 | Seconds of silence before a dot leaves the radar |
| `TrackerPresenceMinutes` | 10 | Minutes of continuous presence before an untagged tracker is flagged |
| `TrackerLocationThreshold` | 2 | Snapshot locations before an untagged tracker is flagged |
| `ShowAllLabels` | false | Label every dot |
| `MinRssi` | -100 | Ignore anything weaker than this |

`settings.sample.json` in this folder shows the format.

---

## 6. Tracker detection rules

A device turns red when all three are true:

1. Its advertisement matches a known tracker format: Apple Find My (AirTag or a separated Find My device), Tile, Samsung SmartTag, or a Google Find My Device network tag.
2. You have not marked it as mine.
3. It has been near you continuously for 10+ minutes, **or** it appears in snapshots from 2+ different locations.

Your laptop usually sits still, so rule 3b is the stronger signal. A tag that is at home, at the office, and in your car is worth checking. Apple and Google phones run their own unknown-tracker alerts; this app adds a second view on your laptop.

If you find a tracker you did not place: AirTags and many others can be identified by holding them near an NFC phone. If you believe you are being tracked, contact local law enforcement before you disable it, since the device may be evidence.

---

## 7. What the radar can and cannot tell you

- **Distance is an estimate.** It comes from signal strength (log-distance path-loss model, Kalman-smoothed). Expect about 1 to 3 m accuracy up close and much worse past 10 m, through walls, or near metal and bodies.
- **Angle is not real.** One antenna cannot measure direction. Each device gets a fixed angle derived from its ID so dots stay put. Use Finder mode and walk to locate something.
- **Rotating addresses.** iPhones, modern Android phones, earbuds and many tags change their Bluetooth address about every 15 minutes. The app builds a fingerprint from the advertisement shape and auto-relinks your tag when the address changes, marked "tag auto-relinked". Two identical models nearby share a fingerprint, so the relink skips rather than guesses when it sees more than one candidate.
- **Classic Bluetooth** devices (older headsets, car kits, TVs) are found through a Windows inquiry every 30 seconds. Windows often reports no signal strength for them, so many appear in the list but not on the radar.
- **Silent devices are invisible.** A device that is off, asleep, or connected and not advertising will not show up.

---

## 8. Full maker list (optional)

The app ships with about 25 common Bluetooth company IDs. For all of them (over 3,000):

1. Download `company_identifiers.yaml` from the Bluetooth SIG public repository:
   `https://bitbucket.org/bluetooth-SIG/public/src/main/assigned_numbers/company_identifiers/`
2. Put it in the project folder (it is copied next to the exe on build), or in `%LOCALAPPDATA%\BluetoothRadar\`.
3. Restart the app.

---

## 9. Troubleshooting

| Symptom | Fix |
|---|---|
| `dotnet` is not recognized | Install the .NET 10 SDK and reopen the terminal |
| `NETSDK1045` / targets .NET 10 error | Your SDK is older. Install the .NET 10 SDK. |
| Build error about `Windows.Devices` | Confirm the `TargetFramework` in the .csproj is `net10.0-windows10.0.19041.0`, then `dotnet restore` |
| "No Bluetooth adapter found" | Device Manager > Bluetooth. Update or re-enable the adapter. |
| "Bluetooth is Off" | Settings > Bluetooth & devices > turn it on, then click Start scan |
| Scanner stops with `RadioNotAvailable` | Bluetooth was turned off or the adapter reset. Turn it on and click Start scan. |
| Radar empty but Bluetooth on | Toggle Bluetooth off and on, restart the app, and confirm `MinRssi` is -100 in settings.json |
| Very few devices | Normal in a quiet house. Phones advertise more when the screen is on. |
| Distances look wrong | Calibrate `DefaultRssiAt1m` and `PathLossExponent` (section 5) |
| No beep in Finder | Some laptops route `Console.Beep` to a muted device. Check the volume mixer. |
| App closed unexpectedly | Read `%LOCALAPPDATA%\BluetoothRadar\error.log` |

Corporate laptops: device policy can block Bluetooth scanning for desktop apps. Test on a personal machine if results are empty.

---

## 10. Project layout

```
BluetoothRadar.csproj      net10.0-windows10.0.19041.0, WPF, no NuGet packages
App.xaml(.cs)              startup, theme, crash logging
app.manifest               per-monitor DPI, Windows 10/11
Core\                      platform-neutral logic
  Models.cs                AdvertisementInfo, DeviceTag, Snapshot, AppSettings
  AdvertisementDecoder.cs  Apple, Microsoft, Google, Tile, SmartTag, Eddystone decoding; fingerprint
  CompanyIds.cs            SIG company names (+ optional YAML)
  SignalMath.cs            Kalman filter, distance estimate
  DeviceViewModel.cs       live state per device
  DeviceRegistry.cs        device table, tag relinking
  TrackerDetector.cs       tracker rules
  DataStore.cs             JSON files, CSV/JSON export
Services\                  Windows Bluetooth
  BleScanner.cs            BluetoothLEAdvertisementWatcher (active scan)
  ClassicScanner.cs        DeviceWatcher on Classic Bluetooth endpoints
  BluetoothStatus.cs       adapter and radio checks
UI\                        WPF
  MainWindow.xaml(.cs)     main window
  RadarControl.cs          radar drawn with DrawingContext
  FinderWindow.xaml(.cs)   hot/cold finder with audio
  TagWindow.xaml(.cs)      tag editor
  Theme.xaml, Converters.cs
```

### Ideas for the next version

- Snapshot compare view (what is new, what left, what moved between locations)
- SQLite storage once snapshot history grows large
- Optional GATT "probe" for your own devices only (read Device Information service)
- Tray mode with Windows toast alerts for new trackers
- Extended advertising (Bluetooth 5) on Windows 11

---

## 11. Legal and privacy

Receiving public Bluetooth advertisements is legal in the US. The data you collect can still identify other people's devices, so keep snapshots private and do not use the app to track anyone. All data stays on your PC.
