# ControlLogix Toolbox

**ControlLogix Toolbox** is a Windows application for automation engineers working with Studio 5000 / Logix controller projects. It helps organize PLC backups, extract and rebuild L5X files, and check reconstructed projects.

> **Early-access engineering software.** Features are still being tested. Verify rebuilt controller projects in compatible Studio 5000 Logix Designer software before using them on machinery. The installer is unsigned.

## Download

**[Get the latest Windows installer](https://github.com/alexbooker77/ra-logix-designer-vcs-custom-tools/releases)**

Open the newest **ControlLogix Toolbox** prerelease and select `ControlLogixToolbox-Setup-win-x64.exe` under **Assets**. Run it on a 64-bit Windows PC.

There is **one installer and one update track**, with no separate Beta and Stable editions. New early-access builds appear on GitHub Releases, and the application can install updates through **Tools → Check for updates**. Ordinary L5X operations don't require Git, Visual Studio, or an additional .NET SDK.

## What it does

- **Organize PLC backups by site.** Scan folders, ZIP backups, ACD files, L5X exports, or L5K files. Preview suggested `Site / PLC / Year / Date` folders, review the report and CSV inventory, then optionally copy originals into the proposed structure.
- **Extract L5X projects.** Split L5X exports into structured files and folders for easier review and version control.
- **Rebuild L5X projects.** Reassemble extracted files into an L5X export, with an optional round-trip comparison and performance timing.
- **Validate L5X round-trips.** Compare the original export with a rebuilt version, reporting component counts, file hashes, and differences.
- **Convert ACD to L5X (optional).** Uses a separately configured licensed Rockwell Logix Designer SDK worker, subject to installed version and project compatibility.
- **Check prerequisites and updates.** View installed .NET 10, Rockwell SDK client package, and SDK worker versions, and check for newer app builds.

## Important limitations

Backup organizer PLC identities inferred from ACD filenames are **estimates**. The organizer reads controller names from suitable L5X exports, but does not decode binary ACDs. File dates may reflect copying rather than the date logic changed.

A successful L5X comparison does **not** mean a reconstructed ACD passed Studio 5000 verification or that logic has been functionally validated. Protected AOIs and older revisions may need additional checks. Never assume machine behavior is safe based only on exported XML.

The licensed Rockwell SDK is **not bundled** and is required only for optional ACD conversion.

## About the project

ControlLogix Toolbox builds on open-source L5X explode/rebuild tooling originating from Rockwell Automation's Logix Designer version-control utilities. This is an independent engineering utility, not an official Rockwell Automation product.

See the [MIT License](LICENSE).
