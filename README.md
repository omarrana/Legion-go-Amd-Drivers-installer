
<p align="center">
  <img src="logo.png" alt="Legion Go Control Center logo" width="144">
</p>

# Legion Go Control Center

An unofficial Windows control center for Lenovo Legion Go handhelds. It manages **official AMD Adrenalin drivers**, updates and the experimental **eGPU internal-display fix**, and addresses the **Code 43** error caused by the GPU missing from the driver's `amdgcf.dat` allow-list.

Formerly Legion Go AMD Driver Installer. The repository URL and `LegionGo2-Installer.exe` filename remain unchanged for compatibility with existing updates.

The application wraps an embedded PowerShell script and provides installation progress and live logging.

If this project helped you, you can [buy me a coffee via PayPal](https://www.paypal.me/omarrana652).

## What's new in v1.0.15 (device-test build)

- **Independent Custom watts:** battery/desktop, plugged-in/desktop and gaming can each select Custom with an independent wattage. Eco remains a fixed 12 W battery option. All three Lenovo power limits (SPL/SPPT/FPPT) are set to the chosen wattage; no fan, voltage or embedded-controller writes are used.
- **Verified power limits:** v1.0.14 only selected Custom, and firmware may initialize it at high default limits (e.g. 35/37/45 W). This version applies the selected limits through Lenovo WMI and requires two exact readbacks. Unsupported methods, mismatches and unexpected mode changes pause automation. Failed custom application returns to a factory preset when possible. A wattage-only manual change also pauses. Stop & restore captures/restores the original Custom triple, where supported.
- **Explicit approval:** users selecting Eco/Custom must enable manually once in this build before startup or reopening can apply custom WMI power writes. The old Eco selection migrates to fixed 12 W. Custom selection is limited to 5–35 W on Go 2 and a conservative 5–25 W on Go 1.
- Device testing is required; the actual wattage interface has not been exercised on physical hardware by CI.

## What's new in v1.0.14

- **Battery Eco mode (experimental):** choose **Eco (Custom)** in Battery / desktop. Configure Custom to 12 W on battery in Legion Space first. Control Center selects your saved Custom thermal profile (255); it does not write or verify a numeric power limit. Plugged-in and gaming choices remain the three factory presets. Unknown initial power source falls back to Quiet instead of Eco. Verify actual TDP and stability on your device.
- **Remember automatic switching:** enable monitoring once in this version. Exit only keeps the current mode and remembers that monitoring should resume on the next launch, including after safe in-app updates. Stop & restore, Exit & restore and manual/hardware pauses clear that preference. The existing independent Start with Windows option is unchanged. Each new session captures the currently active mode as its restoration baseline.

## What's new in v1.0.13

- **App update button reliability:** Update & Restart stays available while Automatic Power Mode is active, including during normal monitoring ticks. After user confirmation, the app verifies the download, waits for any in-flight power check, and safely stops/restores monitoring before replacing the executable. If a safe restore fails, the update is cancelled. Enable Automatic Power Mode again after the app restarts. Other elevated operations still take precedence.
- **Exit only:** the tray menu also offers **Exit only (keep current mode)**. It quits without restoring the previous thermal preset, stops all in-app monitoring and preserves the sign-in startup preference.

## What's new in v1.0.12

- **USB4 Boot Protection without polling:** check when Windows Update logs a restart-required event, on ordinary shutdown/restart, when opening/enabling protection, and through **Check now**. A failed shutdown check attempts to warn using Windows' shutdown screen and lets the user cancel or continue. No automatic repair. Forced or maintenance shutdowns and updates during reboot can bypass protection.

## What's new in v1.0.11

- **USB4 Boot Protection (opt-in):** monitor the six USB4 boot settings every five seconds while Control Center is running, including in the system tray. Warn if the patch is reset or cannot be verified; a separate, explicit **Repair USB4 patch** action preserves the original backup. The app checks again before requesting a Windows restart. Export a recovery guide for offline access. No automatic boot-registry writes, new services or startup tasks, and no Windows Update restrictions.

## What's new in v1.0.10

- **Automatic Power Mode reliability:** skip processes with missing or inaccessible executable-module information instead of pausing on a null reference. Unexpected failures still pause safely and the Activity log identifies the failing operation and exception.
- **App update check:** retry GitHub DNS lookup once after five seconds at startup; if resolution still fails, show a clear connectivity message. Download and integrity verification are unchanged.

## What's new in v1.0.9

- **Plugged-in and battery profiles:** Automatic Power Mode now has three configurable presets, defaulting to Quiet for desktop on battery, Balanced for desktop while plugged in, and Performance for gaming on either power source. AC changes are detected automatically; the existing game priority, cooldown, manual override protection and restore behavior remain.

## What's new in v1.0.8

- **App update notification:** a startup popup shows the installed and newer stable Control Center versions and offers to open Updates. When starting in the system tray, a Windows notification and tray menu item are used instead.

- **Windows setup:** install to Program Files, with Start menu and optional desktop shortcuts and a standard Windows uninstaller. The portable EXE remains available.
- **Automatic Power Mode (experimental):** switch the Lenovo firmware thermal preset on the first detected game (one-second polling), and return to the desktop preset after a 12-second cooldown. Intended for Legion Go 1 and Go 2.
- **System tray:** close or minimize the window while monitoring to keep it running; double-click the tray icon to reopen, or choose **Exit & restore** to stop and quit.
- **Start monitoring with Windows (opt-in):** launch the monitor at sign-in to the current Windows account from a protected Program Files installation. Uncheck to remove the task. When switching from an older portable copy, check the option and confirm moving its verified startup task to the installed executable.

## What's new in v1.0.7

- **USB4 Windows boot fix (experimental):** a separate opt-in control in the eGPU view for handhelds using an external USB4 Windows SSD. Saves original driver startup settings before applying the community workaround, provides a restore action, and asks before restarting Windows.
- **NVIDIA eGPU Code 43 fix (experimental):** detect and select a connected NVIDIA display adapter, apply the per-adapter registry workaround, or restore its saved value.
- Existing AMD driver updates, in-place application updates and the eGPU display helper are unchanged.

## What's new in v1.0.6

- **Buy me a coffee:** the optional PayPal support button is now visible on every page in the main sidebar.
- **Update & Restart:** after confirmation, the portable application verifies the newer GitHub release, performs Windows attachment security checks, and replaces its own executable at its existing path.
- The previous executable is retained temporarily as `.update-backup` and removed after the newer application starts. If replacement or restart fails, the previous version remains recoverable.
- For v1.0.5 and earlier, upgrade once manually: close the old application and replace it with the v1.0.6 executable. The in-place updater takes effect for later releases.

## What's new in v1.0.5

- **New name and interface:** Legion Go Control Center, with a new logo and handheld-friendly dashboard.
- **AMD driver notifications:** automatic startup checks show a popup when a confirmed newer driver is available or the installed driver is up to date.
- **Experimental AMD eGPU display fix:** an opt-in automatic Radeon RX helper for internal-screen fullscreen freezes, with no always-on mode.
- **One-click enable/disable:** the active configuration determines which button is available. Enable applies the MPO workaround and starts the helper; Disable and restore removes the helper and restores MPO.
- **Restart prompts:** Windows restart confirmation appears only when the MPO registry setting changes.

[Download the latest release](https://github.com/omarrana/Legion-go-Amd-Drivers-installer/releases/latest).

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
- Automatic AMD driver update checks with notifications for confirmed newer and current drivers.
- Download official AMD Adrenalin installers.
- Automatic GitHub application update checks.
- AMD digital signature verification.
- GPU compatibility patch to address Code 43.
- Backup and restore functionality.
- Optional AMD Software installation.
- Live installation progress and logging.
- Optional AMD eGPU internal-display freeze workaround (experimental).

## Handheld-friendly interface

Legion Go Control Center uses a graphite theme, red actions, cyan status labels, an original logo, larger touch controls, and separate **Install**, **Updates**, **Activity**, and **eGPU fix** views. The application opens maximized and scales the whole dashboard proportionally to the actual available window size rather than relying on fixed-height DPI-scaled rows. The progress bar and Install/Cancel actions stay visible. The AMD release picker uses the same scalable layout.

## Installation

### Recommended: Windows setup

1. Download **LegionGo-Control-Center-Setup.exe** from [GitHub Releases](https://github.com/omarrana/Legion-go-Amd-Drivers-installer/releases). Run it and approve the Windows administrator prompt. Setup installs into the standard protected Program Files directory and creates a Start menu shortcut; the desktop shortcut is optional.
2. Launch Legion Go Control Center from the Start menu or desktop. The driver management and eGPU settings are unchanged. Automatic Power Mode and sign-in startup are still opt-in in the Power mode view.
3. Before upgrading with Setup or uninstalling, choose **Exit & restore** from the tray if the power monitor is active, then close Control Center. Use the existing **Update & Restart** for ordinary application updates; it replaces the installed EXE in place. Windows Installed Apps may continue showing the setup package version until Setup is run again.
4. To uninstall, use Windows **Settings > Apps > Installed apps > Legion Go Control Center > Uninstall**. The uninstaller removes the installed application, shortcuts and verified power-monitor sign-in tasks pointing to that installed EXE (not tasks pointing to a different portable copy). It does not force-close the monitor or revert the separate driver, AMD eGPU/MPO, NVIDIA Code 43 or USB4 boot workarounds. If you no longer want the display helper, use **Disable and restore** in the eGPU view *before* uninstalling. Follow the individual recovery instructions for the other workarounds; particularly, never blindly revert USB4 boot settings from a USB4-booted Windows system. Recovery data is retained. The installer and application are unsigned; keep Windows security protection enabled.

### Portable EXE

https://youtu.be/cJt9rMV_WdU?is=Q5Ss15IQCmKhGRpH

1. Download `LegionGo2-Installer.exe` from [GitHub Releases](https://github.com/omarrana/Legion-go-Amd-Drivers-installer/releases).
2. Run the application as Administrator.
3. Select an existing AMD installer using **Browse**, or download one using **AMD releases**.
4. Click **Install**.
5. Restart Windows.

No AMD driver files are distributed within this repository.

## AMD eGPU Internal Display Fix (experimental)

The **eGPU fix** view provides an optional workaround for an AMD eGPU rendering a game to the handheld's internal screen that freezes or goes black in fullscreen. The original PowerShell prototype was tested successfully on a Legion Go 2 Z2 Extreme + RX 9070 XT; the packaged helper and other hardware combinations require validation.

1. Disable any earlier standalone display-fix helper (Setup.cmd, option 3).
2. Open **eGPU fix**. If an earlier always-on task is configured, choose **Disable and restore** first. Choose **Enable automatic** to opt in to Radeon RX detection.
3. If the MPO registry setting changes, the application asks whether to restart Windows. Save open work before restarting. Close other performance overlays, then test fullscreen and touchscreen input on the internal display.

The installer embeds a separate lightweight C# helper. It uses a 1x1-pixel, 99% transparent window and reasserts its topmost position every 100 ms. It does not inject into games or collect telemetry. The helper checks for a functioning PCI AMD Radeon RX adapter every 5 seconds; this is a handheld-oriented detection heuristic, not a universal external-GPU detector. The helper is installed in Program Files and launched at sign-in through a least-privilege interactive task, so the main installer does not need to stay open.

**Enable automatic** enables the helper and the MPO workaround together. **Disable and restore** removes the helper and its startup task, and restores the recorded MPO value. If no original value was saved, the confirmation explains that the existing DWORD `OverlayTestMode=5` override will be removed to return Windows to defaults. Other registry values and externally changed MPO values are preserved. The buttons reflect the current configuration; a restart prompt appears only if MPO changes.

**Security notice:** Earlier v1.0.5 test builds received a Microsoft Defender behavior alert. The cause has not been independently confirmed. The installer is unsigned and uses administrator privileges for driver management; the optional helper uses a sign-in task and changes Windows display composition settings. If security software detects or quarantines the installer or helper, leave the file quarantined and report the exact detection, filename and release version via GitHub Issues. Do not disable antivirus protection, add exclusions or restore a flagged file without verification.

This is a workaround, not a permanent Windows/AMD driver fix. Use safe shutdown procedures when connecting or disconnecting OCuLink.

## USB4 Windows boot fix (experimental)

In **eGPU fix**, the **USB4 Windows boot fix** card is separate from the AMD fullscreen/display workaround. It is intended for a Windows 11 installation that will be moved from an internal NVMe slot to an external USB4 SSD enclosure. It changes only the currently running Windows installation; it cannot prepare an offline Windows volume. This workaround is not an official Microsoft USB4 boot feature or a guarantee of compatibility.

**Important:** Changes to boot-critical drivers may prevent Windows from starting. Back up your data and have Windows recovery media and your BitLocker recovery key (if enabled) available. Run this from the target Windows installation before moving the SSD to USB4.

1. Open **eGPU fix** and choose **Enable USB4 boot fix**. Review the warning, then save the registry recovery file on a separate accessible drive. The tool also retains the original values in a machine-wide backup.
2. The tool sets the existing `Start` DWORD values for `UASPStor`, `Usb4DeviceRouter`, `Usb4HostRouter`, `USBHUB3`, `USBXHCI` and `WpdUpFltr` to `0` (Boot). It uses the running Windows control set only when it matches the next default control set. Missing or explicitly disabled drivers and unexpected registry data block enable. No services are created, and no StartOverride, driver binary, bootloader or security settings are changed.
3. Restart when ready. The status shows the registry configuration, not whether external boot will succeed.
4. To revert, first boot the *same* Windows installation from an internal slot, without reliance on USB4 storage. Then choose **Disable and restore**. The app restores only its backed-up values, preserves unrelated edits and prompts for a restart if values change. If the fix was already set manually without an app backup, restore is unavailable rather than guessing defaults.

### USB4 Boot Protection (optional)

After enabling the patch, check **USB4 Boot Protection (check before restart)**. It can also monitor an already configured manual patch, but cannot repair without a valid original app backup. The preference is remembered for your Windows user. No periodic USB4 polling occurs. Control Center checks the six Start values at launch/enabling, on **Check now**, on Windows Update Client restart-required events (21/22 in System and Operational logs, best effort), and during ordinary shutdown/restart. Closing/minimizing keeps it in the system tray even without Automatic Power Mode. Exit from the tray to stop; no new startup task is installed. If you already start Control Center with Windows via Automatic Power Mode, protection resumes when the app launches.

If any value is reset or cannot be read, the Activity log and tray item identify the problem, with a warning once per distinct condition (Windows notifications may be suppressed by Focus Assist). Open the USB4 card and select **Repair USB4 patch** to explicitly confirm reapplying the allow-listed Boot values without replacing the original backup. A valid backup for the same active/default control set and existing non-disabled drivers is required. If no backup exists, use Enable and save the currently observed original values first. Restore disables the optional watcher.

Control Center rechecks before its own restart prompts and refuses to request a restart if the patch is not intact. During a normal shutdown/restart, it performs a final read-only check on WM_QUERYENDSESSION. If the check fails, it attempts to bring up the USB4 settings and register a reason in the Windows shutdown screen; the user can cancel and repair or continue. Logoff, critical/forced shutdown and application-maintenance closure are not blocked. Windows Update events and the shutdown warning are best effort: **it cannot guarantee the next boot**. The update can reset values after the last check or during reboot, before user applications or startup tasks run. Do not lock registry permissions or disable updates.

### If Windows fails to boot

Use **Recovery guide** in the USB4 card to save a text copy on a separate accessible device. If USB4 fails after an update, shut down and try the same SSD using a USB 3.x-only connection if your enclosure supports that fallback, or put it back in an internal slot if safe. Once the same Windows installation boots, repair the patch. If neither works, use Windows recovery media, keep your BitLocker recovery key and data backup available, and consult [Microsoft's Windows boot troubleshooting guidance](https://learn.microsoft.com/troubleshoot/windows-client/performance/windows-boot-issues-troubleshooting). Offline registry repair is not automated; only the correct installation's SYSTEM hive should be modified with appropriate assistance.

If an operation fails, the app attempts rollback and retains its saved recovery data. Do not restart after an incomplete rollback until the configuration is reviewed. The recovery file contains the exact original registry values for the same installation/control set; it must not be imported into a different Windows installation or recovery environment without correctly targeting the original SYSTEM hive. Seek assistance if Windows cannot boot.

Credit: the supplied registry workaround references [Fourtii, rahlquist, nando4 and AMZMA, eGPU.io external USB4 Windows boot guide](https://egpu.io/forums/expresscard-mpcie-m-2-adapters/guide-how-to-boot-win11-from-an-external-usb4-drive/). The implementation integrates the six settings from that supplied file with backup and restore logic; real-device USB4 boot testing is still needed.

## NVIDIA eGPU Code 43 fix (experimental)

Under **eGPU fix**, open **NVIDIA Code 43**. The app scans for present PCI NVIDIA display adapters with an installed NVIDIA driver, shows the Windows device error code, and requires you to select and confirm your external GPU. The app cannot reliably distinguish external from internal GPUs on every interface.

- **Apply Code 43 fix** is available only for a selected NVIDIA adapter currently reporting Code 43, when the registry value is absent or zero and no backup is present. It saves the original setting and writes DWORD `RM1774520=1` to that adapter's own display-driver registry key under `HKLM\SYSTEM\CurrentControlSet\Control\Class`. Restart Windows, then rescan or check Device Manager.
- **Restore original value** is available when the saved backup matches the current device and driver installation, even if Code 43 has cleared. It restores the original DWORD or removes the newly created value if it was absent. It preserves later edits. If the driver changed, the device disconnected, or the backup does not match, the tool will not guess or overwrite settings.
- This is an undocumented community workaround, not a universal or official NVIDIA fix. Code 43 may indicate an actual hardware, power, cable or driver fault. No NVIDIA driver files, security settings, or other adapter settings are modified. Create a system restore point beforehand.

Credit: [nando4's community NVIDIA Error 43 fixer](https://egpu.io/nvidia-error43-fixer) and [documentation of the registry value](https://github.com/AleCyriaco/nvidia-error43-fix). The app implements its own targeted C# registry handling and does not bundle or redistribute either script. Real-device validation is still required.

## Automatic Power Mode (experimental)

Open **Power mode** in the sidebar. The default **Battery / desktop** profile is Quiet, **Plugged in / desktop** is Balanced, and **Gaming** is Performance. You can choose Quiet, Balanced, Performance or **Custom** for each. Choose Custom and enter the wattage alongside the profile (5–35 W on Go 2; 5–25 W on Go 1). The battery desktop dropdown additionally offers **Eco (12 W)**. Eco and Custom use the Lenovo WMI interface to set all three power limits (SPL/SPPT/FPPT) to the same selected value, not total system power. The app verifies the limits rather than assuming mode selection preserved a saved Custom profile. Review the experimental-feature confirmation before enabling. Eco is not offered for plugged-in or gaming profiles. Existing desktop and gaming preferences are retained; the new plugged-in desktop setting defaults to Balanced. Gaming takes precedence on both battery and AC. This uses the Lenovo firmware's preset thermal interface, not the Windows power plan. Factory choices use the preset interface; Eco and Custom additionally use Lenovo WMI power-limit methods. No embedded-controller writes, voltage or fan overrides are used.

1. Leave **Automatic detection: game libraries + fullscreen** enabled. No manual game list is required. The app checks Steam libraries, Epic install manifests, Ubisoft Connect and GOG game registry entries, EA/Origin installation metadata and standard EA/Xbox game folders across local drives. The library lookup is refreshed every two minutes. For other games, it checks whether the foreground window covers its monitor without a conventional title bar (including borderless fullscreen). The first matching fullscreen poll activates the gaming preset until that process exits, including when you Alt+Tab. Common browsers, launchers, video players and desktop processes are excluded. **Add game .exe (optional)** provides an exact-path fallback for games not detected automatically. Settings and paths are stored locally for next time.
2. Select **Enable automatic switching**. Successful activation remembers your preference for reopening the app. Close or minimize the window to keep the monitor running in the notification area (system tray). Double-click its icon to reopen Control Center. It checks every second and switches as soon as a game is detected (plus the firmware response time), and waits approximately 12 seconds after the last detected game before returning to the desktop profile for the current power source. When no game or cooldown is active, plugging in or unplugging automatically selects the relevant desktop preset on the next poll. The status shows the detected power source. If Windows reports unknown power status, the monitor uses the last known source (or the battery preset until the first known reading; Eco and Custom instead fall back to Quiet when the source has never been confirmed).
3. **Stop & restore** stops monitoring, clears the remembered automatic-resume preference and restores the original mode if the current mode is still the mode the app applied. The tray menu includes **Stop & restore** (reopens the app) and **Exit & restore** (quits and restores), plus **Exit only (keep current mode)** (quits without restoring and remembers active monitoring for the next launch). Closing the window while monitoring no longer exits the process. A manual change from Legion Space or another app pauses monitoring rather than fighting it. If firmware switches to the exact selected state during a detected AC change, the monitor accepts that state without writing it again; if Custom remains selected but its wattage resets during a confirmed AC change, the monitor applies the independently configured target. Conflicting mode changes otherwise pause monitoring. A manual wattage-only change while the power source is unchanged also pauses. If the interface is unavailable, the mode is unknown, or the firmware does not confirm the requested mode, automation stops or pauses; review the setting manually. If a manual override or firmware error pauses the monitor, the remembered resume preference is cleared; stop and enable again to resume. Custom may be the starting mode, so an explicit restore attempts to return to the original mode and all three captured Custom limits if still safe and not externally changed.
4. Optional: to start monitoring at sign-in, use the Windows setup package above (recommended). If using the portable EXE instead, close the app and copy it into a new protected subfolder of Program Files, e.g. `C:\Program Files\Legion Go Control Center\LegionGo2-Installer.exe` (approve Windows' administrative copy prompt). Launch the installed or protected portable executable, enable automatic switching, then check **Start monitoring with Windows** and review the confirmation. The app creates a visible Task Scheduler logon task for your Windows account using its required elevated interactive token; it stores no password. Startup is rejected if the executable or enclosing directories are not suitably administrator-owned and protected against non-admin modification, or contain a junction/symbolic link. Do not weaken ACLs or disable security software. The existing in-place updater can update that same executable. If startup previously pointed at another protected copy, the installed app shows an unchecked migration option. Check it and confirm the old and new paths to move the verified task. The Activity log records the startup executable and Task Scheduler last result. Unchecking the option removes the scheduled task without stopping the current monitor; disable the option before moving or deleting the executable. If startup cannot initialize the device, the UI opens so you can review the failure. No separate background service is installed.
5. Stop monitoring before installing drivers. For in-app updates, **Update & Restart** safely stops/restores monitoring after confirmation; from v1.0.14, a previously active monitor resumes when Control Center reopens if the prior mode was safely restored. Users upgrading from older builds should enable once to establish the remembered preference. Abrupt termination or Windows shutdown may leave the last selected preset active. The startup task is not removed by Exit & restore or Exit only, so the monitor will start again at the next sign-in if you leave it enabled.

Only detected Lenovo Legion Go 1 (83E1) and Go 2 (83N0/83N1) models are eligible for this first build. Game detection and transition logic are covered by in-memory automated tests; real-device WMI behavior, tray interaction, sign-in startup and Legion Space coexistence require user testing. The library and fullscreen detections are best-effort heuristics. Custom install paths, protected processes or unrecognized games played in a regular window may be missed; other fullscreen apps may be classified as games. Fullscreen detection uses read-only window geometry and does not inject into games or require GPU performance polling. Exact executable selection offers a manual fallback.

Credits: the Lenovo GameZone WMI interface is documented by the Legion Go community, including [Handheld Companion's Legion Go 2 implementation](https://github.com/Valkirie/HandheldCompanion/blob/main/HandheldCompanion/Devices/Lenovo/LegionGoTablet2.cs) and [community WMI mode examples](https://www.reddit.com/r/LegionGo/comments/1h6hzdt/). The switching, monitoring, game detection and UI here are independently implemented.

## Automatic Updates

The application automatically checks the following on startup:

- Installed AMD graphics driver version.
- Latest available AMD Adrenalin release.
- Latest stable application release on GitHub.

The **Check updates** button allows you to repeat these checks manually. When a confirmed newer AMD driver is found, the installer displays the installed and available versions and offers to open the Updates view. The popup appears once per release per app session. At startup, a confirmed current AMD driver also shows an up-to-date popup; ambiguous matches and failed checks do not claim the driver is current. A separate app update popup appears once per newer stable application version per session, including after a manual check. When monitoring in the system tray, Windows notifications are used where enabled and an app update entry is shown in the tray menu. No popup is shown for an equal or older app version or a failed check. Missing or unverified assets are not installed; use GitHub Releases to review availability.

Driver packages are downloaded directly from AMD and digitally verified. Application updates are verified using the SHA-256 digest provided by GitHub.

From v1.0.6 onward, select **Update & Restart** and confirm the replacement. From v1.0.13, the button remains available while Automatic Power Mode runs; a confirmed, verified update stops monitoring safely before replacement. From v1.0.14, an active, safely restored monitor resumes on reopening; older versions require you to enable it once again. The app validates the downloaded release digest, file size, assembly identity and version, passes the download through the Windows Attachment Manager, then reopens the same executable path. No separate versioned executable is kept on success. A temporary previous-version backup is retained until the new app starts. If the file is in a temporary, unsupported or locked location, or Windows blocks the update, do not bypass protections; use a permanent local folder and download the official release manually if appropriate. The app does not update the GPU driver or eGPU settings as part of an app update.

Updates are not installed automatically without user interaction. The executable is unsigned; the GitHub digest verifies integrity against the release metadata, not an independent publisher signature.

The AMD release list is obtained from the RX 9070 XT driver pages. Availability of a driver does not guarantee compatibility with every handheld device.

## Build from Source

No additional SDK is required. The application uses the Windows .NET Framework compiler.

Run:

`Build-And-Start-GUI.cmd`

GitHub Actions automatically builds and tests the application and compiles the Windows setup with Inno Setup 6. Versioned release tags, such as `v1.0.0`, trigger the release workflow, which publishes both executables and the license. To build Setup locally, first compile the portable application and then open `LegionGoSetup.iss` in Inno Setup 6.4 or newer (or use ISCC with `/DAppVersion=1.0.15`).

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
