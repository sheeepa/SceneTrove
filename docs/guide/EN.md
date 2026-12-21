[← 拾景中文首页](../../README.md)　 /　 English

# Shijing for Unreal Engine artists

Search your own local UE asset folders in English or Chinese, or start with a reference image. Compare similar props across packs and save the choices for your next session.

<a href="https://github.com/sheeepa/Shijing/releases/download/v1.0.0-beta.14/Shijing-Setup.exe"><img width="342" src="../images/setup-en.png" alt="Download Shijing for Windows x64, 78 MB"></a>

[Portable ZIP](https://github.com/sheeepa/Shijing/releases/download/v1.0.0-beta.14/Shijing-win-x64.zip) · [English manual](https://github.com/sheeepa/Shijing/releases/download/v1.0.0-beta.14/Guide-en.html) · [Release and checksums](https://github.com/sheeepa/Shijing/releases/tag/v1.0.0-beta.14)

**Unsigned public beta 1.0.0-beta.14.** Windows may show an unknown publisher warning. Check the source and hashes, and follow your device policy. Independent clean-machine and end-to-end public download testing are still pending.

![The chair selected in Shijing with dimensions and source on the right](../images/detail-en.png)

The screenshots show Shijing with a demo catalog built from nine [Poly Haven models](CREDITS.md). We rendered the previews in Blender and measured the meshes offline. Shijing does not open glTF files directly or include these assets. Use the language button to switch between English and Chinese.

## Your first folder

1. Run Setup or fully extract the portable ZIP and open `Try/Shijing.Wpf.exe`. You do not need to download source code, Python or a separate .NET runtime.
2. Create a library in an empty folder separate from your assets. Back up before upgrading. Use Setup to copy a closed older library instead of modifying the original.
3. Link a folder of unpacked UE assets. Files remain in place. Try part of a known name. Press F1 for help.
4. Enable Smart Search when ready. Review the terms and confirm. Runtime files come from GitHub and PyPI. Weights come from ModelScope or Hugging Face. Search becomes available in batches. Check Tasks for progress.

## What needs AI?

Browsing, name searches, picks and scene plans work without models. Smart Search adds about 1.87 GB and supports Chinese, English and reference pictures. Allow an extra 80 GiB of free space for indexing. Large libraries can take hours. Queries run on your CPU. Local image captions are optional and add about 1.95 GB. You can search by image without installing captions.

Try `brown leather lounge chair` or choose a PNG or JPEG up to 2,048 pixels per side and 8 MiB. A short instruction can refine the reference. Results come from your library. Check the source item for dimensions and parts. Matches and generated captions can be wrong.

## A window seat for a riverside café

![Comparing the dimensions of a black armchair and a brown lounge chair](../images/compare-en.png)

Select two to four items to compare. You have 90 cm of space beside the window. At their original scale, the black armchair measures about 82 cm across, while the brown lounge chair needs 101 cm. Pick the black armchair and keep the other for a wider corner. Add your reasons and save a scene plan. Reopen it from Scene Plans. Select an existing project descriptor for a read-only dependency check of the saved choices. This build cannot import into UE or modify a project.

![The saved café plan with the armchair selected and the lounge chair kept as an alternative](../images/plan-en.png)

Pausing retains folder scope and verified progress. To link just a subfolder, unlink the parent first. Check affected plans before doing so. Originals stay on disk. Use the matching old program and library to roll back.

## Feedback and development

The proposed priorities are easier first-run downloads, clearer control over indexing, more reliable search and more actionable dependency reports. No dates are committed. [Roadmap draft in Chinese](ROADMAP.md) · [Privacy](../native/LIGHT_PRIVACY.md) · [Build from source](../../BUILD.md) · [Apache-2.0](../../LICENSE) · [Brand rights](../../TRADEMARKS.md) · [Third-party terms](../../DEPENDENCIES.md)

[Report an issue](https://github.com/sheeepa/Shijing/issues) with the version, steps, expected behavior and actual result. Remove personal paths, credentials, logs and private assets.
