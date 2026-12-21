# LinkGauge Router Info

[Download the portable Windows EXE](https://github.com/MiladRv/linkgauge/releases/download/router-info-v1.1.0/LinkGauge-RouterInfo.exe) · [Release and checksum](https://github.com/MiladRv/linkgauge/releases/tag/router-info-v1.1.0)

A small, standalone console tool for requesting support for a home router. It works on Windows 10 and 11 with .NET Framework 4.8. No installer, administrator rights, LinkGauge app or router password required. The executable is unsigned.

## Create a report

1. Connect your Windows PC directly to the Wi-Fi or Ethernet network of a router you own or have permission to check.
2. Open **LinkGauge-RouterInfo.exe**. Press **Enter** for an automatic check or type **M** and press Enter for manual entry without network requests.
3. Review the preview. If a version is missing, use **P** to [import version rows](#import-version-rows). **E** edits other fields and lets you choose the internet type. Press Enter to keep a field or type a single hyphen to clear it. **G** toggles inclusion of the private gateway address, which is hidden by default.
4. Type **S** and press Enter to save the preview beside the executable, with the Desktop as a fallback. **Q** exits without saving. No report is uploaded.
5. Open the saved `LinkGauge-Router-*.txt` and check it before sharing. Share only the reviewed text. Leave out passwords, serial numbers, account details, network names and identifying addresses.

## Import version rows

The automatic check looks for explicit hardware and firmware labels in the public HTTP page and the gateway's UPnP description. Some routers show them only on **Status** or **Device Information** after you sign in through your usual browser.

1. Copy the **two version rows with their labels** using **Ctrl+C**. If the values are difficult to select, use **Win+Shift+S** to crop just those rows. Keep passwords, serial numbers and other fields out of the selection.
2. In Router Info, type **P** and press **Enter**. The program reads the clipboard once, on request. Text works with common English and Persian labels. For images it uses local Windows OCR, which depends on installed language support.
3. Compare the extracted values with the original. OCR can confuse similar letters and digits. Type **Y** and press **Enter** to apply what was found, or **N** to discard. Importing one field leaves the other unchanged.
4. Press **S** and **Enter** to save the reviewed report. You only need to share the TXT file.

The app does not open a browser session, watch the clipboard, take screenshots, upload content or write the source text or image to disk. Windows clipboard history, sync and Snipping Tool autosave follow your own Windows settings. If an image is unclear, prefer copied text. Keep unknown values blank instead of inferring a hardware revision from a model number.

### Example

```text
LinkGauge Router Info 1.1
--------------------------------------------
Manufacturer          Sample Labs
Model                 Demo-100
Hardware revision     A1
Firmware              1.2.3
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

The build uses the .NET Framework C# compiler, Windows metadata and the project's icon generator. No downloads are needed. The tests use synthetic data and exercise parsing and export without contacting a router or touching the clipboard. Use the optional **-TestOcr** switch to also test an in-memory image on a machine with English Windows OCR available. The executable and checksum appear in `dist\router-info`. The main desktop installer does not include this separate tool.
