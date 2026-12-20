# Legion Go AMD Driver Installer (GUI)

A small Windows GUI that installs the **official AMD Adrenalin driver** on Lenovo Legion handhelds
and avoids the **Code 43** error caused by the GPU missing from the driver's `amdgcf.dat` allow-list.

It wraps a PowerShell script (embedded in the exe) and shows progress and a live log.

If this saved you a headache, you can [buy me a coffee via PayPal](https://www.paypal.me/omarrana652).

## Devices

| Device | Status |
|---|---|
| Legion Go 2 (Z2 Extreme) | Works (original target) |
| Legion Go (Z1 / Z1 Extreme) | Reported working |
| Legion Go S (Z2 Go) | **Untested** - uses the same generic path; reports welcome |

The device is auto-detected (BIOS model + AMD GPU ID) and can be changed manually.

## What it does

1. Verifies the AMD digital signature of the installer you selected.
2. Unpacks it and force-installs the matching driver entry on your GPU.
3. Adds your GPU's DEV/REV to `amdgcf.dat` (backup is kept, `Revert` restores it).
4. Optionally installs AMD Software (Adrenalin).
5. Restart Windows.

No AMD files are included in this repository.

## Use

1. Get `LegionGo2-Installer.exe` from [Releases](../../releases), or build it (below).
2. Run it (needs administrator). Use **Browse** to select an installer you downloaded, or
   **AMD releases** to choose and save one of up to five recent full Windows 11 installers.
3. Press **Install**, then restart.

The release list comes from AMD's RX 9070 XT current and previous driver pages, not an
AMD API or a handheld compatibility list. A listed release is not guaranteed to support
your device. Downloads come from AMD, are checked for a valid Windows signature and an
AMD signer, and do not overwrite existing files. The installer checks the signature again
before extraction. If AMD changes its pages or a download fails, use **Browse** instead.

Logs: `C:\ProgramData\LegionGo2-ForceBind\last-run.log`

## Update checks

When the app opens, it automatically checks the installed AMD graphics driver and the latest stable GitHub app release. **Check updates** repeats both checks on demand.

- **Installed driver** shows the Windows driver version and provider for the matching present GPU. When multiple matching AMD adapters are present, the generic device mode does not guess which one to use.
- **Latest AMD** shows the newest full Windows 11 release found on AMD's pages. The app reads AMD release notes for Windows Driver Store versions (there may be multiple graphics branches) to identify a matching installed Adrenalin release. A newer release is flagged when a match is found in the recent release list. An unmatched OEM/other driver is reported as unknown or a possible update, not as definitively out of date.
- **Download driver** opens the AMD release picker with the most recent release selected. It downloads the official signed installer and selects it for installation; nothing is installed until you press Install. Compatibility with handhelds is not guaranteed.
- **Download app** downloads a newer stable, versioned GitHub release asset to a new file, verifies its size and SHA-256 digest from GitHub, and lets you run it manually after closing the old app. It does not silently replace or execute the running installer. Missing digests or assets offer the GitHub Releases page instead.
- Network or parsing failures do not prevent manually browsing for or installing an AMD package.

## Build

No SDK needed, only Windows' built-in .NET Framework compiler:

```
Build-And-Start-GUI.cmd
```

CI builds and tests the exe on pushes (see `.github/workflows/main.yml`). The first versioned build is **v1.0.0**. For future releases, update all three version attributes in `AssemblyInfo.cs`, commit, and push a matching stable tag (for example `v1.0.1`). CI rejects mismatched executable/tag versions. GitHub's older non-numeric tags are not used in version comparisons.

## Troubleshooting

- **Code 43 after install:** restart; if it persists, open an issue with the log and the GPU Hardware ID
  (Device Manager > Display adapters > Properties > Details > Hardware Ids).
- **"AMD INF has no entry for DEV_xxxx":** that Adrenalin version does not include your GPU.
- **Undo:** use *Revert patch*, or Device Manager > Roll Back Driver.

## Disclaimer

This modifies a graphics driver package on your system. Use at your own risk. Not affiliated with or
endorsed by AMD or Lenovo. Create a restore point first.

## Acknowledgments and Credits

Special thanks to DontDoMuch and the contributors of the original LeGo AMD Graphics Driver Toolkit for their valuable work and contributions to the Legion Go community.

* LeGo AMD Graphics Driver Toolkit
* BYOF Finesse

This project aims to contribute to the Legion Go community by improving accessibility, driver installation, and update management.

The original LeGo AMD Graphics Driver Toolkit is distributed under the MIT License.

Copyright (c) 2026 LeGo AMD Driver Toolkit contributors

All applicable third-party copyright and license notices are respected. This project is independently maintained and is not officially affiliated with DontDoMuch, BYOF Finesse, AMD, or Lenovo.

## License

MIT - see `LICENSE`.
