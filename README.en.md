<h1 align="center">Shijing 拾景</h1>

<p align="center">Our ambition</p>
<h2 align="center">Build the world’s most comprehensive and powerful open-source asset manager, with the most modern architecture in its class.</h2>

<p align="center">
  <strong>One library for artists and AI agents, from the first reference image to the assets behind an entire project.</strong><br>
  Cross-library search · 3D and material inspection · Dependency tracking · Unreal and Blender round trips · MCP
</p>

<p align="center">
  <strong>Free and open source</strong> · Local-first · No account required · English &amp; Chinese · Windows 11 x64 · <strong>1.0 Public Preview</strong> · Unsigned
</p>

<p align="center">
  <a href="https://github.com/sheeepa/Shijing/releases/download/v1.0.0-preview.1/ShijingPortable.zip"><strong>Download portable ZIP</strong></a> ·
  <a href="https://github.com/sheeepa/Shijing/releases/download/v1.0.0-preview.1/ShijingSetup.exe">Windows installer</a> ·
  <a href="https://github.com/sheeepa/Shijing/releases/tag/v1.0.0-preview.1">Release &amp; checksums</a> ·
  <a href="QUICKSTART.md">Quick start</a> · <a href="#compare">35-tool comparison</a> · <a href="#design">Design</a> · <a href="#features">All features</a> · <a href="#architecture">Architecture</a> ·
  <a href="README.md">简体中文</a>
</p>

![Shijing’s local gallery showing individual PNG renders and a separate GLB chair, with six items in the basket](media/gallery-en.png)

<a name="compare"></a>

## Shijing vs. 34 tools · 01　Asset management and production

✅ Documented　 ✅⁺ Requires a component, plan or setup　 ❌ Explicit limitation　 — Unverified or not applicable

**Compare the feature on the left. Read down ⭐ Shijing for the details.** Checks apply to the row label. Blue captions show how Shijing implements it. Click a symbol for the source.

| Feature | [⭐ Shijing](guide/Compatibility.md) | [Connecter](https://connecterapp.com/) | [Eagle](https://en.eagle.cool/) | [Kstudio PM](https://3d-kstudio.com/product/project-manager/) | [Anchorpoint](https://www.anchorpoint.app/) | [P4 DAM](https://www.perforce.com/products/p4/p4-dam) | [Unity AM](https://docs.unity.com/en-us/asset-manager/basic-concepts) |
| :--- | :---: | :---: | :---: | :---: | :---: | :---: | :---: |
| Free commercial use¹ | [✅](TERMS.md) | [✅](https://designconnected.zendesk.com/hc/en-us/articles/10943377974930-Free-vs-Paid) | [❌](https://en.eagle.cool/support/article/eagle-pricing) | [❌](https://3d-kstudio.com/faq/whats-the-difference-between-the-demo-and-the-full-version/) | [❌](https://www.anchorpoint.app/pricing) | [❌](https://www.perforce.com/products/p4/pricing) | [✅⁺](https://docs.unity.com/en-us/cloud/asset-manager/asset-manager-licensing) |
| Works outside a DCC or engine | [✅](guide/Compatibility.md) | [✅](https://connecterapp.com/) | [✅](https://en.eagle.cool/) | [❌](https://3d-kstudio.com/faq/which-3d-programs-are-supported/) | [✅](https://docs.anchorpoint.app/assets/browser/) | [✅](https://www.perforce.com/products/p4/p4-dam) | [✅](https://docs.unity.com/en-us/asset-manager/get-started) |
| First setup and catalog offline | [✅](guide/Compatibility.md) | — | [❌](https://en.eagle.cool/support/article/can-i-use-eagle-without-an-internet-connection) | [❌](https://3d-kstudio.com/faq/how-do-i-transfer-my-license-to-the-another-computer/) | [❌](https://docs.anchorpoint.app/getting-started/faq/) | — | [❌](https://docs.unity.com/en-us/asset-manager/get-started) |
| No catalog server required | [✅](guide/Privacy.md) | [✅](https://designconnected.zendesk.com/hc/en-us/articles/10943377974930-Free-vs-Paid) | [✅](https://en.eagle.cool/support/article/why-does-eagle-use-a-centralized-library-structure) | [✅](https://3d-kstudio.com/product/project-manager/) | [❌](https://docs.anchorpoint.app/getting-started/faq/) | [❌](https://www.perforce.com/products/p4/p4-dam) | [❌](https://docs.unity.com/en-us/asset-manager/get-started) |
| Use local files in place | [✅](guide/Privacy.md)<br>[Group alternate formats](desktop/Modules/Relations/Application/ManualLinks.cs) | [✅](https://designconnected.zendesk.com/hc/en-us/articles/22574416824722-Adding-Folders-to-Connecter) | [❌](https://en.eagle.cool/support/article/why-does-eagle-use-a-centralized-library-structure) | [✅](https://3d-kstudio.com/product/project-manager/) | [✅](https://docs.anchorpoint.app/assets/browser/) | [❌](https://help.perforce.com/helix-core/helix-dam/current/content/HTH-Admin/DAM/choosing-how-store-helix-dam-assets.html) | [❌](https://docs.unity.com/en-us/asset-manager/single-asset) |
| Tags or categories | [✅](guide/Guide.en.md)<br>[Item overrides](desktop/Modules/Catalog) | [✅](https://designconnected.zendesk.com/hc/en-us/articles/11916717807762-Tags) | [✅](https://en.eagle.cool/) | [✅](https://3d-kstudio.com/product/project-manager/) | [✅](https://www.anchorpoint.app/pricing) | [✅](https://help.perforce.com/helix-core/helix-dam/2026.3.0/Content/HelixDAM-User/searching-for-assets.html) | [✅](https://docs.unity.com/en-us/asset-manager/basic-concepts) |
| Name or metadata search | [✅](guide/Guide.en.md)<br>[Size filters flag gaps](desktop/Modules/Search/Domain/ConditionEvidence.cs) | [✅](https://designconnected.zendesk.com/hc/en-us/articles/12981713976466-Overview-of-the-Search-and-Filtering-Functionalities) | [✅](https://en.eagle.cool/) | [✅](https://3d-kstudio.com/product/project-manager/) | [✅](https://www.anchorpoint.app/pricing) | [✅](https://help.perforce.com/helix-core/helix-dam/2026.3.0/Content/HelixDAM-User/searching-for-assets.html) | [✅](https://docs.unity3d.com/Packages/com.unity.asset-manager-for-unity@1.0/manual/index.html) |
| Batch rename, fields or tags | [✅](guide/Guide.en.md)<br>[Preview and undo](guide/Guide.en.md) | [✅](https://designconnected.zendesk.com/hc/en-us/articles/11916717807762-Tags) | [✅⁺](https://en.eagle.cool/blog/post/eagle-plugin-mcp-skill) | [✅](https://3d-kstudio.com/forum/project-manager-support/batch-manage-asset-files/) | — | [✅](https://help.perforce.com/helix-core/helix-dam/current/content/HelixDAM-User/add-tags-to-assets-in-collections.html) | [✅](https://docs.unity.com/en-us/asset-manager/bulk-metadata-editing) |
| Color search | [✅](guide/Guide.en.md)<br>[Color + dimensions](guide/Guide.en.md) | — | [✅](https://en.eagle.cool/) | [✅](https://3d-kstudio.com/product/project-manager/) | — | — | — |
| **Search by reference image** | [✅⁺](guide/Notices/Consent.md)<br>[Image + text together](desktop/Modules/Search) | — | [✅⁺](https://en.eagle.cool/support/article/ai-search) | [✅](https://3d-kstudio.com/product/project-manager/) | — | — | — |
| Semantic text search | [✅⁺](guide/Notices/Consent.md)<br>[Bilingual across libraries](desktop/Modules/Search) | — | [✅⁺](https://en.eagle.cool/support/article/ai-search) | [✅](https://3d-kstudio.com/product/project-manager/) | — | — | — |
| Linked AI runs locally² | [✅⁺](guide/Notices/Consent.md)<br>[On-demand deep search](guide/Notices/Consent.md) | [✅⁺](https://connecterapp.com/8-3-landing-page) | [✅⁺](https://en.eagle.cool/support/article/ai-search) | [✅](https://3d-kstudio.com/product/project-manager/) | [❌](https://docs.anchorpoint.app/assets/ai-tagging/) | — | — |
| 3D previews or thumbnails | [✅](guide/Compatibility.md) | [✅](https://connecterapp.com/subscriptions) | [✅](https://en.eagle.cool/support/article/supported-3d-file-formats-for-thumbnail-preview-what-about-3ds-max-and-maya) | [✅](https://3d-kstudio.com/product/project-manager/) | [✅](https://docs.anchorpoint.app/assets/browser/) | [✅](https://www.perforce.com/products/p4/p4-dam) | [✅](https://docs.unity.com/en-us/asset-manager/preview-generation-3d-model) |
| Interactive 3D viewing | [✅](guide/Compatibility.md)<br>[Inspect material slots](guide/Guide.en.md) | [✅](https://connecterapp.com/subscriptions) | [✅⁺](https://community-en.eagle.cool/plugin/d3fefc3d-31e3-40d7-aad5-67c18bbee57f) | [✅](https://3d-kstudio.com/product/project-manager/) | [✅](https://docs.anchorpoint.app/lore/reviews/) | [✅](https://www.perforce.com/products/p4/p4-dam) | [✅](https://docs.unity.com/en-us/asset-manager/asset-manager-collaboration/viewer-ui-ref) |
| 3D wireframe | [✅](guide/Guide.en.md)<br>[Clay and wireframe](guide/Guide.en.md) | — | [✅⁺](https://community-en.eagle.cool/plugin/d3fefc3d-31e3-40d7-aad5-67c18bbee57f) | — | [✅](https://docs.anchorpoint.app/lore/reviews/) | [✅](https://www.perforce.com/products/p4/p4-dam) | [✅](https://docs.unity.com/en-us/asset-manager/asset-manager-collaboration/viewer-ui-ref) |
| Normals or UV inspection | [✅](guide/Guide.en.md)<br>[Face normals + UVs](guide/Guide.en.md) | — | — | — | [✅](https://docs.anchorpoint.app/lore/reviews/) | — | [✅](https://docs.unity.com/en-us/asset-manager/asset-manager-collaboration/material-channels) |
| Texture tiling check | [✅](guide/Guide.en.md)<br>[Channels and seams](guide/Guide.en.md) | [✅](https://connecterapp.com/subscriptions) | — | — | — | — | — |
| External references or dependencies | [✅](desktop/Modules/Relations)<br>[Model → material → map](desktop/Modules/Relations) | [✅](https://designconnected.zendesk.com/hc/en-us/articles/39457986207890-External-References-View) | — | [✅](https://3d-kstudio.com/product/project-manager/) | — | [✅](https://www.perforce.com/products/p4/p4-dam) | [✅](https://docs.unity.com/en-us/asset-manager/asset-dependencies) |
| **Flag missing referenced files** | [✅](desktop/Modules/Relations)<br>[Preflight a selection](guide/Guide.en.md) | [✅](https://designconnected.zendesk.com/hc/en-us/articles/39457986207890-External-References-View) | — | [✅](https://3d-kstudio.com/faq/how-find-material-object-with-missing-texture-map/) | — | [✅⁺](https://help.perforce.com/helix-core/helix-dam/2026.1.0/Content/HelixDAM-User/auto-identify-referenced-assets.html) | — |
| **Reverse dependency lookup** | [✅](desktop/Modules/Relations)<br>[Trace shared maps](desktop/Modules/Relations) | — | — | [✅](https://3d-kstudio.com/faq/how-find-material-object-with-missing-texture-map/) | — | — | [✅](https://docs.unity.com/en-us/asset-manager/dependency-viewer) |
| **Bundle or download dependencies** | [✅](guide/Guide.en.md)<br>[Check name clashes](guide/Guide.en.md) | [✅⁺](https://connecterapp.com/unreal-engine-integration) | — | [✅](https://3d-kstudio.com/faq/batch-archive-3d-files/) | — | [✅](https://www.perforce.com/products/p4/p4-dam) | [✅](https://docs.unity.com/en-us/asset-manager/whats-new) |
| **Versions or revision comparison** | [✅](desktop/Modules/Relations/Application/VersionComparison.cs)<br>[Pin revisions across libraries](desktop/Modules/Selection/Application/CollectionRules.cs) | [✅⁺](https://designconnected.zendesk.com/hc/en-us/articles/10902795121426-Adding-Asset-Versions-to-the-Version-Control) | — | — | [✅](https://docs.anchorpoint.app/lore/reviews/) | [✅](https://www.perforce.com/products/p4/p4-dam) | [✅](https://docs.unity.com/en-us/asset-manager/basic-concepts) |
| **Unreal Engine integration** | [✅⁺](guide/UE.md)<br>[Return UE selections](guide/UE.md) | [✅⁺](https://connecterapp.com/unreal-engine-integration) | — | — | [✅⁺](https://docs.anchorpoint.app/integrations/unreal/) | — | — |
| **Available Blender integration** | [✅⁺](guide/Blender.md)<br>[Protect reused assets](guide/Blender.md) | [✅⁺](https://wf.connecterapp.com/blender-integration) | — | — | — | [❌](https://help.perforce.com/helix-core/landing/helix-dam/index.html) | [✅⁺](https://docs.unity.com/en-us/asset-manager/blender/integration-blender) |
| **MCP access** | [✅⁺](guide/MCP.md)<br>[Separate path and file grants](guide/MCP.md) | [✅⁺](https://connecterapp.com/8-3-landing-page) | [✅⁺](https://en.eagle.cool/blog/post/eagle-plugin-mcp-skill) | — | — | [✅⁺](https://help.perforce.com/helix-core/helix-dam/current/Content/HTH-Admin/DAM/configure-p4dam-to-p4-mcp.html) | — |
| **Edit tags via MCP** | [✅⁺](guide/MCP.md)<br>[Revoke access or undo edits](guide/MCP.md) | — | [✅⁺](https://en.eagle.cool/blog/post/eagle-plugin-mcp-skill) | — | — | [✅⁺](https://help.perforce.com/helix-core/helix-dam/current/Content/HTH-Admin/DAM/configure-p4dam-to-p4-mcp.html) | — |
| Open-source core³ | [✅](LICENSE) | [❌](https://designconnected.zendesk.com/hc/en-us/articles/23371823807122-Connecter-Desktop-App-and-Connecter-Suite-End-User-License-Agreement-EULA) | [❌](https://en.eagle.cool/eula) | [❌](https://3d-kstudio.com/support/license-terms/) | [❌](https://www.anchorpoint.app/policies/eula) | — | [❌](https://unity.com/legal/terms-of-service) |
| Team Git file locking | [❌](guide/Compatibility.md) | — | — | — | [✅⁺](https://www.anchorpoint.app/pricing) | — | — |
| Step through video or animation | [❌](guide/Compatibility.md) | — | [✅](https://en.eagle.cool/support/article/video-player) | — | [✅](https://docs.anchorpoint.app/lore/reviews/) | [✅](https://www.perforce.com/products/p4/p4-dam) | — |

¹ Free commercial use excludes trials. Connecter offers a Personal Workspace. Unity AM has [plan eligibility](https://unity.com/products) and usage limits. Anchorpoint’s free tier is non-commercial. P4 DAM costs extra on P4 Scale. Kstudio PM is Project Manager for 3ds Max. Unity AM is Unity Cloud Asset Manager.

² Compare the linked implementations. Connecter 8.3 can tag locally. The Anchorpoint tagging action calls OpenAI. Eagle’s wireframe check covers its VRM extension. P4 DAM needs P4 Render 2025.4 or later to flag missing files. Its [Blender instructions](https://help.perforce.com/helix-core/helix-dam/current/Content/HelixDAM-User/integrating-with-Blender-using.html) remain online, but [the original plug-in is no longer available](https://help.perforce.com/helix-core/landing/helix-dam/index.html).

³ Open source refers to the right to modify and redistribute the core application. A public plug-in or source access alone does not qualify. [Compare 28 more tools](#more-tools) · [Four Shijing workflows](#highlights)

<a name="design"></a>

## Design philosophy · Remember why an asset was chosen

**Six months after you shipped a scene, could you reconstruct it?** Which revision did you use? Which textures were shared? If you replace one wood grain map, what changes in the room?

Three design decisions follow from those questions.

- **Organize objects while keeping files in place.** A chair can have an FBX, a GLB and several maps. Confirm which files represent the same object, set a preferred representation or unlink it. Collapse the gallery card while retaining the exact files for delivery.
- **Let AI suggest. Let evidence decide.** A reference image can find similar chairs. Measured geometry tells you which ones fit. Unknown units stay unknown, missing maps stay visible and an empty result is valid.
- **Make deliveries traceable.** Keep the revision and selection notes. Review dependencies and permissions before writing. Save the receipt. After a disconnect, check the original operation before retrying. Protect later edits when withdrawing a batch.

<a name="highlights"></a>

## Key highlights · What sets Shijing apart

**In-place catalogs × local multimodal search × reverse dependency lookup × Unreal and Blender round trips × revocable MCP access × an open-source desktop**

Shijing is the only tool for which we could verify all six capabilities in the sources linked here. Other tools share individual features. Here’s how Shijing puts them together in practice.

| The task | How the pieces work together |
| --- | --- |
| **01　Build a scene shortlist** | Pick assets from several approved libraries. Save choices and alternatives together. External entries pin a reference and revision. A replaced original triggers review instead of silently changing the scene plan. |
| **02　Trace the impact of one texture** | Follow a mesh to its materials and maps, then go back from a shared texture to the models that use it. Check missing files and revision differences within the known, authorized graph. |
| **03　Delegate selection without handing over originals** | Grant an assistant access to just two packs. Ask it to search by image and dimensions. Searching does not grant access to original bytes or file paths. Revoke each connection independently. [MCP permissions](guide/MCP.md) |
| **04　Bring project work back into the library** | Deliver to [Unreal](guide/UE.md) or [Blender](guide/Blender.md). Reopen to check imports and reuse. Return selected project assets for the next scene. Withdrawal applies only to eligible new items in that batch. |

**You stay in control.** Search by name, inspect and retrieve originals without AI or uploading the files. See the [feature guide](#features) for the requirements for smart search, editor integrations and MCP.

<a name="more-tools"></a>

## Compare another 28 tools by workflow

✅ Documented · ✅⁺ Conditional · ❌ Explicit limitation · — Unverified or outside scope.

### 02　Engines, DCCs and scene search

| Feature | [⭐ Shijing](guide/Compatibility.md) | [UE Content Browser](https://dev.epicgames.com/documentation/en-us/unreal-engine/content-browser-in-unreal-engine) | [Blender Asset Browser](https://docs.blender.org/manual/en/5.0/editors/asset_browser.html) | [Polygonflow Dash](https://www.polygonflow.io/) | [USD Search](https://github.com/NVIDIA-Omniverse/usd-search) |
| :--- | :---: | :---: | :---: | :---: | :---: |
| Search without launching the host | [✅](guide/Guide.en.md) | [❌](https://dev.epicgames.com/documentation/en-us/unreal-engine/content-browser-in-unreal-engine) | [❌](https://docs.blender.org/manual/en/5.0/editors/asset_browser.html) | [❌](https://www.polygonflow.io/documentation/getting-started/quickstart) | [✅](https://github.com/NVIDIA-Omniverse/usd-search) |
| Tags or collections | [✅](guide/Guide.en.md) | [✅](https://dev.epicgames.com/documentation/en-us/unreal-engine/content-browser-in-unreal-engine) | [✅](https://docs.blender.org/manual/en/5.0/editors/asset_browser.html) | [✅](https://www.polygonflow.io/) | [✅](https://github.com/NVIDIA-Omniverse/usd-search) |
| AI search or tagging | [✅⁺](guide/Notices/Consent.md) | [✅⁺](https://dev.epicgames.com/documentation/en-us/unreal-engine/content-browser-in-unreal-engine) | — | [✅](https://www.polygonflow.io/) | [✅](https://github.com/NVIDIA-Omniverse/usd-search) |
| Reference image search | [✅⁺](guide/Notices/Consent.md) | — | — | — | [✅](https://github.com/NVIDIA-Omniverse/usd-search) |
| Read dimensions or bounds | [✅](guide/Guide.en.md) | [✅](https://dev.epicgames.com/documentation/en-us/unreal-engine/static-mesh-editor-ui-in-unreal-engine) | [✅⁺](https://docs.blender.org/manual/en/2.80/scene_layout/object/properties/transforms.html) | — | [✅](https://github.com/NVIDIA-Omniverse/usd-search) |
| Model or scene previews | [✅](guide/Compatibility.md) | [✅](https://dev.epicgames.com/documentation/en-us/unreal-engine/static-mesh-editor-ui-in-unreal-engine) | [✅](https://docs.blender.org/manual/en/5.0/editors/asset_browser.html) | [✅](https://www.polygonflow.io/) | [✅](https://github.com/NVIDIA-Omniverse/usd-search) |
| Inspect or include dependencies | [✅](desktop/Modules/Relations) | [✅](https://dev.epicgames.com/documentation/en-us/unreal-engine/reference-viewer-in-unreal-engine) | [✅](https://docs.blender.org/manual/en/5.0/editors/asset_browser.html) | [✅](https://www.polygonflow.io/documentation/advanced/release-notes/dash-1.7.0) | [✅⁺](https://github.com/NVIDIA-Omniverse/usd-search) |
| Revision comparison | [✅](desktop/Modules/Relations/Application/VersionComparison.cs) | [✅⁺](https://dev.epicgames.com/documentation/unreal-engine/ue-diff-tool-in-unreal-engine) | — | — | — |
| Reuse UE assets across projects | [✅⁺](guide/UE.md) | [✅](https://dev.epicgames.com/documentation/en-us/unreal-engine/content-browser-in-unreal-engine) | — | [✅⁺](https://www.polygonflow.io/documentation/how-it-works/centralized-asset-browser) | — |
| MCP integration | [✅⁺](guide/MCP.md) | [✅⁺](https://dev.epicgames.com/documentation/unreal-engine/unreal-mcp-in-unreal-editor) | — | — | — |
| Open-source implementation | [✅](LICENSE) | [❌](https://www.unrealengine.com/eula/unrealengine) | [✅](https://github.com/blender/blender/blob/main/COPYING) | — | [✅](https://github.com/NVIDIA-Omniverse/usd-search) |

### 03　Design assets and reference libraries

| Feature | [⭐ Shijing](guide/Compatibility.md) | [Billfish](https://www.billfish.cn/) | [Pixcall](https://pixcall.com/) | [Bridge](https://www.adobe.com/products/bridge.html) | [PureRef](https://www.pureref.com/handbook/features/) | [Allusion](https://github.com/allusion-app/Allusion) | [TagStudio](https://github.com/TagStudioDev/TagStudio) |
| :--- | :---: | :---: | :---: | :---: | :---: | :---: | :---: |
| Tags or groups | [✅](guide/Guide.en.md) | [✅](https://www.billfish.cn/) | [✅](https://pixcall.com/) | [✅](https://www.adobe.com/products/bridge.html) | [✅](https://www.pureref.com/handbook/features/) | [✅](https://allusion-app.github.io/) | [✅](https://github.com/TagStudioDev/TagStudio) |
| Metadata filtering | [✅](guide/Guide.en.md) | [✅](https://www.billfish.cn/product) | [✅](https://pixcall.com/) | [✅](https://www.adobe.com/products/bridge.html) | — | [✅](https://allusion-app.github.io/) | [✅](https://github.com/TagStudioDev/TagStudio) |
| Color search | [✅](guide/Guide.en.md) | [✅](https://www.billfish.cn/product) | [✅](https://pixcall.com/) | — | — | — | — |
| Similar images or visual deduplication | [✅⁺](guide/Notices/Consent.md) | [✅](https://www.billfish.cn/) | [✅⁺](https://docs.pixcall.com/docs/desktop-client/file-deduplication) | — | — | — | — |
| 3D file previews | [✅](guide/Compatibility.md) | — | [✅⁺](https://pixcall.com/) | — | — | — | [✅](https://github.com/TagStudioDev/TagStudio) |
| Reference files or folders in place | [✅](guide/Privacy.md) | [✅](https://www.billfish.cn/help/suoyinsucai) | [✅](https://docs.pixcall.com/docs/files-folders/library) | [✅](https://www.adobe.com/products/bridge.html) | [✅⁺](https://www.pureref.com/handbook/images/) | [✅](https://allusion-app.github.io/) | [✅](https://docs.tagstud.io/libraries/) |
| Start without a vendor account | [✅](guide/Compatibility.md) | — | [✅](https://docs.pixcall.com/docs/files-folders/library) | [❌](https://helpx.adobe.com/bridge/desktop/get-started/technical-requirements.html) | — | — | — |
| Built-in cloud sync | [❌](guide/Privacy.md) | — | [✅⁺](https://pixcall.com/) | — | — | — | — |
| Freeform reference board | [❌](guide/Guide.en.md) | — | — | — | [✅](https://www.pureref.com/handbook/features/) | — | — |
| Open-source core | [✅](LICENSE) | — | — | [❌](https://www.adobe.com/legal/terms.html) | [❌](https://pureref.com/license.php) | [✅](https://github.com/allusion-app/Allusion) | [✅](https://github.com/TagStudioDev/TagStudio) |

### 04　Photography and self-hosted libraries

| Feature | [⭐ Shijing](guide/Compatibility.md) | [digiKam](https://www.digikam.org/about/) | [XnView MP](https://www.xnview.com/en/xnviewmp/) | [Lightroom](https://helpx.adobe.com/lightroom/desktop/organize-photos/organize-photos.html) | [Immich](https://github.com/immich-app/immich) | [PhotoPrism](https://www.photoprism.app/features) | [Synology Photos](https://www.synology.com/en-global/dsm/feature/photos) |
| :--- | :---: | :---: | :---: | :---: | :---: | :---: | :---: |
| Albums, collections or groups | [✅](guide/Guide.en.md) | [✅](https://www.digikam.org/about/) | [✅](https://www.xnview.com/en/faq/) | [✅](https://helpx.adobe.com/lightroom/desktop/organize-photos/organize-photos.html) | [✅](https://github.com/immich-app/immich) | [✅](https://www.photoprism.app/features) | [✅](https://www.synology.com/en-global/dsm/feature/photos) |
| Metadata search | [✅](guide/Guide.en.md) | [✅](https://www.digikam.org/about/) | [✅](https://www.xnview.com/en/xnviewmp/) | [✅](https://helpx.adobe.com/lightroom/desktop/organize-photos/organize-photos.html) | [✅](https://docs.immich.app/features/searching/) | [✅](https://www.photoprism.app/features) | [✅](https://www.synology.com/en-global/dsm/feature/photos) |
| Natural language search | [✅⁺](guide/Notices/Consent.md) | [✅⁺](https://docs.digikam.org/en/left_sidebar/search_view.html) | — | [✅](https://helpx.adobe.com/lightroom/desktop/organize-photos/organize-photos.html) | [✅](https://docs.immich.app/features/searching/) | — | — |
| Visual matching, sorting or stacking | [✅⁺](guide/Notices/Consent.md) | [✅](https://docs.digikam.org/en/left_sidebar/similarity_view.html) | [✅](https://www.xnview.com/en/faq/) | — | [✅](https://docs.immich.app/features/duplicates-utility/) | [✅](https://docs.photoprism.app/developer-guide/metadata/perceptual-hashes/) | [✅](https://www.synology.com/en-us/dsm/7.4/software_spec/synology_photos) |
| Face recognition | [❌](guide/Guide.en.md) | [✅](https://docs.digikam.org/en/left_sidebar/people_view.html) | — | [✅](https://helpx.adobe.com/lightroom/desktop/organize-photos/people-view.html) | [✅](https://github.com/immich-app/immich) | [✅](https://www.photoprism.app/features) | [✅](https://www.synology.com/en-global/dsm/feature/photos) |
| Revision history or revert to original | [✅](desktop/Modules/Relations/Application/VersionComparison.cs) | [✅](https://docs.digikam.org/en/right_sidebar/versions_view.html) | — | [✅](https://helpx.adobe.com/lightroom/web/share-your-work/review-and-download/view-versions.html) | [✅](https://docs.immich.app/features/editing/) | — | — |
| Browse locally without a server | [✅](guide/Privacy.md) | [✅](https://www.digikam.org/about/) | [✅](https://www.xnview.com/en/xnviewmp/) | [✅⁺](https://helpx.adobe.com/lightroom/desktop/add-import-and-capture-photos/access-photos.html) | [❌](https://docs.immich.app/install/requirements/) | [❌](https://docs.photoprism.app/getting-started/) | [❌](https://www.synology.com/en-us/dsm/7.4/software_spec/synology_photos) |
| Free for commercial work¹ | [✅](TERMS.md) | [✅](https://www.digikam.org/about/) | [❌](https://www.xnview.com/en/faq/) | [❌](https://www.adobe.com/products/photoshop-lightroom/free-trial-download.html) | — | — | — |
| Open-source implementation | [✅](LICENSE) | [✅](https://www.digikam.org/about/) | — | [❌](https://www.adobe.com/legal/terms.html) | [✅](https://github.com/immich-app/immich) | [✅](https://github.com/photoprism/photoprism) | [❌](https://www.synology.com/en-us/company/legal/terms_EULA) |

Visual matching includes similar-image detection, sorting or stacking. Lightroom’s local browsing refers to the Local tab. PhotoPrism also offers [read-only library queries over MCP](https://docs.photoprism.app/getting-started/advanced/mcp/).

### 05　Team digital asset management

| Feature | [⭐ Shijing](guide/Compatibility.md) | [ResourceSpace](https://www.resourcespace.com/) | [Daminion](https://daminion.net/) | [Bynder](https://www.bynder.com/en/products/digital-asset-management/) | [Canto](https://www.canto.com/) | [Iconik](https://www.iconik.io/) |
| :--- | :---: | :---: | :---: | :---: | :---: | :---: |
| Metadata management | [✅](guide/Guide.en.md) | [✅](https://www.resourcespace.com/) | [✅](https://daminion.net/) | [✅](https://www.bynder.com/en/products/digital-asset-management/) | [✅](https://www.canto.com/) | [✅](https://www.iconik.io/) |
| AI search or tagging | [✅⁺](guide/Notices/Consent.md) | [✅⁺](https://www.resourcespace.com/knowledge-base/plugins/clip-ai-smart-search) | [✅](https://daminion.net/) | [✅](https://www.bynder.com/en/products/digital-asset-management/) | [✅⁺](https://www.canto.com/product/ai-visual-search/) | [✅](https://www.iconik.io/) |
| Visual similarity matching | [✅⁺](guide/Notices/Consent.md) | [✅⁺](https://www.resourcespace.com/knowledge-base/plugins/clip-ai-smart-search) | [✅](https://daminion.net/) | [✅](https://support.bynder.com/hc/en-us/articles/13812016590354-Search-by-Image) | [✅⁺](https://www.canto.com/product/ai-visual-search/) | — |
| 3D model inspection | [✅](guide/Compatibility.md) | — | [✅](https://daminion.net/docs/3d-asset-management/exploring-the-3d-viewer/) | [✅⁺](https://support.bynder.com/hc/en-us/articles/360013931519-Enable-3D-Model-Viewer-in-Asset-Bank) | — | — |
| Versions or metadata rollback | [✅](desktop/Modules/Relations/Application/VersionComparison.cs) | [✅⁺](https://www.resourcespace.com/knowledge-base/user/version-control) | [✅](https://daminion.net/) | [✅](https://support.bynder.com/hc/en-us/articles/360016051239-View-Assets-in-the-Asset-Bank) | [✅](https://support.canto.com/hc/en-us/articles/23002229743889-How-Versions-work) | [✅](https://www.iconik.io/) |
| MCP access | [✅⁺](guide/MCP.md) | [✅](https://www.resourcespace.com/knowledge-base/api/mcp) | — | [✅](https://support.bynder.com/hc/en-us/articles/39027548047890-Understanding-Bynder-MCP) | [✅](https://support.canto.com/hc/en-us/articles/53828872099217-How-to-Set-up-DAM-MCP) | [✅](https://app.iconik.io/mcp/docs/) |
| Online review or annotation | [❌](guide/Privacy.md) | [✅](https://www.resourcespace.com/glossary/collaboration_tools) | [✅](https://daminion.net/docs/web-client/commenting/) | [✅](https://www.bynder.com/en/products/digital-asset-management/) | [✅](https://www.canto.com/) | [✅](https://www.iconik.io/) |
| Catalog without a server | [✅](guide/Privacy.md) | [❌](https://www.resourcespace.com/knowledge-base/systemadmin/general_requirements) | [❌](https://daminion.net/) | [❌](https://support.bynder.com/hc/en-us/articles/360015350120-Bynder-Solutions) | [❌](https://www.canto.com/cumulus/) | [❌](https://www.iconik.io/faqs) |
| Open-source implementation | [✅](LICENSE) | [✅](https://www.resourcespace.com/) | — | — | — | — |

### 06　Production tracking and review

| Feature | [⭐ Shijing](guide/Compatibility.md) | [Frame.io](https://frame.io/) | [Kitsu](https://github.com/cgwire/kitsu) | [Autodesk Flow](https://www.autodesk.com/products/flow-production-tracking/overview) |
| :--- | :---: | :---: | :---: | :---: |
| Asset or media management | [✅](guide/Guide.en.md) | [✅](https://frame.io/) | [✅](https://github.com/cgwire/kitsu) | [✅](https://www.autodesk.com/products/flow-production-tracking/overview) |
| Revisions or review versions | [✅](desktop/Modules/Relations/Application/VersionComparison.cs) | [✅](https://help.frame.io/en/articles/9101068-versioning-in-frame-io) | [✅](https://kitsu.cg-wire.com/guides/review-publishing/playlist/) | [✅](https://help.autodesk.com/cloudhelp/ENU/SG-Supervisor-Artist/files/sa-review-approval/SG_Supervisor_Artist_sa_review_approval_sa_submitting_work_html.html) |
| Online team review | [❌](guide/Privacy.md) | [✅](https://frame.io/) | [✅](https://kitsu.cg-wire.com/guides/review-publishing/playlist/) | [✅](https://www.autodesk.com/products/flow-production-tracking/overview) |
| Production task assignment | [❌](guide/Guide.en.md) | [✅](https://frame.io/) | [✅](https://kitsu.cg-wire.com/guides/production/assign-tasks/) | [✅](https://help.autodesk.com/cloudhelp/ENU/SG-Producer/files/pr-scheduling-tasks/SG_Producer_pr_scheduling_tasks_pr_tasks_pipeline_steps_html.html) |
| Media transcription | [❌](guide/Compatibility.md) | [✅](https://frame.io/) | — | — |
| Open-source implementation | [✅](LICENSE) | [❌](https://frame.io/terms) | [✅](https://github.com/cgwire/kitsu) | [❌](https://www.autodesk.com/company/terms-of-use/en/general-terms) |

### 07　Marketplaces and content catalogs

| Feature | [⭐ Shijing](guide/Compatibility.md) | [Fab](https://dev.epicgames.com/documentation/en-us/fab/fab-documentation) | [Cargo](https://kitbash3d.com/pages/cargo) | [Chaos Cosmos](https://www.chaos.com/cosmos) | [Blendkit](https://www.blendkit.com/) |
| :--- | :---: | :---: | :---: | :---: | :---: |
| Browse 3D assets | [✅](guide/Compatibility.md) | [✅](https://dev.epicgames.com/documentation/en-us/fab/fab-documentation) | [✅](https://kitbash3d.com/pages/cargo) | [✅](https://www.chaos.com/cosmos) | [✅](https://www.blendkit.com/) |
| Reference image matching | [✅⁺](guide/Notices/Consent.md) | — | [✅](https://kitbash3d.com/pages/cargo) | — | — |
| Rotate in preview or placement | [✅](guide/Compatibility.md) | [✅](https://dev.epicgames.com/documentation/fab/using-the-3d-editor-in-fab) | [✅⁺](https://help.kitbash3d.com/en/articles/10628400-cargo-changelog) | — | [✅⁺](https://www.blendkit.com/blendkit-for-unreal/) |
| Unreal Engine workflow | [✅⁺](guide/UE.md) | [✅](https://dev.epicgames.com/documentation/en-us/fab/fab-documentation) | [✅](https://kitbash3d.com/pages/cargo) | — | [✅⁺](https://www.blendkit.com/blendkit-for-unreal/) |
| Blender workflow | [✅⁺](guide/Blender.md) | [✅⁺](https://dev.epicgames.com/documentation/fab/exporting-assets-from-fab-in-launcher) | [✅](https://kitbash3d.com/pages/cargo) | [✅⁺](https://support.chaos.com/hc/en-us/articles/36717373170833-What-V-Ray-features-are-available-in-V-Ray-for-Blender) | [✅](https://www.blendkit.com/) |
| Core workflow offline | [✅](guide/Privacy.md) | [❌](https://dev.epicgames.com/documentation/fab/purchasing-and-downloading-assets-in-fab) | [❌](https://help.kitbash3d.com/en/articles/7833705-error-106-no-internet-connection) | [❌](https://support.chaos.com/hc/en-us/articles/4403298155281-Can-I-use-the-Cosmos-Library-offline) | — |
| Get assets without sign-in⁴ | [✅](guide/Compatibility.md) | [❌](https://dev.epicgames.com/documentation/fab/purchasing-and-downloading-assets-in-fab) | [❌](https://help.kitbash3d.com/en/articles/7204303-using-cargo-sign-in-and-sign-up) | [❌](https://documentation.chaos.com/space/VRHINO/116129907/Chaos%20Cosmos%20Browser) | [❌](https://www.blendkit.com/blendkit-for-unreal/) |
| In-app asset purchases | [❌](guide/Guide.en.md) | [✅](https://dev.epicgames.com/documentation/en-us/fab/fab-documentation) | [✅](https://help.kitbash3d.com/en/articles/7833678-how-to-access-purchased-kits) | — | [✅](https://www.blendkit.com/become-creator/) |

⁴ Shijing retrieves authorized local originals. Marketplaces supply catalog items. Sign-in checks cover Chaos Cosmos in V-Ray for Rhino and Blendkit in UE. Cargo supports orbiting 3D splats. Blendkit rotates assets during placement.

These comparisons use public product documentation, not matched performance tests. Scope varies with versions and plug-ins. [Suggest a correction with a source](https://github.com/sheeepa/Shijing/issues/new?template=03-suggestion.md) · [Back to the first table](#compare)

<a name="features"></a>

## Inside Shijing 1.0 · 21 workflows, 84 things to try

**One free, open-source app, from first scan to editor handoff and back.** Pick a familiar asset pack and follow it through the table.

| Area | ① | ② | ③ | ④ |
| :--- | :--- | :--- | :--- | :--- |
| **Intake** | Link folders in place | Collect copies | Drop files or folders | Collect from ZIP |
| **Sources** | Scan in batches | Search indexed batches | Browse offline records | Verify media on reconnect |
| **Identity** | Distinguish assets from files | Link alternate formats | Pick a preferred format | Unlink mistaken matches |
| **Packs** | Assign a primary pack | Group by directory | Share pack metadata | Keep item exceptions |
| **Metadata** | Nested tags and aliases | Ratings and notes | Custom fields | Track sources and rights |
| **Batch edits** | CSV / JSON exchange | Preview changes | Check revisions | Undo the last batch |
| **Search** | Names and paths | Titles and tags | Explain matches | Save smart collections |
| **Filters** | Width, depth and height | Color and format | Combine or exclude rules | Flag unknown values |
| **Local AI⁺** | English or Chinese text | Image search | Image + text | Explicit deep review |
| **Selection** | Scope access by pack | Read-only cross-library search | Shared basket | Pin revisions in collections |
| **Decisions** | Compare 2–4 items | Picks and alternatives | Record decisions | Flag stale links |
| **3D inspection** | Material and clay | Wireframe and face normals | UV checker | Isolate a material slot |
| **Mesh details** | Triangle and position counts | Measured size and units | Switch lighting rigs | Save a view as the cover |
| **Textures** | Isolate RGBA channels | Check tiling and seams | Normals and ORM | Preview on a sphere |
| **Dependencies** | Trace model to map | Find known users | Find shared or missing files | Compare revisions |
| **Validation** | Check a selection | JSON rule presets | Check units and bounds | Export batch reports |
| **File delivery** | Export originals | Include dependencies | Check name conflicts | Keep receipts |
| **Editor exchange⁺** | Preflight and simulation | Return a UE selection | Return Blender assets | Guarded withdrawal |
| **MCP clients⁺** | Pair on desktop | Grant per operation | Separate path and file access | Revoke per connection |
| **Recovery** | Verify backup before upgrade | Migration ZIP | Restore separately | Reauthorize sources |
| **Jobs** | Pause and resume | Cancel indexing | Set preview cache size | Release idle AI workers |

**⁺** Smart search needs a [compatible local component and index](guide/Notices/Consent.md). [MCP](guide/MCP.md) is off by default. [Unreal](guide/UE.md) and [Blender](guide/Blender.md) integrations are separate downloads for the [tested host versions](guide/Compatibility.md). A missing measurement stays unknown. Shijing tracks usage rights you record and cannot grant a license for an asset.

## From reference to project, one chair at a time

You have **70 cm of wall space**. You remember a green chair with a yellow cushion. The filename is a mystery. The render looks perfect, but you still need to know how wide the mesh is, how much geometry it adds and whether the textures are there.

**Take the GLB in the screenshot below.** At 641 mm wide, it leaves 59 mm to spare in a 700 mm gap. You can also see 3,536 triangles, four material slots and four preview textures before you open a project.

![Shijing’s 3D viewer showing a lounge chair measuring 641 × 681 × 914 mm, with 3,536 triangles and four material slots](media/model-zh.png)

*The square renders in the gallery are PNGs. Here the 3D viewer shows the mesh itself, with the interface set to Chinese. Lighting is simplified. Check the final material in your target editor.*

| What you need to know | Try this in Shijing |
| --- | --- |
| What if I only remember the look? | Search names, relative paths, titles and tags. With the optional local search component, try a description in English or Chinese, a reference image or both. |
| Will it fit? | Set the maximum width to **700 mm**. Narrow by depth, height, dominant color or format. Items with unknown measurements stay separate. Save a frequent filter as a smart collection. |
| Which one should I keep? | Compare **two to four** assets side by side. In the viewer, use <kbd>1</kbd> through <kbd>5</kbd> for material, clay, wireframe, face normals and UV checker views. |
| What else uses this texture? | Follow a model’s material and texture references, or start from a texture and trace known users. Review missing files, revision changes and unresolved links. |
| Can I come back to this selection? | Add items from approved libraries to one basket. Save your picks, alternatives and reasons as a scene plan. Stale references get flagged when you reopen it. |

| Inspect a texture | Assemble a prop set |
| :---: | :---: |
| [![Texture inspector with RGBA channel controls, tiling and sphere preview](media/image-en.png)](media/image-en.png) | [![Six props in the selection basket, shown with the Chinese interface](media/basket-zh.png)](media/basket-zh.png) |
| Isolate RGBA channels, look for seams and check normals or packed ORM maps. Preview adjustments leave the original intact. | Review dimensions, dependencies and recorded usage rights, then export the originals and verified companion files. |

Inspect static **GLB, glTF, OBJ and supported FBX 7.x** models, plus **PNG, JPEG, TGA, Radiance HDR and supported EXR** images. See the [compatibility matrix](guide/Compatibility.md) for tested cases and limits.

## Try it with one small folder

> [!IMPORTANT]
> **Unsigned preview.** Windows may show an unknown publisher or block the app. Download from [this repository’s release page](https://github.com/sheeepa/Shijing/releases/tag/v1.0.0-preview.1) and [check the SHA-256 digest](guide/Acceptance.md). A checksum verifies file contents, not the publisher. Keep Windows protections on. Stop if the source is uncertain or Windows blocks the file. Installation, upgrade, repair and uninstall have not been tested on a clean Windows system. Start with the portable ZIP and a separate test library. Back up originals and libraries first.

1. **Launch.** Extract the entire portable ZIP to a new writable folder and run `App\Shijing.Avalonia.exe`. The .NET runtime is included.
2. **Link.** Create a library in an empty directory. Choose **Link folder** to leave your assets where they are, or **Collect files** for independent copies.
3. **Pick.** Press <kbd>Ctrl</kbd> + <kbd>F</kbd> to search. Double-click to inspect. Press <kbd>Ctrl</kbd> + <kbd>B</kbd> to add to the basket. Check dependencies and export the files to a new folder.

[User guide](guide/Guide.en.md) · [FAQ](FAQ.md) · [Backup, migration and recovery](guide/Recovery.md) · [Changes](guide/Changes.md)

## From your library into Unreal or Blender, and back

Exporting files requires no plug-in. For editor-side import, reuse and return, download the integration you need. **The desktop app and both integrations live in this repository.**

| Tested host | Workflow to try | Get it |
| --- | --- | --- |
| **Unreal Engine 5.9.0** · Win64 · CL 61469031 | Import a single-slot static FBX with a PNG and locate it in the Content Browser. Selected `.uasset` groups containing a static mesh, material and texture were also tested for reuse and return. | [Plug-in source ZIP](https://github.com/sheeepa/Shijing/releases/download/v1.0.0-preview.1/ShijingBridge-UE5.9-Source.zip) · [Build guide](guide/UE.md) |
| **Blender 5.2.3 LTS** · Windows | Import a self-contained static single-mesh GLB or PNG. Save, reopen, reuse or return it. Withdrawal is limited to eligible new items from that batch. | [Add-on ZIP](https://github.com/sheeepa/Shijing/releases/download/v1.0.0-preview.1/ShijingBlender.zip) · [Setup guide](guide/Blender.md) |

Build the UE plug-in with your own licensed engine and C++ toolchain. Blender verification covered background data operations. Start in a separate test project. Other editor versions, animation, rigs and complex materials are outside the tested scope.

## Search with a picture or ask an assistant

**Local visual search.** Pick a PNG or JPEG and add a phrase like “wooden arms, green backrest.” Filter by measured width, then expand similar matches to inspect them individually. Deep review runs only when you request it. Search can miss relevant items or suggest the wrong subject. Name search is always available.

Smart search requires a [complete offline component and compatible index](guide/Notices/Consent.md). The Windows downloads neither include nor automatically fetch model weights or a Python inference environment.

**Model Context Protocol (MCP).** Ask a compatible assistant to “find chairs no wider than 70 cm in these two packs.” You choose the libraries, packs and operations available to each connection.

<details>
<summary>See a sample tool call and permission boundaries</summary>

After desktop pairing, a client can pass these arguments to `search_assets`. This example uses name search and a width in millimeters. It needs no local AI model.

```json
{
  "query": "chair",
  "mode": "name",
  "kind": "model",
  "max_width_mm": 700,
  "limit": 8
}
```

MCP is off by default. Approve connections in the desktop app. File paths, original contents and write operations require separate grants. Revocation stops future access but cannot recall data already shared. External clients may forward content to other services.

[Pairing, permissions and revocation](guide/MCP.md) · [Privacy](guide/Privacy.md)

</details>

<a name="architecture"></a>

## A modern architecture you can inspect

**One C# core, two ways to work.** Shijing is a modular monolith built on .NET 10. Its modules cover libraries, asset records, search and selection, inspection, and delivery. The Avalonia desktop and MCP clients share application logic. An assistant needs desktop approval to act on your library.

- **Each library owns its data.** Every library has its own [SQLite store](desktop/Adapters/Storage/CatalogStore.cs) with a single writer. Cross-library queries require explicit access. Each library can be [backed up and restored](desktop/StudioHost/LibraryBackup.cs) independently.
- **Readers have boundaries.** A separate process parses static scenes with SharpGLTF and Prowl.Clay. When a model asks for another file, the [companion file reader](desktop/Adapters/Formats/CompanionReads.cs) checks the request first.
- **AI is optional by design.** The [local inference worker](desktop/Adapters/ModelServices/ModelWorker.cs) runs on demand without direct write access to a library or project. Disabling it preserves your index and manual edits.

### Free to use, with the full source available

**Shijing is free to use.** The desktop, MCP server, readers, local inference adapter and original UE plug-in code use [Apache-2.0](LICENSE). The Blender add-on uses [GPL-3.0-or-later](integrations/Blender/shijing_bridge/COPYING). [Branding and artwork](guide/Notices/Brand.md), dependencies, host applications and optional models have separate terms.

| Follow a question into the code | Start here |
| --- | --- |
| How does the desktop manage data? | [C# / .NET 10 and Avalonia](desktop/Avalonia) · [SQLite storage](desktop/Storage) · [Business modules](desktop/Modules) |
| How does a mesh reach the viewport? | [Isolated scene reader](desktop/SceneWorker) · [Format adapters](desktop/Adapters/Formats) · [Material viewport](desktop/Avalonia/MaterialViewport.cs) |
| What can an assistant access? | [MCP server](desktop/Mcp) · [Local search](desktop/Modules/Search) · [Optional Python encoder](tools/native_encoder.py) |
| How do editors receive assets? | [UE project plug-in](integrations/UnrealEngine/ShijingBridge/README.md) · [Blender add-on](integrations/Blender/shijing_bridge/__init__.py) |

[Complete source ZIP](https://github.com/sheeepa/Shijing/releases/download/v1.0.0-preview.1/Shijing-1.0.0-Source.zip) · [Build instructions](BUILD.md) · [Dependencies](DEPENDENCIES.md) · [Verification script](verify_preview.py) · [Redistribution terms](TERMS.md)

## Help shape Shijing’s next release

**1.0 is in public preview. We want to hear how it works on real projects before the stable release.** Try finding, inspecting and exporting something from a pack you know well. Where did Shijing save you time? Where did you still reach for File Explorer? For a missed search, tell us the mode, what you expected and what came back. Redact private paths and leave out proprietary assets and project files.

[Report a search mismatch](https://github.com/sheeepa/Shijing/issues/new?template=02-search.md) · [Report a bug or suggest a feature](https://github.com/sheeepa/Shijing/issues/new/choose) · [Contribute](CONTRIBUTING.md) · [Security](SECURITY.md)
