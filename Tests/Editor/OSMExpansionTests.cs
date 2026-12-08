using NUnit.Framework;
using UnityEngine;

namespace OSMWorkflow.Tests
{
    /// <summary>Source-level tests for the Metallic/Smoothness + AO node and the optional Normal + Height workflow (no GPU needed).</summary>
    public sealed class OSMExpansionTests
    {
        [Test]
        public void NewNodes_AreRegistered_WithStableIds()
        {
            Assert.AreEqual("tex.msao", OSMNodeIds.MetalSmoothAO);
            Assert.AreEqual("tex.normalheight", OSMNodeIds.NormalHeightMap);
            Assert.IsNotNull(OSMNodeRegistry.Get(OSMNodeIds.MetalSmoothAO));
            Assert.IsNotNull(OSMNodeRegistry.Get(OSMNodeIds.NormalHeightMap));
        }

        [Test]
        public void MetalSmoothAO_ProducesOsmPort()
        {
            var g = OSMGraphAsset.CreateEmpty();
            var n = g.AddNode(OSMNodeIds.MetalSmoothAO, Vector2.zero);
            var outs = OSMNodeRegistry.Get(n.typeId).Outputs(n);
            Assert.AreEqual(1, outs.Count);
            Assert.AreEqual(OSMPortType.OSM, outs[0].Type);
            Assert.IsTrue(g.Connect(n.id, "osm", g.OutputNode.id, "osm"));
            Object.DestroyImmediate(g);
        }

        [Test]
        public void MetalSmoothAO_DefaultChannels_AreMetalRAndSmoothnessA()
        {
            var g = OSMGraphAsset.CreateEmpty();
            var n = g.AddNode(OSMNodeIds.MetalSmoothAO, Vector2.zero);
            Assert.AreEqual(0, n.GetInt("metalCh"));
            Assert.AreEqual(3, n.GetInt("smoothCh"));
            Assert.AreEqual(0, n.GetInt("aoCh"));
            Object.DestroyImmediate(g);
        }

        [Test]
        public void NormalHeight_OutputsAreNormalVector3AndHeightFloat_AndCannotFeedOsm()
        {
            var g = OSMGraphAsset.CreateEmpty();
            var n = g.AddNode(OSMNodeIds.NormalHeightMap, Vector2.zero);
            var outs = OSMNodeRegistry.Get(n.typeId).Outputs(n);
            Assert.AreEqual(OSMPortType.Vector3, outs[0].Type);
            Assert.AreEqual(OSMPortType.Float, outs[1].Type);
            Assert.IsFalse(OSMPortTypes.CanConnect(OSMPortType.Vector3, OSMPortType.OSM));
            Object.DestroyImmediate(g);
        }

        [Test]
        public void OlderNodeData_UsesSafeDefaults()
        {
            // A node record without any of the new parameter keys must still compile with defaults.
            var g = OSMGraphAsset.CreateEmpty();
            var n = g.AddNode(OSMNodeIds.NormalHeightMap, Vector2.zero);
            n.values.Clear();
            g.Connect(n.id, "normal", g.OutputNode.id, "normal");
            var r = OSMGraphCompiler.CompileLit(g, new OSMCompileOptions { IncludeDebug = true });
            Assert.IsTrue(r.Success);
            Assert.IsNotNull(g.NormalHeightSettings);
            Object.DestroyImmediate(g);
        }

        [Test]
        public void LegacyGraph_ShaderHasNoNewHelpers()
        {
            var g = OSMGraphAsset.CreateSeparateMapsTemplate();
            var r = OSMGraphCompiler.CompileLit(g, new OSMCompileOptions { IncludeDebug = true });
            Assert.IsTrue(r.Success);
            Assert.IsFalse(r.ShaderSource.Contains("OSM_RGNormal"));
            Assert.IsFalse(r.ShaderSource.Contains("%%"));
            Object.DestroyImmediate(g);
        }

        [Test]
        public void RgEncoding_EmitsHelper_RgbDoesNot()
        {
            var g = OSMGraphAsset.CreateEmpty();
            var tex = new Texture2D(2, 2);
            var n = g.AddNode(OSMNodeIds.NormalHeightMap, Vector2.zero);
            n.SetObject("packed", tex);
            g.Connect(n.id, "normal", g.OutputNode.id, "normal");
            n.SetFloat("encoding", 1);
            Assert.IsFalse(OSMGraphCompiler.CompileLit(g, new OSMCompileOptions()).ShaderSource.Contains("OSM_RGNormal"));
            n.SetFloat("encoding", 2);
            Assert.IsTrue(OSMGraphCompiler.CompileLit(g, new OSMCompileOptions()).ShaderSource.Contains("OSM_RGNormal"));
            Object.DestroyImmediate(tex); Object.DestroyImmediate(g);
        }

        [Test]
        public void PackedTexture_IsSampledOncePerMode()
        {
            var g = OSMGraphAsset.CreateEmpty();
            var tex = new Texture2D(2, 2);
            var n = g.AddNode(OSMNodeIds.NormalHeightMap, Vector2.zero);
            n.SetObject("packed", tex);
            g.Connect(n.id, "normal", g.OutputNode.id, "normal");
            g.Connect(n.id, "height", g.OutputNode.id, "height");
            string needle = "OSM_SAMPLE(_n" + n.ShortId + "_packed,";
            Assert.AreEqual(2, Count(OSMGraphCompiler.CompileLit(g, new OSMCompileOptions()).ShaderSource, needle), "default with parallax: exact normal (2 samples)");
            n.SetBool("parallaxResample", false);
            string src = OSMGraphCompiler.CompileLit(g, new OSMCompileOptions()).ShaderSource;
            Assert.AreEqual(1, Count(src, needle));
            n.SetBool("parallaxResample", true);
            src = OSMGraphCompiler.CompileLit(g, new OSMCompileOptions()).ShaderSource;
            Assert.AreEqual(2, Count(src, needle));
            Object.DestroyImmediate(tex); Object.DestroyImmediate(g);
        }

        static int Count(string s, string needle)
        {
            int c = 0, i = 0;
            while ((i = s.IndexOf(needle, i, System.StringComparison.Ordinal)) >= 0) { c++; i += needle.Length; }
            return c;
        }

        [Test]
        public void BakeSourceDiscovery_IsTyped()
        {
            var g = OSMGraphAsset.CreateEmpty();
            var nhm = g.AddNode(OSMNodeIds.NormalHeightMap, Vector2.zero);
            g.Connect(nhm.id, "height", g.OutputNode.id, "height");
            var msao = g.AddNode(OSMNodeIds.MetalSmoothAO, Vector2.zero);
            int d;
            var osm = OSMBakeSources.FindOsm(g, out d);
            Assert.IsTrue(osm.Exists(s => s.NodeId == msao.id), "Metallic Smoothness + AO is an OSM source");
            var normals = OSMBakeSources.FindNormals(g, out d);
            Assert.IsTrue(normals.Count > 0);
            foreach (var s in normals) Assert.AreEqual("normal", s.Port);
            var heights = OSMBakeSources.FindHeights(g, out d);
            Assert.IsTrue(heights.Count > 0);
            Assert.AreEqual("height", heights[d].Port, "default height source is what feeds OSM Lit");
            Object.DestroyImmediate(g);
        }

        [Test]
        public void NormalHeightBakeCompile_RequiresValidSources()
        {
            var g = OSMGraphAsset.CreateEmpty();
            var r = OSMGraphCompiler.CompileBakeNormalHeight(g, "nope", "normal", "nope", "height", OSMNormalEncoding.RGB);
            Assert.IsFalse(r.Success);
            Object.DestroyImmediate(g);
        }

        [Test]
        public void Conventions_AreDistinct()
        {
            Assert.AreNotEqual(OSMTextureTools.Convention, OSMNormalHeightTools.ConventionRGB);
            Assert.AreNotEqual(OSMNormalHeightTools.ConventionRGB, OSMNormalHeightTools.ConventionRG);
            Assert.AreEqual(OSMNormalHeightTools.ConventionRG, OSMNormalHeightTools.ConventionFor(OSMNormalEncoding.RGReconstructZ));
        }

        [Test]
        public void FormatsWithoutAlpha_AreDetected()
        {
            Assert.IsTrue(OSMNormalHeightTools.FormatLacksAlpha(UnityEditor.TextureImporterFormat.DXT1));
            Assert.IsFalse(OSMNormalHeightTools.FormatLacksAlpha(UnityEditor.TextureImporterFormat.DXT5));
            Assert.IsFalse(OSMNormalHeightTools.FormatLacksAlpha(UnityEditor.TextureImporterFormat.RGBA32));
        }

        [Test]
        public void Packers_AreRegistered_InPackingCategory()
        {
            Assert.AreEqual("pack.normalheight", OSMNodeIds.NormalHeightPacker);
            Assert.AreEqual("Packing", OSMNodeRegistry.Get(OSMNodeIds.NormalHeightPacker).Category);
            Assert.AreEqual("Packing", OSMNodeRegistry.Get(OSMNodeIds.MetalSmoothAO).Category);
        }

        [Test]
        public void NormalHeightPort_CannotFeedOsm_OrOtherTypes()
        {
            Assert.IsFalse(OSMPortTypes.CanConnect(OSMPortType.NormalHeight, OSMPortType.OSM));
            Assert.IsFalse(OSMPortTypes.CanConnect(OSMPortType.OSM, OSMPortType.NormalHeight));
            Assert.IsFalse(OSMPortTypes.CanConnect(OSMPortType.Vector4, OSMPortType.NormalHeight));
            Assert.IsFalse(OSMPortTypes.CanConnect(OSMPortType.Float, OSMPortType.NormalHeight));
            Assert.IsTrue(OSMPortTypes.CanConnect(OSMPortType.NormalHeight, OSMPortType.NormalHeight));
        }

        [Test]
        public void Bake_IsBlockedUntilPackersAreAssigned()
        {
            var g = OSMGraphAsset.CreateEmpty();
            var pk = g.AddNode(OSMNodeIds.NormalHeightPacker, Vector2.zero);
            var src = OSMBakeSources.FindNormalHeight(g);
            Assert.AreEqual(1, src.Count);
            Assert.IsNotNull(OSMBakeSources.Readiness(g, src[0]));
            var nm = g.AddNode(OSMNodeIds.NormalMap, Vector2.zero);
            var hm = g.AddNode(OSMNodeIds.HeightMap, Vector2.zero);
            g.Connect(nm.id, "normal", pk.id, "normal");
            Assert.IsNotNull(OSMBakeSources.Readiness(g, src[0]));
            g.Connect(hm.id, "height", pk.id, "height");
            Assert.IsNull(OSMBakeSources.Readiness(g, src[0]));

            var ms = g.AddNode(OSMNodeIds.MetalSmoothAO, Vector2.zero);
            var osm = OSMBakeSources.FindOsm(g, out int d).Find(x => x.NodeId == ms.id);
            Assert.IsNotNull(OSMBakeSources.Readiness(g, osm));
            Object.DestroyImmediate(g);
        }

        [Test]
        public void Presets_OnlyFillFreeInputs_AndNeverOverwrite()
        {
            var g = OSMGraphAsset.CreateEmpty();
            var existing = g.AddNode(OSMNodeIds.OSMTexture, Vector2.zero);
            g.Connect(existing.id, "osm", g.OutputNode.id, "osm");
            OSMPresets.Find("sp.msao").Build(g, Vector2.zero);
            Assert.AreEqual(existing.id, g.GetConnectionInto(g.OutputNode.id, "osm").fromNode, "existing OSM connection must stay");

            var g2 = OSMGraphAsset.CreateEmpty();
            OSMPresets.Find("sp.msao").Build(g2, Vector2.zero);
            Assert.IsNotNull(g2.GetConnectionInto(g2.OutputNode.id, "osm"), "free OSM input is connected");

            var g3 = OSMGraphAsset.CreateEmpty();
            OSMPresets.Find("nh.map").Build(g3, Vector2.zero);
            Assert.IsNotNull(g3.GetConnectionInto(g3.OutputNode.id, "normal"));
            Assert.IsNotNull(g3.GetConnectionInto(g3.OutputNode.id, "height"));

            var g4 = OSMGraphAsset.CreateEmpty();
            OSMPresets.Find("nh.combiner").Build(g4, Vector2.zero);
            Assert.AreEqual(1, OSMBakeSources.FindNormalHeight(g4).Count);
            Assert.IsNull(OSMBakeSources.Readiness(g4, OSMBakeSources.FindNormalHeight(g4)[0]), "preset arrives fully wired");
            Object.DestroyImmediate(g); Object.DestroyImmediate(g2); Object.DestroyImmediate(g3); Object.DestroyImmediate(g4);
        }

        [Test]
        public void ParallaxFade_IsOnByDefault_AndCanBeDisabled()
        {
            var g = OSMGraphAsset.CreateEmpty();
            var hm = g.AddNode(OSMNodeIds.HeightMap, Vector2.zero);
            g.Connect(hm.id, "height", g.OutputNode.id, "height");
            string on = OSMGraphCompiler.CompileLit(g, new OSMCompileOptions()).ShaderSource;
            Assert.IsTrue(on.Contains("OSM_ParallaxOffsetFade("), "fade is on by default");
            g.OutputNode.SetFloat("parallaxFade", 0f);
            string off = OSMGraphCompiler.CompileLit(g, new OSMCompileOptions()).ShaderSource;
            Assert.IsFalse(off.Contains("OSM_ParallaxOffsetFade"), "0 = classic offset");
            Assert.IsFalse(on.Contains("%%"));
            Object.DestroyImmediate(g);
        }
    }
}
