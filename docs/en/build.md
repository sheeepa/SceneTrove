# Build from source

Extract the complete `SceneTrove-1.1.0-beta.1-Source.zip` source archive and start in the root folder containing `build.py`. The documentation download alone does not contain build inputs.

## Requirements

Start in PowerShell 7 x64 on Windows 11. Use the x64 .NET SDK 10.0.405 with its 10.0.16 runtime and Python 3.11+ with the standard library. Run either command below from the extracted repository. Pick a short, new local path for each output. The first command uses locked packages from NuGet. The second needs a local NuGet feed and both original WiX 4.0.6 packages. Omit `--wix` to skip the installer. Both builds use a new output directory. For the second build the WiX directory needs `wix.4.0.6.nupkg` and `wixtoolset.bal.wixext.4.0.6.nupkg`. Review `packaging/windows-tools.json` and `DEPENDENCIES.md` in the source tree.

## Commands

```powershell
python -B build.py --out ..\scenetrove-build --test
```

```powershell
python -B build.py --out ..\scenetrove-offline --offline --feed ..\nuget --wix ..\wix --test
```

The test switch runs isolated reader tests, checks the compiled business assembly and exercises a desktop window with temporary data. A graphical session is required. It does not install anything. Launch `Portable/App/SceneTrove.Avalonia.exe` or extract `CommunityPortable.zip` in full. The optional installer is `CommunitySetup.exe`.

The public build has a generic icon, a separate installation identity and a development profile. Do not compare its hashes with the branded download. Rebuild from the root after editing the isolated reader or its dependencies so the desktop embeds the updated bundle digest. No editor, model, private SDK, existing SceneTrove binary or Git history is needed. AI components remain optional. Keep the build directory separate from user data.

## Verify the result

Check the exit status, tests and output ZIP digest. Extract into a fresh folder, create a disposable library and follow [Quick start](quick.md). Keep community packages distinct from official downloads.
