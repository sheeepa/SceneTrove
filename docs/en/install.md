# Install, switch versions and uninstall

> Unsigned Windows 11 x64 release. Windows may show an unknown publisher. Keep system protections enabled. Stop if the source is unclear, verification fails or Windows blocks the file.

## Prepare storage and files

The desktop includes its runtime and needs no system Python. Use a separate local folder. Creating a new library checks for at least 80 GiB plus 256 MiB of free space on the destination volume. This includes a safety reserve. It is not preallocated. Allow extra room for source files, copies, migrations and models.

Obtain matching files and an independently verified digest of SHA256SUMS.txt. In PowerShell from the download folder, verify the checksum file first. Compare the chosen download with the line for that filename. Run commands only for files you have. A digest verifies contents, not publisher identity.

```powershell
Get-FileHash -Algorithm SHA256 -LiteralPath .\SHA256SUMS.txt
Get-FileHash -Algorithm SHA256 -LiteralPath .\SceneTrovePortable.zip
Get-FileHash -Algorithm SHA256 -LiteralPath .\SceneTroveSetup.exe
```

## Switching from an earlier build

**Fresh installation.** Coming from Shijing? Finish pending work, exit and back up the catalog, originals and projects separately. You can uninstall the old app in Windows Installed apps before installing SceneTrove. Extract portable builds to a new folder. Create a new library, relink originals, set up models and authorize MCP again. Catalogs, tags, indexes, settings and editor receipts do not transfer automatically. Keep old projects separate. Never rename a library marker to force it open. To roll back, use the matching old app and backup.

## Versions, data and recovery

- **Portable**  Extract all of SceneTrovePortable.zip into a new folder. Keep Portable.json beside App. UserData stores settings and the default library. Cache holds temporary inference data. Models is the location for optional components of new libraries. You can choose another library and reuse verified models. Keep components still in use.
- **Installer**  Run `SceneTroveSetup.exe` to install for the current user under `%LOCALAPPDATA%\Programs\SceneTrove-beta\1.1.0-beta.1`. Open SceneTrove from Start. For an optional desktop shortcut, pass `SceneTroveDesktop=1` when starting Setup. This build uses separate folders for libraries, settings, cache and models under `%LOCALAPPDATA%\SceneTroveCandidates\1.1.0-beta.1`. This location is separate from earlier installations.
- **Verify**  The outer ReleaseManifest.json lists the build and its limits. SHA256SUMS.txt covers the handoff. Payload.sha256 inside both distributions lists the common files. In More → Version and recovery, check program files and guides, then preview diagnostics. Review the version, mode and architecture before saving JSON to a separate location. There is no automatic upload or online update.
- **Switch builds**  Stop jobs and resolve pending receipts. Close connections and exit. Keep the old program, library and models. Verify the new package separately. If interrupted, keep both folders and verify what completed. For rollback use the older program and its independent pre-upgrade backup. Preserve the upgraded library.
- **Remove**  The installer targets Windows Installed apps. For portable use, keep UserData, Models, Cache and libraries. Remove only verified program files. Keep components in use by other versions, edited client settings and independent backups. Manage host integrations separately.

Installation, update, repair and uninstall have not been tested on a clean system. Start with a complete portable copy and a separate small library.
