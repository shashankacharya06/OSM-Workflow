using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace OSMWorkflow
{
    /// <summary>
    /// Bakes a texture asset from the graph. Target OSM (default, unchanged) bakes an OSM-typed output.
    /// Target Normal + Height bakes a separate packed RGBA texture (normal in RGB/RG, height in A) that is never marked as OSM.
    /// </summary>
    public sealed class OSMBakeWindow : EditorWindow
    {
        [SerializeField] OSMGraphAsset _graph;
        [SerializeField] string _graphGuid;
        [SerializeField] OSMBakeTarget _target;   // window-local: opening a bake window never modifies the graph asset
        Action<Texture2D> _onBaked;
        Action<Texture2D> _onBakedNormalHeight;
        List<OSMBakeSource> _sources = new List<OSMBakeSource>();
        List<OSMBakeSource> _packers = new List<OSMBakeSource>();
        int _sel, _selPacker;
        OSMCompileResult _compile;
        OSMBakePlan _plan;
        string _message = "";
        MessageType _messageType = MessageType.None;
        Vector2 _scroll;
        bool _dirty = true;
        bool _acceptResample;

        public static void Open(OSMGraphAsset graph, Action<Texture2D> onBaked)
        {
            Open(graph, onBaked, null, OSMBakeTarget.OSM);
        }

        public static void Open(OSMGraphAsset graph, Action<Texture2D> onBaked, Action<Texture2D> onBakedNormalHeight, OSMBakeTarget target)
        {
            var w = GetWindow<OSMBakeWindow>(true, target == OSMBakeTarget.NormalHeight ? "Bake Normal + Height" : "Bake OSM");
            w.minSize = new Vector2(440, 560);
            w._graph = graph;
            w._graphGuid = OSMGraphRef.GuidOf(graph);
            w._onBaked = onBaked;
            w._onBakedNormalHeight = onBakedNormalHeight;
            w._target = target;
            w.CollectSources();
            w._dirty = true;
            w._message = "";
            w.ShowUtility();
        }

        // Keep working when the graph asset is renamed/reloaded while this window is open.
        void OnProjectChange()
        {
            var fresh = OSMGraphRef.Resolve(_graphGuid);
            if (fresh == null || ReferenceEquals(fresh, _graph)) return;
            _graph = fresh;
            CollectSources();
            _dirty = true;
            Repaint();
        }

        string[] _sourceLabels, _packerLabels;   // cached: IMGUI repaints constantly, so no per-repaint allocations

        static string[] LabelsOf(List<OSMBakeSource> list)
        {
            var a = new string[list.Count];
            for (int i = 0; i < a.Length; i++) a[i] = list[i].Label;
            return a;
        }

        void CollectSources()
        {
            _sourceLabels = _packerLabels = null;
            _sources.Clear(); _packers.Clear();
            _sel = _selPacker = 0;
            _acceptResample = false;
            if (_graph == null) return;
            _sources = OSMBakeSources.FindOsm(_graph, out _sel);
            _packers = OSMBakeSources.FindNormalHeight(_graph);

            // Restore the previous choice when it still exists.
            var nh = _graph.NormalHeightSettings;
            int i = OSMBakeSources.IndexOf(_packers, nh.normalNodeId, nh.normalPort);
            if (i >= 0) _selPacker = i;
        }

        void Recompute()
        {
            _dirty = false;
            _compile = null; _plan = null;
            if (_graph == null) return;
            if (_target == OSMBakeTarget.NormalHeight)
            {
                if (_packers.Count == 0) return;
                _selPacker = Mathf.Clamp(_selPacker, 0, _packers.Count - 1);
                var pk = _packers[_selPacker];
                var nh = _graph.NormalHeightSettings;
                nh.encoding = OSMNormalHeightPackerNode.EncodingOf(_graph.FindNode(pk.NodeId));
                _compile = OSMGraphCompiler.CompileBake(_graph, pk.NodeId, pk.Port, false);
                if (_compile.Success) _plan = OSMTextureBaker.Plan(_compile, nh.policy, nh.size);
                return;
            }
            if (_sources.Count == 0) return;
            _sel = Mathf.Clamp(_sel, 0, _sources.Count - 1);
            var src = _sources[_sel];
            _compile = OSMGraphCompiler.CompileBake(_graph, src.NodeId, src.Port, false);
            if (_compile.Success) _plan = OSMTextureBaker.Plan(_compile, _graph.bakeSettings);
        }

        void OnGUI()
        {
            if (_graph == null) { EditorGUILayout.HelpBox("Open this window from the OSM graph editor.", MessageType.Info); return; }

            // The target is fixed by the toolbar button that opened this window, so an output can never be baked as the wrong type.
            EditorGUILayout.LabelField(_target == OSMBakeTarget.NormalHeight ? "Bake Normal + Height" : "Bake OSM", EditorStyles.boldLabel);
            if (_target == OSMBakeTarget.NormalHeight) { OnGUINormalHeight(); return; }
            OnGUIOsm();
        }

        void OnGUIOsm()
        {
            var s = _graph.bakeSettings;
            if (_dirty) Recompute();

            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            EditorGUILayout.LabelField("Source", EditorStyles.boldLabel);
            if (_sources.Count == 0)
            {
                EditorGUILayout.HelpBox("The graph has no node that produces an OSM value. Add an 'OSM Combiner' (or a 'Metallic Smoothness + AO' node) and connect your maps to it.", MessageType.Warning);
                EditorGUILayout.EndScrollView();
                return;
            }

            EditorGUI.BeginChangeCheck();
            if (_sourceLabels == null || _sourceLabels.Length != _sources.Count) _sourceLabels = LabelsOf(_sources);
            int sel = EditorGUILayout.Popup("OSM source", _sel, _sourceLabels);

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Output", EditorStyles.boldLabel);
            string name = EditorGUILayout.TextField("File name", string.IsNullOrEmpty(s.fileName) ? _graph.name + "_OSM" : s.fileName);
            EditorGUILayout.BeginHorizontal();
            string folder = EditorGUILayout.TextField("Folder", s.folder);
            if (GUILayout.Button("Choose…", GUILayout.Width(70)))
            {
                string abs = EditorUtility.OpenFolderPanel("Output folder (inside Assets)", Application.dataPath, "");
                if (!string.IsNullOrEmpty(abs))
                {
                    string proj = Path.GetFullPath(Application.dataPath + "/..").Replace('\\', '/');
                    abs = abs.Replace('\\', '/');
                    if (abs.StartsWith(proj + "/Assets", StringComparison.OrdinalIgnoreCase) || abs.Equals(proj + "/Assets", StringComparison.OrdinalIgnoreCase))
                        folder = abs.Substring(proj.Length + 1);
                    else EditorUtility.DisplayDialog("Folder not in project", "Please choose a folder inside this project's Assets folder.", "OK");
                }
            }
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Resolution", EditorStyles.boldLabel);
            var policy = (OSMResolutionPolicy)EditorGUILayout.EnumPopup("Size policy", s.policy);
            int size = s.size;
            if (policy == OSMResolutionPolicy.Fixed)
            {
                int[] sizes = { 128, 256, 512, 1024, 2048, 4096, 8192 };
                var names = Array.ConvertAll(sizes, v => v + " x " + v);
                int idx = Mathf.Max(0, Array.IndexOf(sizes, s.size));
                size = sizes[EditorGUILayout.Popup("Size", idx, names)];
            }

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Quality", EditorStyles.boldLabel);
            var depth = (OSMBitDepth)EditorGUILayout.EnumPopup(new GUIContent("Bit depth", "16-bit is experimental: Unity may still import it as 8-bit. The result message reports what actually happened."), s.bitDepth);
            if (depth == OSMBitDepth.Bits16)
                EditorGUILayout.HelpBox("16-bit export is experimental. The texture is forced to uncompressed and the importer result is verified after baking.", MessageType.Info);
            bool mips = EditorGUILayout.Toggle("Generate mipmaps", s.mipmaps);
            var comp = (OSMCompressionChoice)EditorGUILayout.EnumPopup("Compression", s.compression);
            var filter = (FilterMode)EditorGUILayout.EnumPopup("Filter mode", s.filter);
            var wrap = (TextureWrapMode)EditorGUILayout.EnumPopup("Wrap mode", s.wrap);
            bool addNode = EditorGUILayout.Toggle("Add 'OSM Texture Input' node afterwards", s.addInputNodeAfterBake);

            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(_graph, "Edit OSM Bake Settings");
                _sel = sel;
                s.fileName = name; s.folder = folder; s.policy = policy; s.size = size; s.bitDepth = depth;
                s.mipmaps = mips; s.compression = comp; s.filter = filter; s.wrap = wrap; s.addInputNodeAfterBake = addNode;
                EditorUtility.SetDirty(_graph);
                _dirty = true;
            }

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Plan", EditorStyles.boldLabel);
            if (_compile == null || !_compile.Success)
            {
                EditorGUILayout.HelpBox("The selected source has errors. Fix them in the graph editor.", MessageType.Error);
            }
            else if (_plan != null)
            {
                EditorGUILayout.LabelField("Output size", _plan.Width + " x " + _plan.Height);
                if (!string.IsNullOrEmpty(_plan.Note)) EditorGUILayout.LabelField(_plan.Note, EditorStyles.miniLabel);
                foreach (var i in _plan.Inputs)
                {
                    bool resampled = i.Value.x != _plan.Width || i.Value.y != _plan.Height;
                    EditorGUILayout.LabelField("  " + i.Key, i.Value.x + " x " + i.Value.y + (resampled ? "   (resampled)" : ""));
                }
                if (_plan.Inputs.Count == 0) EditorGUILayout.LabelField("  No texture inputs: the result uses constant values only.", EditorStyles.miniLabel);
                foreach (var d in _compile.Diagnostics)
                    if (d.Severity == OSMSeverity.Warning) EditorGUILayout.HelpBox(d.Message, MessageType.Warning);
            }

            EditorGUILayout.Space();
            string notReady = _sources.Count > 0 ? OSMBakeSources.Readiness(_graph, _sources[Mathf.Clamp(_sel, 0, _sources.Count - 1)]) : null;
            if (notReady != null) EditorGUILayout.HelpBox(notReady, MessageType.Warning);
            using (new EditorGUI.DisabledScope(_compile == null || !_compile.Success || _plan == null || notReady != null))
            {
                if (GUILayout.Button("Bake", GUILayout.Height(30))) Bake();
            }
            if (!string.IsNullOrEmpty(_message)) EditorGUILayout.HelpBox(_message, _messageType);
            EditorGUILayout.EndScrollView();
        }

        // ===================================================================== Normal + Height

        void OnGUINormalHeight()
        {
            var s = _graph.NormalHeightSettings;
            if (_dirty) Recompute();

            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            EditorGUILayout.HelpBox("Optional workflow. The 'Normal + Height Combiner' node packs a tangent-space normal and a height map into ONE RGBA texture. This is not an OSM texture and must not be routed through the OSM Combiner. " +
                "The individual Normal Map / Height Map nodes remain the quality and flexibility option.", MessageType.Info);

            EditorGUILayout.LabelField("Source", EditorStyles.boldLabel);
            if (_packers.Count == 0)
            {
                EditorGUILayout.HelpBox("The graph has no 'Normal + Height Combiner' node. Add one (Packing category), connect a Normal Map and a Height Map to it, then bake.", MessageType.Warning);
                EditorGUILayout.EndScrollView();
                return;
            }

            EditorGUI.BeginChangeCheck();
            if (_packerLabels == null || _packerLabels.Length != _packers.Count) _packerLabels = LabelsOf(_packers);
            int selP = EditorGUILayout.Popup("Combiner node", _selPacker, _packerLabels);
            var packerNode = _graph.FindNode(_packers[Mathf.Clamp(selP, 0, _packers.Count - 1)].NodeId);
            var enc = packerNode != null ? OSMNormalHeightPackerNode.EncodingOf(packerNode) : s.encoding;
            EditorGUILayout.LabelField("Normal encoding", enc == OSMNormalEncoding.RGReconstructZ ? "RG, Z reconstructed (set on the packer node)" : "RGB, XYZ stored (set on the packer node)");
            EditorGUILayout.LabelField("Height", "Alpha channel (linear, 0-1)");

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Output", EditorStyles.boldLabel);
            string name = EditorGUILayout.TextField("File name", string.IsNullOrEmpty(s.fileName) ? _graph.name + "_NormalHeight" : s.fileName);
            EditorGUILayout.BeginHorizontal();
            string folder = EditorGUILayout.TextField("Folder", s.folder);
            if (GUILayout.Button("Choose…", GUILayout.Width(70)))
            {
                string abs = EditorUtility.OpenFolderPanel("Output folder (inside Assets)", Application.dataPath, "");
                if (!string.IsNullOrEmpty(abs))
                {
                    string proj = Path.GetFullPath(Application.dataPath + "/..").Replace('\\', '/');
                    abs = abs.Replace('\\', '/');
                    if (abs.StartsWith(proj + "/Assets", StringComparison.OrdinalIgnoreCase) || abs.Equals(proj + "/Assets", StringComparison.OrdinalIgnoreCase))
                        folder = abs.Substring(proj.Length + 1);
                    else EditorUtility.DisplayDialog("Folder not in project", "Please choose a folder inside this project's Assets folder.", "OK");
                }
            }
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Resolution (resampling policy)", EditorStyles.boldLabel);
            var policy = (OSMResolutionPolicy)EditorGUILayout.EnumPopup("Size policy", s.policy);
            int size = s.size;
            if (policy == OSMResolutionPolicy.Fixed)
            {
                int[] sizes = { 128, 256, 512, 1024, 2048, 4096, 8192 };
                var names = Array.ConvertAll(sizes, v => v + " x " + v);
                int idx = Mathf.Max(0, Array.IndexOf(sizes, s.size));
                size = sizes[EditorGUILayout.Popup("Size", idx, names)];
            }

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Quality (shared by normal and height)", EditorStyles.boldLabel);
            var depth = (OSMBitDepth)EditorGUILayout.EnumPopup(new GUIContent("Bit depth", "16-bit is experimental: Unity may still import it as 8-bit. The result message reports what actually happened."), s.bitDepth);
            if (depth == OSMBitDepth.Bits16)
                EditorGUILayout.HelpBox("16-bit export is experimental. The texture is forced to uncompressed and the importer result is verified after baking.", MessageType.Info);
            bool mips = EditorGUILayout.Toggle("Generate mipmaps", s.mipmaps);
            var comp = (OSMCompressionChoice)EditorGUILayout.EnumPopup("Compression", s.compression);
            var filter = (FilterMode)EditorGUILayout.EnumPopup("Filter mode", s.filter);
            var wrap = (TextureWrapMode)EditorGUILayout.EnumPopup("Wrap mode", s.wrap);
            bool addNode = EditorGUILayout.Toggle("Add 'Normal + Height Map' node afterwards", s.addInputNodeAfterBake);

            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(_graph, "Edit Normal + Height Bake Settings");
                bool sourceChanged = selP != _selPacker || policy != s.policy || size != s.size || enc != s.encoding;
                _selPacker = selP;
                s.normalNodeId = _packers[selP].NodeId; s.normalPort = _packers[selP].Port;
                s.fileName = name; s.folder = folder; s.policy = policy; s.size = size; s.encoding = enc; s.bitDepth = depth;
                s.mipmaps = mips; s.compression = comp; s.filter = filter; s.wrap = wrap; s.addInputNodeAfterBake = addNode;
                if (sourceChanged) _acceptResample = false;
                EditorUtility.SetDirty(_graph);
                _dirty = true;
            }

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Trade-offs of a packed map", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("Normal and height share ONE resolution, compression format, mipmap generation/filtering, importer configuration and UV transform. " +
                "Separate maps keep independent resolutions, formats, mips, tiling and import settings. A single sample may reduce sampling cost, but real GPU cost and memory depend on format, platform and cache behaviour; " +
                "it is not guaranteed to be faster. Use it only for assets with the same UV layout and compatible quality needs.", MessageType.None);

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Plan", EditorStyles.boldLabel);
            bool mismatch = false;
            if (_compile == null || !_compile.Success)
            {
                EditorGUILayout.HelpBox("The selected sources have errors. Fix them in the graph editor.", MessageType.Error);
            }
            else if (_plan != null)
            {
                EditorGUILayout.LabelField("Output size", _plan.Width + " x " + _plan.Height);
                if (!string.IsNullOrEmpty(_plan.Note)) EditorGUILayout.LabelField(_plan.Note, EditorStyles.miniLabel);
                Vector2Int largest = Vector2Int.zero;
                foreach (var i in _plan.Inputs)
                {
                    bool resampled = i.Value.x != _plan.Width || i.Value.y != _plan.Height;
                    EditorGUILayout.LabelField("  " + i.Key, i.Value.x + " x " + i.Value.y + (resampled ? "   (resampled)" : ""));
                    if (i.Value.x * i.Value.y > largest.x * largest.y) largest = i.Value;
                    if (i.Value != _plan.Inputs[0].Value) mismatch = true;
                }
                if (_plan.Inputs.Count == 0) EditorGUILayout.LabelField("  No texture inputs: the result uses constant values only.", EditorStyles.miniLabel);
                if (mismatch)
                {
                    EditorGUILayout.HelpBox("The source textures have different dimensions. They will be resampled to the output size using the policy selected above; nothing is resampled silently.", MessageType.Warning);
                    if (_plan.Width < largest.x || _plan.Height < largest.y)
                        EditorGUILayout.HelpBox("The output is smaller than the largest source: detail will be lost. 'Match largest input' avoids this.", MessageType.Warning);
                    _acceptResample = EditorGUILayout.ToggleLeft("I accept resampling with the selected policy", _acceptResample);
                }
                else if (_plan.Inputs.Count > 0 && (_plan.Width < largest.x || _plan.Height < largest.y))
                    EditorGUILayout.HelpBox("The output is smaller than the source: detail will be lost.", MessageType.Warning);
                foreach (var d in _compile.Diagnostics)
                    if (d.Severity == OSMSeverity.Warning) EditorGUILayout.HelpBox(d.Message, MessageType.Warning);
            }

            EditorGUILayout.Space();
            string notReady = OSMBakeSources.Readiness(_graph, _packers[Mathf.Clamp(_selPacker, 0, _packers.Count - 1)]);
            if (notReady != null) EditorGUILayout.HelpBox(notReady, MessageType.Warning);
            using (new EditorGUI.DisabledScope(_compile == null || !_compile.Success || _plan == null || notReady != null || (mismatch && !_acceptResample)))
            {
                if (GUILayout.Button("Bake Normal + Height", GUILayout.Height(30))) BakeNormalHeight();
            }
            if (!string.IsNullOrEmpty(_message)) EditorGUILayout.HelpBox(_message, _messageType);
            EditorGUILayout.EndScrollView();
        }

        void BakeNormalHeight()
        {
            var s = _graph.NormalHeightSettings;
            if (string.IsNullOrWhiteSpace(s.fileName)) s.fileName = _graph.name + "_NormalHeight";
            string path = OSMNormalHeightBaker.AssetPath(s);
            if (File.Exists(Path.GetFullPath(path)) &&
                !EditorUtility.DisplayDialog("Overwrite texture?", "'" + path + "' already exists. Overwrite it? Materials using it will update.", "Overwrite", "Cancel"))
                return;

            var pn = _graph.FindNode(_packers[Mathf.Clamp(_selPacker, 0, _packers.Count - 1)].NodeId);
            if (pn != null) s.encoding = OSMNormalHeightPackerNode.EncodingOf(pn);
            var r = OSMNormalHeightBaker.Bake(_graph, _compile, s, _plan);
            _message = r.Message;
            _messageType = r.Texture != null ? (r.Warning ? MessageType.Warning : MessageType.Info) : MessageType.Error;
            if (r.Texture != null)
            {
                EditorGUIUtility.PingObject(r.Texture);
                if (_onBakedNormalHeight != null && s.addInputNodeAfterBake) _onBakedNormalHeight(r.Texture);
            }
            Repaint();
        }

        void Bake()
        {
            var s = _graph.bakeSettings;
            if (string.IsNullOrWhiteSpace(s.fileName)) s.fileName = _graph.name + "_OSM";
            string path = OSMTextureBaker.AssetPath(s);
            if (File.Exists(Path.GetFullPath(path)) &&
                !EditorUtility.DisplayDialog("Overwrite texture?", "'" + path + "' already exists. Overwrite it? Materials using it will update.", "Overwrite", "Cancel"))
                return;

            string msg;
            var tex = OSMTextureBaker.BakeToAsset(_graph, _compile, s, _plan, out msg);
            _message = msg;
            _messageType = tex != null ? (msg.Contains("WARNING") ? MessageType.Warning : MessageType.Info) : MessageType.Error;
            if (tex != null)
            {
                EditorGUIUtility.PingObject(tex);
                if (_onBaked != null && s.addInputNodeAfterBake) _onBaked(tex);
            }
            Repaint();
        }
    }
}
