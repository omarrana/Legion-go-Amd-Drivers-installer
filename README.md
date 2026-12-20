
# Legion Go AMD Driver Installer (GUI)

A Windows GUI that installs the **official AMD Adrenalin driver** on Lenovo Legion handhelds and addresses the **Code 43** error caused by the GPU missing from the driver's `amdgcf.dat` allow-list.

The application wraps an embedded PowerShell script and provides installation progress and live logging.

If this project helped you, you can [buy me a coffee via PayPal](https://www.paypal.me/omarrana652).

## Supported Devices

| Device | Status |
|---|---|
| Legion Go 2 (Z2 Extreme) | Working |
| Legion Go (Z1 / Z1 Extreme) | Reported working |
| Legion Go S (Z2 Go) | Untested |

The device is automatically detected using the BIOS model and AMD GPU ID. Manual selection is also available.

## Features

- Automatic GPU and device detection.
- Installed AMD graphics driver version detection.
- Automatic AMD driver update checks.
- Download official AMD Adrenalin installers.
- Automatic GitHub application update checks.
- AMD digital signature verification.
- GPU compatibility patch to address Code 43.
- Backup and restore functionality.
- Optional AMD Software installation.
- Live installation progress and logging.

## Handheld-friendly interface

Version 1.0.4 introduces a completely redesigned, Legion-inspired command center: a graphite gaming theme, red actions, cyan status labels, larger touch controls, and separate **Install**, **Updates**, and **Activity** views. The application opens maximized and scales the whole dashboard proportionally to the actual available window size rather than relying on fixed-height DPI-scaled rows. The progress bar and Install/Cancel actions stay visible. The AMD release picker uses the same scalable layout.

## Installation
https://youtu.be/cJt9rMV_WdU?is=Q5Ss15IQCmKhGRpH

1. Download `LegionGo2-Installer.exe` from [GitHub Releases](https://github.com/omarrana/Legion-go-Amd-Drivers-installer/releases).
2. Run the application as Administrator.
3. Select an existing AMD installer using **Browse**, or download one using **AMD releases**.
4. Click **Install**.
5. Restart Windows.

No AMD driver files are distributed within this repository.

## Automatic Updates

The application automatically checks the following on startup:

- Installed AMD graphics driver version.
- Latest available AMD Adrenalin release.
- Latest stable application release on GitHub.

The **Check updates** button allows you to repeat these checks manually.

Driver packages are downloaded directly from AMD and digitally verified. Application updates are verified using the SHA-256 digest provided by GitHub.

Updates are not installed automatically without user interaction.

The AMD release list is obtained from the RX 9070 XT driver pages. Availability of a driver does not guarantee compatibility with every handheld device.

## Build from Source

No additional SDK is required. The application uses the Windows .NET Framework compiler.

Run:

`Build-And-Start-GUI.cmd`

GitHub Actions automatically builds and tests the application. Versioned release tags, such as `v1.0.0`, trigger the release workflow.

## Troubleshooting

- **Code 43:** Restart Windows after installation.
- **Unsupported GPU:** The selected AMD driver may not contain the required GPU entry.
- **Restore original driver:** Use the Revert option or Windows Device Manager.
- **Download failure:** Download the official AMD installer manually and select it using Browse.

Installation logs:

`C:\ProgramData\LegionGo2-ForceBind\last-run.log`

## Acknowledgments and Credits

Special thanks to **DontDoMuch** and the contributors of the original **LeGo AMD Graphics Driver Toolkit** for their valuable work and contributions to the Legion Go community.

Original projects:

- [LeGo AMD Graphics Driver Toolkit](https://github.com/DontDoMuch/LeGo1-graphic-driver-toolkit)
- [BYOF Finesse](https://github.com/DontDoMuch/Finesse)

The original LeGo AMD Graphics Driver Toolkit is distributed under the MIT License.

**Copyright (c) 2026 LeGo AMD Driver Toolkit contributors**

The original toolkit's license is available [here](https://github.com/DontDoMuch/LeGo1-graphic-driver-toolkit/blob/main/LICENSE).

This independently maintained project aims to contribute to the Legion Go community by improving accessibility, driver installation, and update management while respecting applicable third-party licenses and contributions.

## Disclaimer

This is an unofficial community project and is not affiliated with or endorsed by AMD, Lenovo, DontDoMuch, or BYOF Finesse.

Modifying graphics drivers may cause compatibility or stability issues. Create a system restore point before installation and use this software at your own risk.

## License

This project's original contributions are distributed under the [MIT License](LICENSE). Incorporated third-party code remains subject to its applicable original license terms.
