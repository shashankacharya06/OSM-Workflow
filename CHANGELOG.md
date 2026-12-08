# Changelog

## Readable material inspector
- Material properties no longer show internal node ids (e.g. `c5a85f`). Each node's properties are grouped under a header with the node's name (`Base Color Texture`, `Normal and Height Map`, ...), and every property has a plain label (`Strength`, `Flip X (1 = normal, -1 = flipped)`, `Tiling XY / Offset ZW`, ...).
- If a graph has several nodes of the same type they are numbered (`Base Color Texture 1`, `Base Color Texture 2`).
- Bake source dropdowns use the same readable names.
- Internal shader property names are unchanged, so existing material values are kept. Press **Generate** once to refresh the labels.

## Feature Expansion update
Requires Unity 6.5 (6000.5)+ and URP 17.5+ (unchanged).

### Added
- **Metallic Smoothness + AO** packing node (`tex.msao`): Substance Painter Metallic(R)/Smoothness(A) + separate AO -> OSM. Baked with **Bake OSM…**.
- **Normal + Height Combiner** packing node (`pack.normalheight`) with a dedicated `NormalHeight` port type. Baked with **Bake Normal + Height…**.
- **Normal + Height Map** input node (`tex.normalheight`): one sample -> Normal + Height.
- Typed bake-source discovery, Normal + Height bake with post-import verification, separate metadata (never recognised as OSM).
- Self-test and NUnit coverage for all of the above.

### Changed
- OSM Lit > **Height Scale** now defaults to 0 (was 0.02), so parallax is off until you raise it. Existing saved graphs keep their stored value.

### Added (parallax)
- OSM Lit > **Parallax Edge Fade** (on by default, 1; set 0 for the classic offset): fades the parallax at grazing angles to stop smearing at UV island borders.
- Normal + Height Map: **Re-sample Normal at Parallax UV** is now on by default (exact alignment with parallax; two samples, no extra memory). Turn it off for a single sample.

### Fixed
- Renaming a graph asset (including right after creating it) no longer breaks the open graph editor: windows track the asset by GUID and re-attach automatically (on project change, on focus, and a once-per-second check), so textures added after a rename compile normally.

### Changed
- Creating a graph from the Create menu no longer opens the editor. The asset is created and selected so it can be renamed; double-click it to open the graph.

### Templates
Only Empty, Separate Maps and Packed OSM remain. New **Presets** (node search with Space, and the node library) insert ready-wired node groups into any graph: Substance Painter Metallic/Smoothness + AO, Packed Normal + Height texture, Normal + Height Combiner (bake setup). Presets only add nodes and fill free OSM Lit inputs; they never overwrite connections. One undo step removes them.

### Unchanged
OSM convention, OSM Combiner, separate-map nodes, Roughness to Smoothness, Normal Converter, OSM Texture Input, existing node IDs/port keys,
saved graphs (no migration), and the generated shaders of legacy graphs, except that graphs using parallax now get the grazing-angle edge fade by default (set Parallax Edge Fade to 0 to restore the classic look).

### Before shipping a game
Run **Tools > OSM Workflow > Run Self-Test** on your project's Unity/URP version and check the bake result messages on each target platform.
