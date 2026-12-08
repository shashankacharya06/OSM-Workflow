# OSM Workflow: User Manual

## 1. What the tool does

OSM Workflow lets you build material setups as a node graph and produces:

* a **URP Lit-style shader and material** generated from the graph, and
* optionally a **packed OSM texture** baked from the graph.

**OSM convention (fixed):**

| Channel | Content |
|---|---|
| R | Ambient Occlusion (1 = no occlusion) |
| G | Smoothness (not roughness) |
| B | Metallic |

Two optional extras exist: importing Substance Painter Metallic/Smoothness + AO textures into OSM, and a packed **Normal + Height** RGBA texture (not an OSM texture).

## 2. The graph editor

Open a graph by double-clicking an OSM graph asset, or via **Window > OSM Workflow > Graph Editor**.

* **Toolbar:** graph field (drop another graph here), **Save** (Ctrl+S), **Generate Material** / **Update Material** (see section 6), **Bake OSM…**, **Bake Normal + Height…**, **Compare…**.
* **Node Library (left):** search field and all nodes by category (Input, Processing, Packing, Utility, Output) plus **Presets**. Click an entry to add it at the centre of the view.
* **Graph (centre):** drag nodes, connect ports by dragging from output to input. Press **Space** or right-click for the node search. **Delete** removes selected elements; undo/redo is supported.
* **Right panel:**
  * **Preview:** live preview with an **Auto compile** checkbox. With Auto compile off, press **Compile** to refresh. The status shows *Compiled*, warnings, or *Changes not compiled*. The first compile of a new shader can take a few seconds.
  * **View** dropdown: Lit, AO, Smoothness, Metallic, Normal, Base Color (shows one channel as the shader reads it). **Mesh**: Sphere, Quad, Cube. **Lighting and camera**: exposure, light yaw/pitch, reset camera. Drag in the preview to orbit, scroll to zoom.
  * **Inspector:** parameters of the selected node.
  * **Diagnostics:** errors, warnings and info for the graph. **Show** jumps to the node; **Fix** (where offered) applies a one-click fix.

Errors block generating and baking. Warnings do not.

### Templates
| Template | Contents |
|---|---|
| Empty | Only the OSM Lit node. |
| Separate Maps | Base Color, Normal Map + Convention Converter, AO, Roughness + Roughness to Smoothness, Metallic, OSM Combiner, wired to OSM Lit. |
| Packed OSM | Base Color, Normal Map + Convention Converter, OSM Texture Input, wired to OSM Lit. |

### Presets
Presets insert ready-wired node groups. They only add nodes, only fill OSM Lit inputs that are still free, and never overwrite connections. One undo removes them.

| Preset | Inserts |
|---|---|
| Substance Painter: Metallic/Smoothness + AO | A *Metallic Smoothness + AO* node, connected to OSM Lit > OSM if free. |
| Packed Normal + Height texture | A *Normal + Height Map* node, connected to OSM Lit > Normal and Height if free. |
| Normal + Height Combiner (bake setup) | Normal Map + Height Map + *Normal + Height Combiner*, wired together. Assign textures, then bake. |

## 3. Node reference

Texture parameters with Tiling/Offset expose them as material properties.

### Output
**OSM Lit** (one per graph, cannot be deleted). Inputs: Base Color, Normal (tangent), OSM, Emission, Height (parallax), Alpha (for clipping).
Parameters: Two Sided; Alpha Clipping (+ Alpha Threshold); fallback values used when an input is not connected (Base Color, AO 1, Smoothness 0.5, Metallic 0, Emission black);
**Height Scale** (0 to 0.1, default **0** = parallax off); **Parallax Edge Fade** (default 1, 0 = classic offset).

### Input
| Node | Purpose | Main parameters (defaults) |
|---|---|---|
| Base Color Texture | Colour (sRGB) and Alpha | Texture, Tint, Tiling, Offset |
| Normal Map | Tangent-space normal | Strength (1), Encoding: Auto (import settings) / Unity Normal Map / Raw RGB |
| AO Map | Float from one channel | Channel (R), Value without texture (1) |
| Roughness Map | Float from one channel | Channel (R), Value without texture (0.5) |
| Height Map | Float from one channel | Channel (R), Value without texture (0.5) |
| Metallic Map | Float from one channel | Channel (R), Value without texture (0) |
| Emission Map | HDR emission | Texture, Color (HDR), Intensity (1) |
| OSM Texture Input | Pre-packed OSM texture; outputs OSM, AO, Smoothness, Metallic | Texture. Recognised by metadata, never by file name |
| Normal + Height Map | One packed RGBA texture; outputs Normal and Height | see section 5 |

### Processing
* **Roughness to Smoothness:** inverts roughness (Invert on by default). Fallback roughness 0.5.
* **Normal Convention Converter:** Flip X (Red), Flip Y (Green); tick Flip Y for DirectX to OpenGL.

### Packing
* **OSM Combiner:** inputs AO, Smoothness, Metallic (unconnected defaults 1 / 0.5 / 0). Output: OSM.
* **Metallic Smoothness + AO:** see section 4.
* **Normal + Height Combiner:** see section 5.

### Utility
Split Channels, Combine Channels, One Minus, Multiply, Add, Lerp, Constant (Float, Vector3, Color). Math nodes have a Type (Float / Vector3 / Vector4) and defaults for unconnected inputs.

## 4. Metallic Smoothness + AO (Substance Painter)

Use this when Substance Painter's Unity export gives you one texture with Metallic in R and Smoothness in A, plus a separate AO map.

| Source | Default channel | OSM destination |
|---|---|---|
| AO texture | R | R = AO |
| Metallic/Smoothness texture | A | G = Smoothness (**never inverted**) |
| Metallic/Smoothness texture | R | B = Metallic |

* Channel selectors (Metallic, Smoothness, AO) cover custom export presets.
* **AO Strength** (0 to 1) blends from no occlusion to the full map. **Metallic Multiplier** and **Smoothness Multiplier** are sliders from 0 to 2; the result is clamped to 0-1.
* Fallback values (Metallic 0, Smoothness 0.5, AO 1) are used when a texture is missing.
* Tiling/Offset are shared; tick **Separate AO Tiling/Offset** for a separate UV transform on AO.
* The output is a normal OSM port: connect it to OSM Lit, and bake it with **Bake OSM…**.
* For roughness exports use Roughness Map > Roughness to Smoothness > OSM Combiner instead.
* Import both textures with sRGB **off** and as the Default type (not Normal Map). If you use alpha for Smoothness, the texture must actually have alpha (Alpha Source not None, Alpha Is Transparency off). Diagnostics warns about these cases and offers fixes.

## 5. Normal + Height (optional)

Packs a tangent-space normal and a height map into one RGBA texture: **RGB (or RG) = normal, A = height**. It is **not** an OSM texture and cannot be connected to OSM inputs. Separate Normal Map and Height Map nodes remain the quality and flexibility option: both maps in a packed texture share resolution, compression, mipmaps, filtering and UVs.

**Normal encodings**
* **RGB (XYZ):** default.
* **RG + reconstructed Z:** blue is written as 1 and ignored; Z is rebuilt in the shader.
* On the *Normal + Height Map* node, **Auto** reads the metadata of a texture baked by this tool, otherwise RGB.

**Normal + Height Map node (Input).** Parameters: Packed Texture, Normal Encoding, Normal Strength (1), Flip X, Flip Y, Height Channel (A), Height Range Min/Max (0/1), Height Intensity (1), Invert Height, **Re-sample Normal at Parallax UV** (on), Tiling, Offset. Import the texture as Default type with sRGB off.

**Parallax.** Height is read at the original UV, the UV is shifted, then other maps are read at the shifted UV. With *Re-sample* on (default) the normal is sampled again at the shifted UV (two samples, exact alignment); off uses one sample and the normal may look misaligned. Without parallax there is always one sample. Raise OSM Lit > Height Scale to enable parallax.

**Baking:**
1. Add a *Normal + Height Combiner* (or use the preset). Connect a Normal Map (or Convention Converter) to Normal and a Height Map to Height. Choose the encoding on the combiner.
2. Click **Bake Normal + Height…**.
3. Choose the combiner node, file name, folder (inside `Assets`), resolution, bit depth, mipmaps, compression, filter, wrap.
4. Click **Bake Normal + Height**. The button is disabled until the graph compiles and both combiner inputs are connected.
5. If *Add 'Normal + Height Map' node afterwards* is on, a node with the baked texture is added; connect Normal and Height to OSM Lit.

Default resolution policy is **Match largest input** (never downscales). If sources differ in size, tick **I accept resampling with the selected policy** to proceed. The importer is set to Default type, sRGB off, Alpha Source = Input Texture Alpha, Alpha Is Transparency off, preserve coverage off. After import the tool reads the texture back and compares it with the baked data, then reports *Verified* or a warning. Tolerance: uncompressed ≤ 2 (8-bit steps) per channel; compressed mean ≤ 4 (RGB) / 3 (alpha). Metadata is stored separately from OSM metadata.

## 6. Generating the shader and material

* **Generate Material:** compiles the graph, asks where to save the `.mat`, and writes a `.shader` next to it (shader name `OSM Workflow/<material name>`).
* After the first time the button reads **Update Material** and updates the same shader and material **in place**, so scene and prefab references keep working. The toolbar dropdown next to it offers **Update linked material**, **Select linked material** and **Save as new material…**.
* If the new shader fails to compile, the previous working shader is restored and the error is shown.
* Generated assets work without the tool installed.

**Material inspector.** Properties are grouped under a header with the node's name (e.g. *Base Color Texture*, *Normal + Height Map*) with plain labels (*Strength*, *Flip X (1 = normal, -1 = flipped)*, *Tiling XY / Offset ZW*). When a graph has several nodes of the same type they are numbered (*Base Color Texture 1*, *2*). Internal property names are unchanged, so existing material values are kept. Click **Update Material** once to refresh the labels of an older material.

## 7. Baking an OSM texture

1. Build an OSM source: an *OSM Combiner* or a *Metallic Smoothness + AO* node.
2. Click **Bake OSM…**.
3. Choose the **OSM source** (if the graph has several), file name (default `<graph>_OSM`), folder (default `Assets/OSMTextures`).
4. Resolution: *Fixed* (128 to 8192), *Match largest input* or *Match first input*.
5. Quality: Bit depth (8-bit default; 16-bit is experimental and verified after import), Generate mipmaps, Compression (Uncompressed / Compressed HQ default / Compressed), Filter mode, Wrap mode.
6. The **Plan** section lists the output size and each input size, marking inputs that will be resampled, plus warnings.
7. Click **Bake**. If *Add 'OSM Texture Input' node afterwards* is on, a node with the baked texture is added; connect its OSM output to OSM Lit.

The baked texture is imported as Default type, sRGB off, no alpha, Repeat/Bilinear unless changed, and never downscaled silently. Metadata marks it as an OSM texture so OSM Texture Input recognises it by metadata, not by name.

## 8. Comparing original and packed
**Compare…** opens a window rendering the original (separate maps) and the packed (baked OSM) result side by side, with a difference view. Controls: Refresh, View mode, Mesh, Tolerance slider, Difference toggle, Compute stats. Small differences are expected from mipmaps, filtering and compression; the renders are not guaranteed bit-identical.

## 9. Common diagnostics

| Message | Meaning |
|---|---|
| Texture has sRGB enabled / imported as Normal Map | A data map must be linear and Default type. Use the offered **Fix**. |
| Alpha-based channel but no alpha | The selected channel is A but the texture has no usable alpha. |
| OSM input is not connected | OSM Lit uses its fallback AO / Smoothness / Metallic values. |
| Alpha Clipping on but Alpha not connected | Nothing is clipped; connect for example Base Color Texture > Alpha. |
| Bake button disabled | The graph has errors, an input is missing (combiner not fully connected, textures not assigned), or resampling has not been accepted. |

## 10. Tips
* Rename a graph asset freely; open editors re-attach to it automatically.
* Keep textures that hold data (AO, roughness, metallic, packed maps) linear (sRGB off).
* Run **Tools > OSM Workflow > Run Self-Test** after changing Unity or URP version, and check bake result messages on each target platform before shipping.
