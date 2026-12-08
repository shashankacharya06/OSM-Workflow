# OSM Workflow: Feature Expansion (Normal + Height, Metallic/Smoothness + AO)

Both workflows are optional. The separate-map workflow, Roughness to Smoothness, the OSM Combiner, the OSM convention
(R = AO, G = Smoothness, B = Metallic), node IDs, saved graphs and OSM metadata are unchanged. A legacy graph generates a
byte-identical shader (new HLSL helpers are only emitted when a new node asks for them), except graphs that use parallax, which now get the Parallax Edge Fade by default (set it to 0 for the classic offset).

## 1. Metallic Smoothness + AO (node `tex.msao`)

| Source | Default | OSM destination |
|---|---|---|
| AO texture | R | R = AO |
| Metallic/Smoothness texture | A | G = Smoothness (not inverted) |
| Metallic/Smoothness texture | R | B = Metallic |

* Channel selectors for custom export presets. Strengths: AO Strength blends 0 (no occlusion) to 1 (full map); Metallic and
  Smoothness multipliers are clamped to 0-1. Tiling/Offset are shared; "Separate AO Tiling/Offset" gives AO its own UV transform.
* Output type is OSM, so the existing OSM Lit input, OSM bake discovery, OSM Texture Input recognition and comparison all work.
* Validation (with one-click fixes where possible): missing textures, invalid channel index, sRGB on data textures, texture imported as
  Normal Map, alpha-based channel while the source has no alpha / Alpha Source = None / Alpha Is Transparency on / format without alpha.
* Roughness exports keep using Roughness Map > Roughness to Smoothness > OSM Combiner.

## 2. Normal + Height (node `tex.normalheight`, bake target "Normal + Height")

Packed channels: RGB or RG = normal, **A = height** (linear 0-1).

**Encodings** (explicit, shown in the node and recorded in the texture metadata):

* RGB (XYZ): x = r*2-1, y = g*2-1, z = b*2-1, normalized. Default.
* RG + reconstructed Z: z = sqrt(1 - x² - y²); blue is written as 1 and ignored. Useful because a constant blue block compresses better.
* Auto (node default): uses the metadata of a texture baked by this tool, otherwise RGB.

Node: Normal Strength; independent Flip X / Flip Y (same sign convention as the Normal Convention Converter); Height channel
(default A); Height range min/max, intensity (around 0.5) and invert. Final parallax strength stays on OSM Lit > Height Scale.

**Combiner node (`pack.normalheight`, Packing category).** Inputs: Normal (Vector3) and Height (Float); output: a Normal + Height port that can only feed the bake (it cannot connect to OSM). The encoding (RGB or RG) is chosen on this node. Baking is blocked until both inputs are connected. The Metallic Smoothness + AO node is likewise blocked until both textures are assigned.

**Bake target.** Toolbar > *Bake Normal + Height…* (or the target switch in the bake window). The source is a Normal + Height Combiner node. Output resolution defaults to "Match largest input" and never downscales silently.
If source dimensions differ you must tick "I accept resampling with the selected policy".
The importer is set to Default type, sRGB off, Alpha Source = Input Texture Alpha, Alpha Is Transparency off, mip coverage preservation off.
After import the tool reads the texture back on the GPU and compares RGB and alpha with the baked data.
Documented tolerance (8-bit steps): uncompressed <= 2 per channel; compressed mean <= 4 (RGB) / 3 (alpha).
Metadata uses its own prefix/format (`OSMNH1:` / `OSMWorkflow.NormalHeightTexture`), so it is never recognised as OSM.

**Trade-offs (also shown in the bake window).** Both maps share resolution, compression, mipmaps/filtering, importer settings and UVs.
Separate maps stay the quality and flexibility option. One sample may reduce sampling cost; real cost depends on format, platform and cache.

### Parallax: alignment and edges (automatic)
With parallax, height is read at the original UV, then the UV is shifted, then the other maps are read at the shifted UV.
The Normal + Height Map node therefore **re-samples the normal at the shifted UV by default** (two samples, same memory, exact alignment).
Untick "Re-sample Normal at Parallax UV" for a single sample (the normal then uses the unshifted UV and can look misaligned).
OSM Lit > **Parallax Edge Fade** (default 1) fades the parallax at grazing angles, which stops the stretching and smearing at UV island borders.
Set it to 0 for the classic offset. Without parallax there is always one sample.

## 3. Tests
* `Tools > OSM Workflow > Run Self-Test` (GPU): MS+AO mapping/overrides/strengths, NH decode (RGB, RG), flips, height controls,
  pack values, one-sample check + shader compile, bake round trip (import flags, alpha, metadata, not-OSM).
* NUnit `OSMExpansionTests` (no GPU): registration, ports, safe defaults, legacy shader unchanged, sample counts, typed discovery, metadata.
* Manual (needs your target hardware): quality comparison of uncompressed vs compressed at 1K/2K/4K including distant mips and parallax
  edges, and per-platform alpha preservation. The bake window reports the actual imported format and measured error.
