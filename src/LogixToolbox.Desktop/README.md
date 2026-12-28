## Update status and channel downloads (Beta test)

The upper-right text now **distinguishes an update check that succeeded from an update check that failed**. Offline/DNS/network failures display **Network / GitHub unreachable — Update status not checked** rather than implying the app is current. Timeouts, GitHub HTTP 403/429 restrictions and invalid release/checksum responses have separate error messages. Hover the status for a longer explanation; clicking **Tools → Check for updates** shows the details if a check fails. Normal offline PLC functions still work.

Under **Tools**, choose **Download Beta installer (GitHub)** to view published prereleases on the GitHub Releases page, or **Download Stable installer (GitHub)** for the latest approved Stable version. Install Beta or Stable once, then use each installation's own in-app updater. They do not switch channels.

The initial channel and release tag remain visible even when the latest version cannot be checked; **being offline is never reported as up to date**.

## PLC Backup Organizer — Beta

Select **Organize PLC Backups — Site inventory and proposed folders** in the operation dropdown.

1. Enter a **site name**, such as `Garden City` or `Cass City`.
2. Drop a backup directory / ZIP archive / individual `.ACD`, `.L5X`, or `.L5K` file into the application, or use Browse / Choose folder.
3. Choose an **existing destination parent folder** separate from the source. Click **Preview organization**. No PLC backup files are copied during preview.
4. Click **Open report** to inspect the proposed `Site/PLC/YYYY/YYYY-MM-DD/backup.ext` structure and uncertainties. An inventory CSV is also saved under `Site/_Reports`.
5. If satisfied, click **Copy proposed folders** and approve the confirmation. The tool creates organized *copies*, verifies SHA-256 after each copy, and refuses to overwrite files with different contents. Originals are left in place.

For full controller-target L5X exports, grouping uses embedded controller `TargetName` when available. For other sources, *filename-only* PLC grouping is explicitly low confidence; generic names enter the **Unknown** group for later manual review. ACD binary content is not decoded and no Studio 5000 conversion is attempted. The date is estimated from an unambiguous filename date first, otherwise filesystem last-modified date; neither is guaranteed to represent a logic edit. The CSV includes identity/date evidence, original relative paths, hashes, and planned output paths.

ZIP archive entries are extracted into a disposable private temporary directory, restricted to PLC project file extensions, bounded by file count and decompressed size, and checked against path traversal. Unknown files are not imported. The generated preview/report includes no automated logic comparison and does not certify PLC equivalence.

Beta first-stage scope: the grouping can be revised manually by relocating copies or using the CSV to plan corrections. An in-app reassignment editor and persistent site history would be later enhancements.

## Stable and Beta release channels

Logix Toolbox now has two independent Windows installer channels:

- **Stable**: The official tested build intended for other engineers. Installer `LogixToolbox-Setup-win-x64.exe`, existing installation and shortcuts preserved. Its updater only checks the latest non-prerelease GitHub release.
- **Beta**: For experimenting with new features on an engineering workstation. Installer `LogixToolbox-Beta-Setup-win-x64.exe`, separate AppId, installation folder, shortcuts, and optional locally compiled Rockwell SDK worker. Its updater scans only releases with `vMAJOR.MINOR.PATCH-beta.NUMBER` tags and the Beta installer asset.
- Both channels download only from this project's official GitHub Releases and require a matching SHA-256 checksum before opening an installer. **Neither channel silently switches to the other.** They can be installed side by side.
- A standard L5X engine needs no separately installed Rockwell SDK. For ACD conversion, each channel's optional worker must be configured separately on the licensed PC. Beta worker configuration does not intentionally replace the Stable worker.

### Releasing a Beta

Develop and review changes via pull requests into the `beta` branch. A push to `beta` automatically runs the `Build and publish Beta` workflow. On a successful Windows compile and installer build, the workflow publishes a GitHub **prerelease**, tagged `v0.5.0-beta.<run number>`, including `LogixToolbox-Beta-Setup-win-x64.exe` and `SHA256SUMS.txt`. Existing Beta installs discover the newly published prerelease and offer to install it. The Stable release is unchanged.

The `v0.5.0` prefix is the next candidate Stable version. When beginning a later candidate, update that prefix in the Beta workflow, retaining the run-number suffix for unique increasing prerelease tags.

### Promoting a tested Beta to Stable

There is **no automatic Stable release on merge or Beta publish**. When a specific Beta has been tested and approved, a maintainer manually opens **GitHub → Actions → Promote tested Beta to Stable → Run workflow** on `main`. Enter the tested Beta tag (e.g. `v0.5.0-beta.12`), the matching Stable version (e.g. `0.5.0`) and the exact confirmation `PROMOTE`.

The workflow checks that the referenced tag is an existing GitHub prerelease with its installer and checksum, checks the version, checks out **that precise Beta source revision**, rebuilds the Stable application/installer using the existing Stable identity, then creates `v0.5.0` as the next official release. Configure the GitHub Actions `stable-release` environment with required reviewers in repository Settings if a second person's approval is desired. Without configured environment protection, the typed confirmation and manual workflow dispatch are the approval gate.

The former general installer CI workflow no longer has a publish-release option, preventing it from bypassing the promotion process. The pre-existing 0.4.1 Stable remains available until its successor is explicitly approved.

# Logix Toolbox — desktop and optional Rockwell SDK integration

Logix Toolbox is a Windows desktop application that extracts and rebuilds L5X files. ACD to L5X export is available through an **optional, locally built SDK worker**.

## End-user installer

Download the latest published installer from [GitHub Releases](https://github.com/alexbooker77/ra-logix-designer-vcs-custom-tools/releases/latest). The public installer bundles the non-SDK L5X processing engine and .NET runtime and does **not** contain Rockwell's proprietary SDK. The installer includes an in-app **Configure Rockwell SDK integration** action. The worker is compiled locally and requires the licensed Rockwell SDK plus .NET 10 SDK on the engineering PC.

## SDK diagnostics (v0.3.2)

ACD conversion errors now identify whether failure occurred while opening the ACD or saving the L5X, show the underlying exception type and stack trace, and flag the common `ArgumentNullException (path1)` without falsely labeling it an unsupported project revision. Stack traces may include local file paths, so remove customer paths before sharing logs. SDK worker launches from its own directory.

**After updating Logix Toolbox, run Configure Rockwell SDK integration again** to rebuild the optional locally compiled worker. The app now indicates when that worker is an old version. A new installer alone does not replace the locally built worker; Rockwell's licensed SDK must still be installed.

## SDK setup fix (v0.3.1)\n\nFixes NU1301 caused by repeated NuGet `--source` switches: setup now verifies that the Rockwell C# SDK client `.nupkg` exists and builds using a temporary, explicit `NuGet.Config` with the local Rockwell package directory and nuget.org. The script does not change system-wide NuGet sources. The app updates to v0.3.1 through the existing updater.\n\n## Optional verification benchmarking (v0.4.1)

In **Build L5X ← folder**, use the **Verify rebuilt L5X against original (benchmark)** checkbox. It defaults to **off** for testing.

- **Unchecked:** build the L5X and log **Rebuild elapsed** in seconds; do not perform validation.
- **Checked:** also select the **original exported L5X** (the reference from before exploding), build the L5X once, then compare the actual rebuilt output with the reference. Logs **Rebuild elapsed**, **Verification elapsed**, and **Total elapsed** separately.
- When checked, a timestamped verification .txt report is created beside the rebuilt L5X. Click **Open report** to inspect differences and file checksums. If verification fails or finds differences, the rebuilt L5X remains available for examination; the status tells you verification was not successful.
- This is an **offline L5X structural/logic comparison**, not Studio 5000 Verify Project, ACD reconstruction, or functional equivalence. A protected AOI or missing export dependency can require manual review even if exported XML matches.

To benchmark reliably, run the **same exploded project** several times with the option off and on, using new output filenames. Note that the operating system may cache file reads, so repeat tests. The verification command reuses the already built output rather than reconstructing it twice.

## Round-trip validation (v0.4.0)

Choose **Validate L5X round-trip (original + exploded folder)** in the application.

1. Browse to the **original L5X export**. Do not select the original ACD as this operation does not use a Rockwell SDK.
2. Browse to the **exploded project folder** that was produced from the original L5X.
3. Choose a **new .txt report path**; a suggested timestamped name appears after selecting the original.
4. Click **Run operation**. Logix Toolbox rebuilds an L5X in a disposable temporary folder, checks its XML against the original, then deletes the temporary reconstruction.
5. Click **Open report** or **Copy log** to inspect the detailed result.

The report includes an SHA-256 manifest of exploded files, original/rebuilt SHA-256 hashes, exported controller identity, counts of routines/tags/programs/tasks/modules/AOIs, and specific XML structural differences. ExportDate, XML indentation and attribute order are ignored in comparison; other exported values and XML documentation comments are compared. This is an intentionally **strict L5X round-trip comparison**, so harmless serializer changes may cause differences that require review. It does not claim mathematical or runtime semantic equivalence.

**Important limitations:** A successful L5X comparison is NOT proof that an ACD was successfully imported or verified by Studio 5000, that firmware matches, that source-protected content is independently verified, or that runtime behavior is identical. This release has no automatic ACD verification or simulated/physical machine validation. Use appropriate Studio 5000 verification and engineering tests before deploying anything to a controller.

The validator does not intentionally modify the input L5X or exploded folder; it writes only the user-selected report and temporary reconstruction, and refuses to overwrite a report. Exit code 0 = L5X matches, 3 = exported XML differences, 1 = could not complete validation.

## Compact desktop UI and detailed version report (v0.3.3)

Utilities now live under **Tools → Check for updates**, **Tools → Check prerequisites and versions**, and **Tools → Copy operation log**. The old safety banner is removed to reserve more height for a resizable operation log. The log also has a **Copy log** button.

For **ACD → L5X**, browse for an input ACD and select an **output folder** (not a new output filename). The program writes `<source-project-name>.L5X` inside that folder, and refuses to overwrite an existing output. Other L5X folder-extract/build workflows retain their destination behavior.

The prerequisite window reports the **bundled .NET runtime version**, installed **.NET 10 SDK versions**, **RockwellAutomation.LogixDesigner.CSClient NuGet package versions**, and **local ACD worker executable version**. Rockwell's C# SDK package version is not the same as the installed Studio 5000 Logix Designer major revision; actual license/version compatibility is not inferred from these file checks.

## Installation prerequisites and updates

The Windows setup wizard checks the following before installation:

- **Windows x64:** required for the app.
- **.NET runtime:** already bundled with the self-contained app; users do not need to install it separately.
- **.NET 10 SDK:** optional, required only to compile the Rockwell SDK conversion worker locally.
- **Rockwell Logix Designer SDK packages:** optional, checked at the standard SDK package directory.
- **Local SDK worker:** optional, checked in the current user's local app data folder.

Missing optional items do **not** prevent ordinary L5X extraction/rebuilding from installing. These are filesystem checks only: detection does not prove Rockwell licensing, a supported Logix Designer version, or compatibility of a controller project.

### In-app updater

Version 0.3 and later checks the latest published GitHub Release at startup and provides a **Check for updates** button. It asks before downloading or installing. It downloads the published installer to a temporary folder, verifies its SHA-256 digest against the release's SHA256SUMS.txt, launches setup, and closes Logix Toolbox. A failed download or checksum mismatch does not install anything. The setup upgrades the existing per-user installation. Rockwell SDK packages are not bundled or modified; the local worker is installed separately from the app.

Windows SmartScreen may display a warning because the installer remains unsigned. The updater requires access to GitHub Releases; the L5X tools remain usable offline.

## Functions

- **Extract L5X:** uses Rockwell's L5xploderLib.
- **Build L5X:** reassembles an exploded folder into a separate L5X file.
- **ACD to L5X (SDK):** calls the locally installed SDK worker using Rockwell's C# SDK client. An installed and properly licensed Logix Designer SDK and a compatible installed version of Logix Designer are needed.
- **Legacy L5X compatibility (explicit opt-in):** extraction with missing protected-AOI dependency metadata. A warning and user confirmation precede this operation. This is *not* a solution for ACD conversion and does not guarantee AOI import order.

## Configure the optional SDK worker from the installed app

The public installer contains the SDK worker's source code and a local setup script, **not Rockwell proprietary SDK binaries**. You do **not** need Git, a clone, or a source ZIP.

1. Install the licensed Rockwell Logix Designer SDK and compatible Studio 5000 Logix Designer version on the engineering PC.
2. Install the **.NET 10 SDK** once on that PC for compiling the optional local worker. This is separate from the .NET runtime already bundled with Logix Toolbox.
3. Install Logix Toolbox from the Release installer.
4. Open Logix Toolbox, choose **Convert ACD → L5X (Rockwell SDK)**, then click **Configure Rockwell SDK integration...**.
5. The app opens PowerShell to compile the integration worker using the locally installed Rockwell SDK package source, by default at `C:\Users\Public\Documents\Studio 5000\Logix Designer SDK\dotnet`.
6. Read any setup errors in that PowerShell window. After successful setup, restart Logix Toolbox. A worker's presence does not guarantee the SDK license/version is compatible until an ACD conversion succeeds.

No Rockwell SDK packages are uploaded to GitHub. The generated worker stays in `%LOCALAPPDATA%\LogixToolbox\SdkWorker`.

## Compatibility limits

- **v31+**: SDK conversion is designed for supported local Studio 5000 revisions. Verify each revision/SDK combination.
- **v20–v30 ACD**: Rockwell's newer SDK may require upgrading a **copy** of the project to a supported v31+ revision before export. This feature does not automatically upgrade a project, and it cannot preserve the original v30 ACD revision through a newer SDK.
- **v20–v30 L5X**: the optional legacy compatibility checkbox can extract exports that lack protected-AOI dependency metadata. AOI ordering is not guaranteed; verify rebuilds.
- No PLC firmware changes, online operations, or controller downloads are performed by the desktop app.
- Files are never overwritten. An operation that fails may leave partially generated output. Remove or inspect partial results before retrying.

## Security and testing

- Original ACD/L5X input files are not modified.
- The SDK operation runs as a separate process so the user can cancel it.
- Conversion errors are shown in the operation log.
- Reconstructed projects and SDK exports must be validated against representative project files in Studio 5000 prior to use.
- The GUI worker build can be tested by public CI without SDK dependencies; the SDK worker requires a *separate* test on a licensed workstation.
- Do not upload proprietary project files to a public GitHub repository.
