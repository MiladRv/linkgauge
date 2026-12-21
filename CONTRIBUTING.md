# Contributing to LinkGauge

Small, focused changes are welcome. For a new modem adapter, describe the model, region, firmware family and the fields available on its dashboard. Use synthetic examples so others can reproduce your results without the hardware.

## Before opening a pull request

1. Fork the repository and work on a branch. Follow the [build instructions](README.md#build-from-source).
2. Run `.\build.ps1 -Test` from the repository root on Windows x64 with Node.js 22+. The script runs the native widget checks, embedded Python tests and JavaScript tests, then builds the installer.
3. When changing quality thresholds, update both the native widget and dashboard. Check stale samples, missing values, offline transitions and switching between Wi-Fi and Ethernet.
4. For UI changes, include a synthetic screenshot if useful. The widget test writes `qa-render.png` under the new build directory. Review it before updating `docs/widget.png`.
5. Update relevant documentation. Include test results and any hardware-specific limitations in the pull request.

## Protect personal data

- Never commit a running profile, router backup, database, logs, browser storage, session links, credentials, compiled apps or network captures.
- Remove SSIDs, public IPs, device identifiers, serial numbers and real device names from examples, screenshots and issue reports.
- Keep credential storage opt-in. Make device-specific behavior conditional on the user's local settings and preserve support for generic networks.
- Report a problem with the relevant Windows version, app version, connection type, reproduction steps, expected result and actual result. Avoid disclosing sensitive details in public issues.

## Release checklist for maintainers

Build from a clean checkout and run the tests. Review the staged source, documentation, dependency pins, license files and packaged file list. Create a version tag for the tested commit and attach the matching installer and SHA-256 file to its GitHub release. Keep build products out of Git history.
