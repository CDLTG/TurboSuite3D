# TurboSuite Installer

First-time setup tool for TurboSuite. Users run `TurboSuiteInstaller.exe` from the network share.

## What It Does

- Copies TurboSuite add-in files to the addins folder of each installed Revit version it finds a channel for (2024, 2025, 2026)
- Writes a `config.json` to `%LOCALAPPDATA%\TurboSuite\{ver}\` with that channel's server path (auto-detected from the installer's own directory, which holds one year-shaped subfolder per channel — a future `\2027\` needs no installer change)
- Writes the initial `version.txt` for auto-update tracking
- Can also **uninstall** TurboSuite (every version) by clicking the Uninstall button

## Usage

No installation of the installer itself is needed. Users navigate to the network share and double-click `TurboSuiteInstaller.exe`.

## Runtime

Built for **.NET Framework 4.8**, which ships with Windows 10/11, so it runs on a brand-new machine before any Revit (or any other .NET runtime) is installed. Revit 2025.5+ and 2026 bundle only .NET 10, so a .NET 8 installer would not be guaranteed to launch. Keep the project free of package/project references: it must stay a standalone exe, independent of Core and of the Revit 2024 (net48) shim.
