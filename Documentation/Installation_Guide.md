# OSM Workflow: Installation Guide

## 1. Requirements

| Item | Requirement |
|---|---|
| Unity | **Unity 6.5 (6000.5) or newer**. Older versions are not supported (the tool uses EntityId APIs and current URP keywords). |
| Render pipeline | **Universal Render Pipeline (URP) 17.5 or newer**. The generated shader is a URP Lit-style shader. |
| Platform | Editor-only tool. Nothing from the tool itself ships in a build; only the generated shader, material and baked textures do. |
| GPU | The self-test, the preview and the baker use the GPU in the Editor. |

## 2. Install

### Option A: Package Manager (Git URL), recommended
1. Open your project in Unity 6.5+.
2. **Window > Package Manager**.
3. Click **+ > Install package from git URL…**
4. Paste the repository URL:
   ```
   https://github.com/YOUR-USER/YOUR-REPO.git
   ```
5. To install a specific version, append a tag: `https://github.com/YOUR-USER/YOUR-REPO.git#v1.1.0`.
6. Wait for Unity to compile. The package appears in the Package Manager under *In Project* as **OSM Workflow**.

To update, install the URL again (or with a newer tag). To remove, select the package in the Package Manager and click **Remove**.

### Option B: Copy into the project
1. Download the repository (Code > Download ZIP) and unzip it.
2. Copy its contents into a folder inside your project's `Assets` folder, for example `Assets/OSMWorkflow`.
3. Wait for Unity to compile.

Do not install the same tool both ways at once. If you used Option B earlier, delete that folder before switching to Option A, otherwise Unity reports duplicate scripts.

## 3. Verify the installation
1. Open **Tools > OSM Workflow > Run Self-Test**.
2. A dialog reports how many checks passed. **All checks must pass.** Details are written to the Console.
3. The self-test creates a temporary folder `Assets/__OSMSelfTest` for its bake tests and removes it afterwards.

Run the self-test again whenever you change Unity or URP version.

## 4. First graph
1. In the Project window: **Assets > Create > OSM Workflow > Shader Graph (Separate Maps template)**.
   The other entries are *Shader Graph (Packed OSM template)* and *Shader Graph (Empty)*.
2. The asset is created and selected. Rename it now if you want to.
3. **Double-click** the asset to open the graph editor. (The editor can also be opened from **Window > OSM Workflow > Graph Editor**.)
4. Assign your textures, click **Generate Material**, and use the resulting material. See the *User Manual* for the full workflow.

## 5. Troubleshooting

| Problem | Cause / fix |
|---|---|
| Menu **Tools > OSM Workflow** is missing | The scripts did not compile. Check the Console for errors, and confirm you are on Unity 6.5+. |
| Compile errors mentioning `EntityId` or missing APIs | Unity version is older than 6.5. |
| "Duplicate" or "already defined" errors | The tool exists twice (for example `Assets/OSMWorkflow` and the package). Remove one copy. |
| Generated shader fails to compile | Make sure the project uses URP 17.5+. The error text is shown in the dialog; the previous working shader is restored automatically if one existed. |
| Self-test fails | Read the failing check in the Console. Failures usually point to an unsupported Unity/URP version or a missing GPU feature. |
| Graph editor shows "Open an OSM Shader Graph…" | No graph is loaded. Double-click a graph asset, or drop one into the field at the top left of the editor. |
| Git URL install fails | Check the URL, that the repository is public (or your Git credentials work), and that `package.json` is at the repository root. |

## 6. Uninstall
Remove the package in the Package Manager (Option A) or delete the tool folder (Option B).
Generated shaders, materials and baked textures keep working: they do not depend on the tool.
Graph assets (`.asset`) will no longer open without it.
