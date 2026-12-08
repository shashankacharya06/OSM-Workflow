# OSM Workflow (Unity Editor tool)

Node-based authoring of packed **OSM** textures (R = Ambient Occlusion, G = Smoothness, B = Metallic) and a
URP Lit-style shader that reads them explicitly.

* **Unity 6.5 (6000.5) or newer** with the Universal Render Pipeline (URP 17.5+). Older versions are not supported
  (EntityId APIs, current URP keywords). Editor-only: nothing ships in builds except the generated shader, material and textures.
* Install: copy the `OSMWorkflow` folder into your project's `Assets` folder, wait for compilation.
* Verify: menu **Tools > OSM Workflow > Run Self-Test** (all checks must pass).
* Start: **Assets > Create > OSM Workflow > Shader Graph (Separate Maps template)**, then double-click the asset.

## New in this update (all optional, existing graphs unchanged)

* **Metallic Smoothness + AO** node (Input): Substance Painter Unity-style Metallic(R)/Smoothness(A) texture + separate AO map -> OSM.
  Smoothness is never inverted; channels are selectable; the output is the normal OSM port, so OSM Lit, OSM baking and
  OSM metadata work as before.
* **Normal + Height Combiner** node (Packing): connect a Normal Map and a Height Map, then *Bake Normal + Height…*; the button stays disabled until both are connected.
* **Normal + Height Map** node (Input) and the **Normal + Height** bake target (toolbar: *Bake Normal + Height…*): one packed RGBA texture
  (normal in RGB or RG, height in A). Not an OSM texture, separate metadata, imported linear + Default type with alpha preserved and verified.
* **Presets** (press Space in the graph, or the node library > Presets) insert ready-wired groups of the new nodes without needing a template.
* Full details, trade-offs and test notes: `Documentation/OSMWorkflow_FeatureExpansion.md`.

Full instructions: the *Implementation Guide* and *User Manual* delivered with this package.

## Folder map
```
Editor/Core        data model (graph asset, ports, parameters, diagnostics)
Editor/Nodes       node definitions (add a node = add a class deriving from OSMNodeDef)
Editor/Compiler    validator, graph compiler, shader generator
Editor/Textures    texture checks/metadata, GPU baker, Normal + Height baker and bake-source discovery
Editor/Materials   shader + material generator
Editor/Preview     preview renderer, comparison window
Editor/Graph       GraphView layer (only part tied to Unity's experimental GraphView API)
Editor/UI          main window, bake window, asset integration
Editor/Testing     self-test (menu) used by the unit tests
Tests/Editor       NUnit edit-mode tests
```
