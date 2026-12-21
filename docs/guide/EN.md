[中文首页](../../README.md) · [Release notes](../../CHANGELOG.md) · [Feature roadmap](ROADMAP.md)

# Shijing for 3D artists

Link one parent folder to browse your UE packs, models and textures. Find props by name, in English or Chinese, or with a reference image. Compare dimensions, keep alternatives and prepare copies for a project.

<a href="https://github.com/sheeepa/Shijing/releases/download/v1.0.0-beta.15/Shijing-Setup.exe"><img width="342" src="../images/setup-en.png" alt="Download Shijing beta.15 for Windows x64, about 79 MB"></a>

[Portable ZIP](https://github.com/sheeepa/Shijing/releases/download/v1.0.0-beta.15/Shijing-win-x64.zip) · [All files](https://github.com/sheeepa/Shijing/releases/tag/v1.0.0-beta.15) · [Checksums](https://github.com/sheeepa/Shijing/releases/download/v1.0.0-beta.15/SHA256SUMS.txt) · [Offline guide](https://github.com/sheeepa/Shijing/releases/download/v1.0.0-beta.15/Guide-en.html)

![The English gallery inspecting a glTF armchair from Poly Haven](../images/gallery-15-en.png)

The nine [Poly Haven models](CREDITS.md) were read directly by Shijing beta.15. Bring your own files. No sample library is installed.

## Your first folder

1. Download **Setup** or extract the entire portable ZIP and open `Try/Shijing.Wpf.exe`. Both include the required .NET runtime. This is an unsigned Windows x64 beta. Verify the release and follow your device policy.
2. Create a new library outside your asset folders and UE projects. Upgrading from beta.14? Back up and keep the previous app and library for existing plans and favorites. Relink folders in the new library. You can reuse compatible AI components.
3. Start with name search. Link one folder of unpacked assets. Open **Asset packs** to review covers, counts and grouping. Manage a pack to split, merge, correct or pause it. Pausing retains folder scope. To link only a child, unlink its parent first.
4. Select **All assets** to search across packs. Use **Compare** for two to four candidates. Save confirmed choices and alternatives in a scene plan. In Details, check the source, record permissions and review similar items. No automatic deletion occurs.

## Optional AI

Name search, previews and Workshop work without AI. Smart Search adds about 1.87 GB for EmbeddingGemma 2 text and image search. Confirm the download to obtain runtime files from GitHub and PyPI, and weights from ModelScope or Hugging Face. No manual assembly is needed. Local queries use the CPU. Keep an additional 80 GiB free for indexing. Large libraries may take hours. Completed batches are searchable while indexing continues.

Qwen3-VL 2B descriptions add about 1.95 GB and extra indexing time. They are optional and can be inaccurate. A GPU pack is not included in this release. Try Fast first, then Deep. Use filters for hard constraints. Results can be empty or miss relevant items. For external image search use one PNG or JPEG up to 8 MiB and 2048 pixels per side.

## Formats and Workshop

- Static glTF 2.0 / GLB, OBJ with MTL and selected FBX 7.x meshes. Keep original relative dependencies. If OBJ units are unknown, set the source unit only after checking with the author. Skins, animation, compression and complex materials have limited support.
- Common static PNG, JPEG, TGA, scanline EXR and RGBE HDR images. Check linked textures in Project files. Model limits are 48 MiB per primary file, 96 MiB total and 500,000 triangles.
- Open **Workshop** from the current selection, basket or a saved plan. Review policy and suggestions. For packed maps, confirm the inputs, alpha and channel order. Preview every destination and write only when you have permission. Outputs go to a new folder under WorkshopCopies. Use History to inspect, withdraw or restore intact batches. Back up the files separately.
- UE project checks are read-only. Use a saved plan and choose a .uproject. Non-UE inputs require conversion. Material suggestions do not create UE assets. Confirm loading and dynamic references in the editor.

## Help and development

[Write a read-only check package](../../examples/checks/Guide.en.md) · [Build from source](../../BUILD.md) · [Third-party software](../../DEPENDENCIES.md) · [Privacy](../native/LIGHT_PRIVACY.md)

Local install and startup were checked. Independent PC and end-to-end internet setup remain unverified. For rollback close beta.15 and start the original version with its own library. [Report a problem](https://github.com/sheeepa/Shijing/issues/new/choose) with version and reproduction steps. Remove private paths, assets and credentials. [Report security issues privately](../../SECURITY.md).
