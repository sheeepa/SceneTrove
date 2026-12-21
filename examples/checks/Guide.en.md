# Shijing read-only checks

Local preview · Windows x64 · Protocol 1.0 · [中文](Guide.md)

## Use the sample

Open an asset with measurable dimensions. Choose Read-only extensions under its technical details or Manage read-only extensions under Sources & backups. Select Height.sjcheck. Compare the rules and SHA-256 with the provider's separate record. A publisher name is self-declared. Confirm the installation, enable the rule set, then check the current asset. A model taller than 1000 mm exceeds the sample limit. An unscaled OBJ has an unknown height. Pixel width is optional.

Cancel a check or close the window to discard a pending answer. Disabling keeps the declaration. Uninstalling removes local rules while preserving the original package, assets and plan choices.

## Build and try an update

Only the author needs PowerShell 7 and the .NET 10 SDK. Keep HeightCheck.cs and Make.ps1 together. Run these commands from a separate development folder, outside any asset library or UE project. Use a new output directory for each build. The project restores from locally installed targeting packs.

```powershell
./Make.ps1 -OutputFolder ./Example1 -HeightMm 1000 -Version 1
dotnet ./Example1/Build/bin/Release/net10.0/HeightCheck.dll simulate ./Example1/Height.sjcheck 1250
./Make.ps1 -OutputFolder ./Example2 -HeightMm 1500 -Version 2
```

The simulation reports heightMm high. Install the second file as an update, enable it again and repeat on a 1250 mm asset. It should pass. Edit id, publisher and checks in the example to create your own package. Increment the version for updates. To revert, disable and uninstall the update, then review and install the earlier package. Only share the .sjcheck file with authorized users.

## Contract

Use UTF-8 JSON without a BOM. Limit the document to 32 KiB and the recipe string to 4096 UTF-8 bytes. The complete schema is illustrated in HeightCheck.cs. Unknown structural fields are rejected. Use 3–52 lowercase ASCII letters, digits, dots and hyphens for id and publisher. Start with a letter. Avoid consecutive or trailing dots. Use a positive integer version. Protocol major is 1, minor is negotiated downward. The host range includes 1. Use windows-x64 and builtin:validate-v1, request validate and only measurements, and supply an empty dependency list.

Hash the unescaped UTF-8 recipe string with SHA-256 and store the lowercase hexadecimal digest. The sample compiler handles this. Use one to seven distinct fields. Bounds min and max are inclusive integers from 0 through 2147483647. A missing required field yields unknown. An optional field yields skip. Width, depth and height in millimeters use widthMm, depthMm and heightMm. Triangle and material counts use triangles and slots. For images use widthPx and heightPx.

## Runtime and troubleshooting

A trusted built-in process reads numerical declarations. Packages cannot supply arbitrary executables, scripts, libraries or dependency downloads. Only requested readings are populated. The local pipe carries two frames each way. Each frame is a 32-bit little-endian length followed by at most 16 KiB of UTF-8 JSON. The hello / ready exchange precedes validate. Results must match the operation, opaque token, scope, catalog, revision, generation and budget. The worker has a 3 second deadline and a 96 MiB process commit limit. The protocol is internal to the trusted interpreter. It provides no general sandbox for third-party native code.

Results are ok, low, high, unknown or skip. For InvalidInput check the schema. For CapabilityDenied check protocol, permissions and enablement. For Blocked verify digests and version order. For RevisionConflict or ScopeChanged reopen the current asset. For ProviderUnavailable refresh and check the worker. Three consecutive worker failures disable the package. Resolve the cause and enable it again.
