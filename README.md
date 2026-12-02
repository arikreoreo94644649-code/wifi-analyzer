# Yukue Wi-Fi Analyzer

An open-source Wi-Fi analyzer for Windows and Android.
It shows the wireless networks around you, how they overlap on each channel, and which channel is least crowded.

## Features

- List of nearby access points: SSID, BSSID, vendor, signal strength, channel, channel width, Wi-Fi standard and encryption type
- Channel overlap graph (2.4 / 5 / 6 GHz) and signal history graph
- Channel congestion rating with a suggestion for the least crowded channel
- Beacon information: number of spatial streams (MIMO), theoretical maximum PHY rate, BSS Load
  (connected stations and channel utilization), 802.11k/v/r, PMF, Wi-Fi 6/7 capabilities
- Details of the current connection and of the device's own Wi-Fi adapter
- CSV export (Windows)

The app only reads information that the operating system's Wi-Fi API already provides
(scan results and the information elements of received beacons).
It does not connect to, probe, or test any network.

## Download

Download `WifiAnalyzer.exe` from the [Releases](https://github.com/arikreoreo94644649-code/wifi-analyzer/releases) page.
No installation is needed. It runs on Windows 10 and 11 with the built-in .NET Framework 4.8.

On Windows 11, turn on **Settings > Privacy & security > Location > Let desktop apps access your location**.
Windows requires this permission for any app that reads Wi-Fi scan results.
The app does not use your location.

To uninstall, delete `WifiAnalyzer.exe`. The app does not store any settings or data.

## Build

Windows:

```powershell
./tools/update-oui.ps1   # generate the MAC vendor table from the public IEEE registry
windows\build.bat        # build with the .NET Framework 4.8 compiler included in Windows
```

Android:

```powershell
./tools/update-oui.ps1
./gradlew assembleDebug
```

Release binaries are built by GitHub Actions from this repository ([workflow](.github/workflows/build.yml)).

## Third-party data

MAC vendor names are generated at build time from the
[IEEE Registration Authority MA-L (OUI) registry](https://standards-oui.ieee.org/oui/oui.csv).

## Privacy policy

This program will not transfer any information to other networked systems unless specifically requested by the user or the person installing or operating it.

- Wi-Fi scan results are read from the operating system and only shown on screen. Nothing is stored or sent anywhere.
- The Windows version sends ICMP echo (ping) packets to the default gateway of the user's own network
  only when the user clicks the "gateway response" row on the connection page.
- CSV files are written only to a location chosen by the user.

## Code signing policy

Free code signing provided by [SignPath.io](https://about.signpath.io), certificate by [SignPath Foundation](https://signpath.org)

- Committers and reviewers: [arikreoreo94644649-code](https://github.com/arikreoreo94644649-code)
- Approvers: [arikreoreo94644649-code](https://github.com/arikreoreo94644649-code)

Every release is built from this repository by GitHub Actions on GitHub-hosted runners,
and every signing request is approved manually by an approver.

## License

[MIT](LICENSE)
