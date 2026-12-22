<div align="center">

<img src="engine/logo.svg" width="58" alt="">

# LinkGauge

**Internet quality, live traffic and Wi-Fi signal in one Windows widget.**

[Download for Windows x64](https://github.com/MiladRv/linkgauge/releases/latest) · [Build from source](#build-from-source) · [Router setup](#optional-router-integrations) · [Privacy](#privacy-and-network-traffic)

<img src="docs/widget.png" width="600" alt="Four example widgets with green, yellow and orange quality gauges, network names, latency, jitter and live transfer rates.">

<sub>Four sample readings rendered by the Windows widget using simulated networks.</sub>

</div>

## Get started

1. On **Windows 10 or 11 x64**, download **LinkGauge-Setup.exe** from [Releases](https://github.com/MiladRv/linkgauge/releases/latest). The installer is unsigned. You can verify the checksum below or build it yourself.
2. Run the installer for your Windows account. The app uses .NET Framework 4.8 and the [Microsoft Edge WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/). Python is included.
3. Right-click the tray icon and select **Show Internet Widget**. Allow a few checks for the chart to fill. Drag the widget to move it, double-click to open the dashboard, or right-click for options.

Start with any working internet connection, including a phone hotspot. **The quality gauge works without a router login.** Router features depend on what your hardware exposes.

<details>
<summary>Verify a download in PowerShell</summary>

Save the installer and `SHA256SUMS.txt` from the same release in one folder. From that folder, run the following. A matching download prints `True`.

```powershell
(Get-FileHash .\LinkGauge-Setup.exe -Algorithm SHA256).Hash -eq ((Get-Content .\SHA256SUMS.txt -First 1) -split '\s+')[0]
```

A checksum checks file integrity. It does not establish who signed a file.

</details>

## Read the widget

| Reading | Meaning |
| --- | --- |
| **Quality** | A 0–100 score based on the weakest available measure of latency, jitter and failed checks. Higher is better. A dash means a current score is unavailable. |
| **Ping / TCP** | Round-trip latency in milliseconds. TCP connection timing is a fallback when ICMP is unavailable. |
| **Jitter / Failed checks** | Variation between comparable readings and the percentage of unsuccessful checks over the last five minutes. A failed check means all available probes failed. |
| **Download / Upload** | Current traffic, refreshed about every two seconds while the widget is visible. **PC** indicates this computer's adapter, including local traffic. With compatible WAN counters the rates can cover the whole network. |
| **Wi-Fi %** | Signal between the PC and the access point. A phone hotspot can show 100% Wi-Fi while its cellular connection is struggling. |

A quiet connection can show **0 Kbps** and still score **95/100**. Use **Speed Test** to actively measure throughput. Each run transfers about **5.5 MB** plus protocol overhead.

### Everyday controls

- **Open Dashboard** for connection history, alerts, weekly reports, raw CSV export and print or PDF output. Reports only cover periods when monitoring was running.
- **Pause Monitoring** suspends checks. Closing the dashboard leaves the monitor in the tray. **Exit** stops the application.
- **Run at Sign-in** is enabled on first install. Toggle it from the tray menu. The installer does not create a system service.
- **Reset Widget Position** brings the widget back after a display change. Opening the app again brings up the existing instance.

## Optional router integrations

**Want support for a different router?** Use [LinkGauge Router Info](tools/router-info/) on a Windows PC connected to it. The portable tool previews a short report that you can edit and save without installing LinkGauge or signing in. Review the text before sharing it.

| Connection | What to expect |
| --- | --- |
| Hotspot, Ethernet or Wi-Fi | Quality checks, history and adapter rates when Windows exposes a supported adapter. Gateway detection uses the local landing page and UPnP. |
| Compatible UPnP gateway | WAN throughput if the gateway provides usable byte counters. Otherwise look for **PC**. |
| [TP-Link Archer C20](#use-an-archer-c20) | Automatic model detection, WAN service indicators, session traffic, a private router window and shortcuts for compatible English menus. |
| TP-Link TL-WR840N | Opt-in home profile with device tables, observed WAN usage, quota alerts and shortcuts to router settings. Per-device counters require the router's Traffic Statistics feature. |
| Irancell modem with compatible dashboard | Select **Router → Connect modem** and sign in inside the app. Model, cellular metrics and DHCP leases depend on firmware and the dashboard layout. |
| HP LaserJet M125nw | Optional status, page count and toner estimate on a configured TP-Link network. Missing readings display a dash. |

A DHCP lease may remain after a device disconnects. Recorded usage is an estimate and may differ from an ISP bill. The application never installs router firmware.

### Use an Archer C20

1. Connect to the C20 by Wi-Fi or Ethernet. It must be the PC's active IPv4 gateway. LinkGauge recognizes **Archer_C20** and **Archer C20**. Keep `router.txt` reserved for a TL-WR840N.
2. Open **Router**. Check the gateway, WAN services and traffic source. If the router advertises UPnP services but returns no usable byte counters, rates fall back to the PC adapter. An advertised **UPnP model number** such as `5.0` does not establish the hardware or firmware version.
3. On a trusted network, select **Open router** and sign in directly to the local HTTP page. LinkGauge opens a private WebView2 window and does not store an Archer password or use saved credentials from another router. Open **Status** to pick up explicitly labeled versions on compatible pages.
4. Use **Router → Router settings** for dual band, wireless, guest network, DHCP reservations, access control and other shortcuts. Changes require your action on the router's own page. If a menu differs, navigate manually.
5. Choose **Devices → Open DHCP clients** or **Open statistics**. Leave the chosen table open for a few seconds. The app reads visible English tables with recognizable headers. A DHCP lease does not prove that a device is online. Statistics must be available on the router for totals to appear.

The Archer adapter is experimental. Menu names follow [TP-Link's example C20 router-mode guide](https://www.tp-link.com/us/user-guides/Archer-C20_V5/chapter-4-configure-the-router-as-a-standard-wireless-router). Regional firmware, access-point mode and other layouts can differ. The integration was tested with simulated descriptions and pages. An actual C20 sign-in and device sync still need confirmation.

Only the displayed table refreshes. Client rows expire after 100 seconds and are cleared on disconnect or a network change. C20 data stays separate from the TL-WR840N device history, monthly usage, printer and phone sharing features.

### Set up a TL-WR840N at 192.168.1.1

1. Start LinkGauge once, then **Exit** via the tray. In File Explorer, open `%LOCALAPPDATA%\LinkGauge\3\data`.
2. Create `router.txt` with one line containing **your router's LAN MAC address** as shown in its status page. Use six hexadecimal pairs separated by hyphens or colons. Do not enter a Wi-Fi password, a WAN MAC or a serial number.
3. Optionally create `printer.txt` containing the printer's IPv4 address on the same subnet (`192.168.1.2` through `192.168.1.254`). A DHCP reservation keeps that address stable.
4. Restart LinkGauge. Open **Devices** and select **Show TP-Link & sync**. Sign in locally if prompted. Missing or invalid settings leave the corresponding integration off.

Only configure devices and networks you manage. Router pages differ across hardware revisions and firmware. Matching a MAC address helps select a profile and does not authenticate the router.

## Privacy and network traffic

- The desktop dashboard listens on `127.0.0.1:8875`. Local software can access it. Measurements, device names, settings and SQLite history live under `%LOCALAPPDATA%\LinkGauge\3\data`. The app keeps up to 45 days of quality history and 90 days of device presence events.
- Connectivity checks normally run every 10 seconds. Targets include `1.1.1.1`, `8.8.8.8`, `www.microsoft.com` and `www.cloudflare.com`. The optional speed test sends synthetic data to `speed.cloudflare.com` over HTTPS. The app also queries the local gateway and uses SSDP discovery.
- Automatic router sign-in is optional. Saved credentials use Windows DPAPI for the current account. Supported router interfaces use **unencrypted HTTP**. Only use sign-in on a trusted private network.
- **Phone Access** opens a read-only HTTP view on port `8876` on a configured home network. Anyone with the link and network access can view the dashboard. Keep the link private. It expires after 30 minutes or when the sharing window closes. Never forward this port to the internet.
- Uninstall from **Settings → Apps**. History and settings are retained. To remove remaining local data, review and delete the app's own `%LOCALAPPDATA%\LinkGauge` folder after uninstalling.

## Build from source

Use a Windows x64 machine with Windows PowerShell 5.1 or PowerShell 7, .NET Framework 4.8 and Git. Install Node.js 22 or newer for the optional tests. No system Python or npm packages are required.

```powershell
git clone https://github.com/MiladRv/linkgauge.git
cd linkgauge
.\build.ps1 -Test
```

Omit `-Test` for a build without Node.js. The script checks the SHA-256 hashes of the embedded Python 3.12.10 package and WebView2 SDK 1.0.3405.78, caches them in `.cache`, and stages a fresh application under `build`. It writes `dist\LinkGauge-Setup.exe` and `dist\SHA256SUMS.txt` without running the installer.

| Directory | Contents |
| --- | --- |
| [desktop](desktop/) | C# WinForms shell, native widget, WebView2 hosts and installer |
| [engine](engine/) | Python measurement engine, SQLite history, local server and dashboard UI |
| [engine/router](engine/router/) | Adapters for supported router dashboards |
| [tests](tests/) | Synthetic widget rendering, score checks, profiles and dashboard templates |

## Troubleshooting

- **Wi-Fi signal is missing** — Check that Windows exposes the active Wi-Fi interface and permits access to network information. Ethernet connections have no Wi-Fi percentage.
- **No device list** — Check the gateway model, firmware, optional profile and router sign-in. A generic hotspot may provide no device table.
- **Dashboard will not open** — Check WebView2, choose **Restart Monitor** from the tray, and verify that another program is not using port 8875.
- **Throughput looks different from your speed test** — Check the **PC** indicator and the selected adapter. A VPN can change the route and which counters are available.

## Contributing and license

See [CONTRIBUTING.md](CONTRIBUTING.md) for tests and privacy guidelines. Please remove identifying network information from bug reports and screenshots.

LinkGauge is released under the [MIT License](LICENSE). The packaged Python runtime and Microsoft WebView2 components retain their own license and notice files.
