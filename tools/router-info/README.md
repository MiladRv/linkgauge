# LinkGauge Router Info

[Download the portable Windows EXE](https://github.com/MiladRv/linkgauge/releases/download/router-info-v1.0.0/LinkGauge-RouterInfo.exe) · [Release and checksum](https://github.com/MiladRv/linkgauge/releases/tag/router-info-v1.0.0)

A small, standalone console tool for requesting support for a home router. It works on Windows 10 and 11 with .NET Framework 4.8. No installer, administrator rights, LinkGauge app or router password required. The executable is unsigned.

## Create a report

1. Connect your Windows PC directly to the Wi-Fi or Ethernet network of a router you own or have permission to check.
2. Open **LinkGauge-RouterInfo.exe**. Press **Enter** for an automatic check or type **M** and press Enter for manual entry without network requests.
3. Review the preview. **E** lets you enter missing information from the device label or Status page and choose an internet type. Press Enter to keep a field or type a single hyphen to clear it. **G** toggles inclusion of the private gateway address, which is hidden by default.
4. Type **S** and press Enter to save the preview beside the executable, with the Desktop as a fallback. **Q** exits without saving. No report is uploaded.
5. Open the saved `LinkGauge-Router-*.txt` and check it before sharing. Share only the reviewed text. Leave out passwords, serial numbers, account details, network names and identifying addresses.

### Example

```text
LinkGauge Router Info 1.0
--------------------------------------------
Manufacturer          Sample Labs
Model                 Demo-100
Hardware revision     A1
Firmware              Unknown
Internet type         Fiber
PC connection         Wi-Fi
HTTP home page        Available
UPnP gateway          Available
WAN common interface  Advertised
WAN IP/PPP service    Not advertised
```

## What the check does

- Looks up the Windows IPv4 route without sending traffic to the internet. Only a private, on-link Wi-Fi or Ethernet gateway is eligible.
- Sends one standard local SSDP discovery message for UPnP Internet Gateway Devices, accepts only replies from the selected gateway and reads at most one advertised HTTP XML description on that same IP.
- Reads the gateway's public HTTP home page. It does not follow redirects, execute page scripts, send credentials or change settings.
- Extracts selected product fields and two advertised service indicators. It does not export raw responses, connected client lists, SSIDs, MAC addresses or serial number fields. The router supplies the text and automatic filters can miss identifying details, so always review the preview.

**Unknown** is normal when a router requires sign-in or publishes limited information. VPNs, mesh nodes, mobile hotspots and virtual interfaces may select a different gateway than intended. Use manual entry if necessary. A UPnP model number may differ from the hardware revision. An advertised service does not guarantee working traffic counters. Do not enable UPnP just to run this tool.

## Build and test

From the repository root on Windows x64, run the following in PowerShell.

```powershell
.\tools\router-info\build.ps1 -Test
```

The build uses the .NET Framework C# compiler and the project's icon generator. No downloads are needed. The tests use synthetic data and exercise manual export without contacting a router. The executable and checksum appear in `dist\router-info`. The main desktop installer does not include this separate tool.
