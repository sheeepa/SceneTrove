# Images, channels and materials

Open image details. Find supporting textures in More → All files. Check format, pixel dimensions, channels and color information, then open Channels and material.

![Channels and material preview](../../media/image-en.png)

## Inspection order

1. Compare composite and alpha, then isolate individual channels.
2. Tile the image to inspect seams. Verify normal and ORM channel assignments against source documentation. Filenames alone are insufficient.
3. Inspect the preview sphere. Exposure affects display only. Review measurements and missing information in details.

## Input limits

The viewer supports common JPEG, PNG, TGA and Radiance HDR files and single-part scanline EXR images. Non-interlaced 16-bit PNG retains source values. The EXR reader accepts verified BGR and ABGR half- and single-precision samples. Mixed channel depths, incomplete or unverified channel lists and some compression methods are unsupported. Exposure compensation affects only display. Rescanning updates old image records while preserving the revision of an unchanged file.

## Controls and actions

| Feature | What you can do | Where to start |
| :--- | :--- | :--- |
| **Image records** | View originals and previews, pixel dimensions, bit depth, alpha and color information. Coverage includes common PNG, JPEG, TGA, Radiance HDR and selected scanline EXR files. | Details / Texture inspector |
| **Channels and sampling** | Isolate RGBA channels, sample source pixels and switch color interpretation. Display exposure adjustments on floating-point images leave measurements intact. | Texture inspector › Channels |
| **Tiling and material sphere** | Tile maps on a plane, check seams and preview on a sphere. Inspect tangent normals, flip green and split ORM into occlusion, roughness and metalness. | Texture inspector › Projection |
