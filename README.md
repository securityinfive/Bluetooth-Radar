# Bluetooth-Radar
Bluetooth Radar is a Windows app that listens for nearby Bluetooth devices and plots them on a live radar, so you can find lost gear, spot unknown trackers following you, and save snapshots of every device around you.

# Bluetooth Radar: User Guide
 
Version 0.1.0 · Windows 10 (2004+) and Windows 11
 
Bluetooth Radar shows the Bluetooth devices around your laptop on a radar screen. Closer, stronger devices appear bigger and nearer the center. Use it to:
 
- Find lost items: phones, earbuds, headsets, keys with a tracker tag
- Spot unknown trackers (AirTag, Tile, SmartTag, Google Find My tags) that may be following you
- Save a snapshot of every device nearby, with all the data Bluetooth reveals
 
The app only listens. It never connects to, pairs with, or sends anything to another device. All data stays on your PC.
 
---
 
## 1. Requirements
 
- Windows 10 version 2004 or newer, or Windows 11, 64-bit
- A Bluetooth 4.0 or newer adapter (built into nearly every laptop since 2015, or a USB dongle)
- Bluetooth turned on: Settings > Bluetooth & devices > Bluetooth = On
 
No .NET install, no admin rights, no internet connection needed.
 
---
 
## 2. Install and run
 
1. Copy `BluetoothRadar.exe` to any folder, for example `C:\Tools\BluetoothRadar\`.
2. Double-click it.
3. First launch only: if Windows shows "Windows protected your PC", click **More info**, then **Run anyway**. This appears because the exe is not code-signed.
4. Optional: right-click the exe > **Pin to Start** or **Pin to taskbar**.
 
Scanning starts automatically. Devices begin appearing within a few seconds.
 
To update, replace the exe with the new one. Your tags, settings and snapshots carry over.
 
To uninstall, delete the exe and the folder `%LOCALAPPDATA%\BluetoothRadar`.
 
---
 
## 3. First-time setup (5 minutes)
 
Do these two things before relying on the app.
 
### Mark your own trackers as yours
 
Your own AirTags, Tiles and SmartTags look exactly like a stranger's. If you skip this step, they trigger a tracker alert after 10 minutes.
 
1. Find each of your tags in the list (the Trackers filter helps).
2. Select it, click **Edit tag and notes**, name it ("Car keys"), check **This is mine**, and click **Save**.
 
Do the same for your phone, earbuds, watch and other gear so they show green and are easy to find later.
 
### Calibrate distance
 
Distance comes from signal strength, and every laptop and room is different.
 
1. Hold your phone exactly 1 meter (about 3 feet) from the laptop, in open air.
2. Wait 10 seconds, then read its RSSI number in the device list (for example, -62).
3. Close the app.
4. Open `%LOCALAPPDATA%\BluetoothRadar\settings.json` in Notepad.
5. Set `"DefaultRssiAt1m"` to your number (for example `-62`) and save.
6. Reopen the app.
 
If distances still read too far, lower `PathLossExponent` (try 2.3). If they read too close, raise it (try 3.0).
 
---
 
## 4. The screen
 
### Header
 
| Control | What it does |
|---|---|
| Status line | Scan state, devices nearby now, devices seen this session, current location |
| Location | Label stamped on snapshots (Home, Office, Car). Change it when you move. |
| Pause scan / Start scan | Stops or resumes listening |
| Finder mode | Opens the hot/cold finder for the selected device |
| Export CSV / Export JSON | Saves every device seen this session |
| Data folder | Opens the folder where the app keeps its files |
| Take snapshot | Saves every device heard in the last 45 seconds |
 
### Radar
 
- Your laptop sits at the center.
- Rings mark about 1, 3, 10 and 20 meters.
- Bigger dot = stronger signal.
- Dots fade when a device goes quiet and disappear after 45 seconds of silence.
- Click a dot to see its details.
- Filter chips: All, Tagged, Unknown, Watching, Trackers.
- Search box: matches name, tag, notes, maker, kind or address.
- All labels: shows a name on every dot. By default only the 8 strongest, your tagged devices, and trackers get labels.
 
Colors:
 
| Color | Meaning |
|---|---|
| Green | Tagged or marked as mine |
| Gray | Unknown |
| Amber | On your watch list |
| Red | Possible tracker (see section 6) |
 
The angle of a dot is not real. A single laptop antenna cannot tell direction, so each device gets a fixed position around the circle. Only the distance from the center means something.
 
### Details panel
 
| Field | Meaning |
|---|---|
| Signal | Latest reading in dBm. -40 is very close, -70 is across a room, -90 is far or behind walls. |
| Est. distance | Rough estimate in meters |
| Trend | Closer, Farther or Steady over the last 10 to 20 seconds |
| Signal graph | Smoothed signal over the last 5 minutes |
| Address / Address type | Bluetooth address and whether it is fixed or rotates for privacy |
| Services | What the device advertises (for example, HID for a mouse, Tile, Fast Pair) |
| Manufacturer data | Raw bytes the device broadcasts, with the maker name |
| Decoded | What the app recognized (for example, "Apple Find My (offline finding)") |
| Snapshot history | How many saved snapshots include it, and at which locations |
| Fingerprint | ID the app uses to follow a device across address changes |
 
Buttons: **Find this device**, **Edit tag and notes**, **Mark as mine**, **Add to watch list**, **Copy details as JSON**.
 
### Device list
 
Every device seen since the app started, sorted strongest first. Click a row to select it. Drag the bar above the list to resize it.
 
---
 
## 5. Find a lost item
 
1. Make sure the item can broadcast:
   - Phone: Bluetooth on. A lit screen helps.
   - Earbuds: take them out of the case. Earbuds in a closed case, or connected to your phone, often go silent.
   - Tracker tags: always broadcast while the battery is good.
2. Select the item on the radar or in the list.
3. Click **Find this device**.
4. Walk around with the laptop and watch the number:
   - The number rises (toward -40) as you get closer.
   - Beeps speed up as you get closer.
   - Very close / Close / Warmer / Far appears in color.
5. Turn slowly in place. Your body blocks signal, so the reading drops when you face away from the item.
 
A reading above about -55 dBm usually means the item is within 1 to 2 meters.
 
---
 
## 6. Unwanted tracker detection
 
A device turns red and the alert banner appears when all three are true:
 
1. It matches a known tracker format: Apple Find My (AirTag or a separated Find My device), Tile, Samsung SmartTag, or a Google Find My Device network tag.
2. You have not marked it as yours.
3. Either it has stayed near you for 10 minutes or more, or it appears in snapshots taken at 2 or more different locations.
 
Rule 3 works best with snapshots. A laptop sits still most of the time, so get in the habit of this:
 
1. Set the Location box when you arrive somewhere (Home, Office, Gym, Car).
2. Click **Take snapshot**.
 
A tag that shows up at home, at the office and in your car is worth investigating.
 
### If you find a tracker you did not place
 
- Select it and click **Find this device** to locate it physically.
- Most trackers can be identified by holding an NFC phone against them.
- If you believe someone is tracking you, contact local law enforcement before you remove or disable it. The device may be evidence.
 
Your phone also runs its own unknown-tracker alerts (iPhone and Android). Bluetooth Radar adds a second view on your laptop.
 
---
 
## 7. Snapshots and exports
 
### Snapshot
 
Saves every device heard in the last 45 seconds, with all fields, to:
 
```
%LOCALAPPDATA%\BluetoothRadar\snapshots\snapshot-<date>-<time>-<location>.json
```
 
### Export
 
- **Export CSV**: opens in Excel. One row per device seen this session.
- **Export JSON**: the same data in a structured format.
- Default folder: `%LOCALAPPDATA%\BluetoothRadar\exports\`
 
Fields include address, address type, name, tag, maker, kind, tracker type, status, raw and smoothed signal, estimated distance, TX power, services, manufacturer data, decoded notes, fingerprint, and first and last seen times.
 
Snapshots and exports identify other people's devices. Keep them private.
 
---
 
## 8. Settings
 
Edit `%LOCALAPPDATA%\BluetoothRadar\settings.json` with Notepad while the app is closed.
 
| Setting | Default | What it controls |
|---|---|---|
| `Location` | Home | Last location label used |
| `PathLossExponent` | 2.7 | Distance model. 2.0 open room, 2.5 to 3.0 typical house, 3.5+ through walls |
| `DefaultRssiAt1m` | -59 | Expected signal at 1 meter. Calibrate this (section 3). |
| `RadarStaleSeconds` | 45 | Seconds of silence before a dot leaves the radar |
| `TrackerPresenceMinutes` | 10 | Minutes near you before an unknown tracker is flagged |
| `TrackerLocationThreshold` | 2 | Snapshot locations before an unknown tracker is flagged |
| `ShowAllLabels` | false | Label every dot |
| `MinRssi` | -100 | Ignore devices weaker than this. Set to -85 to hide distant clutter. |
 
Delete `settings.json` to restore defaults.
 
---
 
## 9. Where your data lives
 
```
%LOCALAPPDATA%\BluetoothRadar\
    settings.json   settings
    tags.json       your names, notes, "mine" and watch flags
    snapshots\      one file per snapshot
    exports\        default export folder
    error.log       created only if the app hits an error
```
 
Paste `%LOCALAPPDATA%\BluetoothRadar` into the File Explorer address bar, or click **Data folder** in the app.
 
Back up `tags.json` and `snapshots\` to keep your history when you move to a new PC.
 
---
 
## 10. What to expect
 
- **Distance is an estimate.** Expect 1 to 3 meters of error up close, more past 10 meters, through walls, or near metal and people.
- **Direction is not available.** Use Finder mode and walk.
- **Phones and earbuds change their address** about every 15 minutes for privacy. The app follows them by fingerprint and moves your tag to the new address automatically ("tag auto-relinked" appears in Flags). With two identical models nearby, it skips the relink rather than guess, and you may need to re-tag.
- **Classic Bluetooth devices** (older headsets, car kits, TVs) refresh every 30 seconds. Windows often gives no signal reading for them, so many show in the list but not on the radar.
- **Silent devices are invisible.** Anything off, asleep, or connected without advertising will not appear.
- **Quiet areas are normal.** A house may show 5 to 15 devices; an office or coffee shop can show 100+.
 
---
 
## 11. Troubleshooting
 
| Problem | Fix |
|---|---|
| "No Bluetooth adapter found" | Device Manager > Bluetooth: enable or update the adapter, or plug in a USB Bluetooth dongle |
| "Bluetooth is Off" | Settings > Bluetooth & devices > turn on, then click **Start scan** |
| Scanner stopped (RadioNotAvailable) | Bluetooth turned off or the adapter reset. Turn it on and click **Start scan**. |
| Radar stays empty | Toggle Bluetooth off and on, restart the app, check `MinRssi` is -100 |
| Very few devices | Normal at home. Phones advertise more with the screen on. |
| My own tracker shows red | Select it > **Mark as mine** |
| My tag moved to the wrong device | Remove the tag from the wrong device and re-tag the right one |
| Distances look wrong | Calibrate (section 3) |
| No beep in Finder mode | Check the Windows volume mixer and that sound is not muted |
| SmartScreen blocks the exe | More info > Run anyway |
| Work laptop shows nothing | Company policy may block Bluetooth scanning. Try a personal PC. |
| App closes or shows an error | Send `%LOCALAPPDATA%\BluetoothRadar\error.log` with a description of what you were doing |
 
---
 
## 12. Privacy and legal
 
- The app receives public Bluetooth broadcasts. It does not connect to or interfere with any device.
- Receiving these broadcasts is legal in the US. Laws vary elsewhere.
- Do not use the app to track, follow or monitor another person.
- Nothing leaves your PC. There is no account, telemetry or cloud sync.
 
