using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

namespace OSMWorkflow
{
    public sealed class OSMNormalHeightBakeResult
    {
        public Texture2D Texture;
        public string Message;
        public bool Warning;
    }

    /// <summary>
    /// Bakes the optional packed Normal + Height texture (RGB or RG = normal, A = height). It never writes OSM metadata and
    /// never touches the OSM bake path. Source textures are never modified.
    /// </summary>
    public static class OSMNormalHeightBaker
    {
        // Documented verification tolerances, in 8-bit steps (value * 255).
        public const float TolUncompressed = 2f;
        public const float TolCompressedRgbMean = 4f;
        public const float TolCompressedAlphaMean = 3f;
        const long MaxVerifyPixels = 8192L * 8192L;

        struct Expected { public int X, Y; public Color32 C; }

        public static string AssetPath(OSMNormalHeightBakeSettings s)
        {
            string folder = (s.folder ?? "Assets").Replace('\\', '/').TrimEnd('/');
            string name = string.IsNullOrWhiteSpace(s.fileName) ? "Packed_NormalHeight" : s.fileName.Trim();
            foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            return folder + "/" + name + ".png";
        }

        public static OSMNormalHeightBakeResult Bake(OSMGraphAsset graph, OSMCompileResult compile, OSMNormalHeightBakeSettings s, OSMBakePlan plan)
        {
            try
            {
                EditorUtility.DisplayProgressBar("OSM Workflow", "Baking the Normal + Height texture on the GPU...", 0.4f);
                return BakeInner(graph, compile, s, plan);
            }
            finally { EditorUtility.ClearProgressBar(); }
        }

        static OSMNormalHeightBakeResult Fail(string msg) { return new OSMNormalHeightBakeResult { Message = msg }; }

        static OSMNormalHeightBakeResult BakeInner(OSMGraphAsset graph, OSMCompileResult compile, OSMNormalHeightBakeSettings s, OSMBakePlan plan)
        {
            string path = AssetPath(s);
            if (!path.StartsWith("Assets/", StringComparison.Ordinal)) return Fail("The output folder must be inside the project's Assets folder.");

            bool sixteen = s.bitDepth == OSMBitDepth.Bits16;
            string error;
            var rt = OSMTextureBaker.Evaluate(compile, plan.Width, plan.Height, sixteen, out error);
            if (rt == null) return Fail("Bake failed: " + error);

            byte[] png;
            var expected = new List<Expected>();
            var prev = RenderTexture.active;
            try
            {
                RenderTexture.active = rt;
                int w = plan.Width, h = plan.Height;
                int step = Mathf.Max(1, Mathf.Max(w, h) / 256);
                if (!sixteen)
                {
                    var tex = new Texture2D(w, h, TextureFormat.RGBA32, false, true);
                    tex.ReadPixels(new Rect(0, 0, w, h), 0, 0, false);
                    var px = tex.GetRawTextureData<Color32>();   // no managed copy of the whole image
                    for (int y = 0; y < h; y += step) for (int x = 0; x < w; x += step) expected.Add(new Expected { X = x, Y = y, C = px[y * w + x] });
                    png = tex.EncodeToPNG();
                    UnityEngine.Object.DestroyImmediate(tex);
                }
                else
                {
                    var tex = new Texture2D(w, h, TextureFormat.RGBAFloat, false, true);
                    tex.ReadPixels(new Rect(0, 0, w, h), 0, 0, false);
                    Color[] px = tex.GetPixels();
                    var u16 = new ushort[px.Length * 4];
                    for (int i = 0; i < px.Length; i++)
                    {
                        u16[i * 4 + 0] = (ushort)Mathf.RoundToInt(Mathf.Clamp01(px[i].r) * 65535f);
                        u16[i * 4 + 1] = (ushort)Mathf.RoundToInt(Mathf.Clamp01(px[i].g) * 65535f);
                        u16[i * 4 + 2] = (ushort)Mathf.RoundToInt(Mathf.Clamp01(px[i].b) * 65535f);
                        u16[i * 4 + 3] = (ushort)Mathf.RoundToInt(Mathf.Clamp01(px[i].a) * 65535f);
                    }
                    for (int y = 0; y < h; y += step)
                        for (int x = 0; x < w; x += step)
                        {
                            var p = px[y * w + x];
                            expected.Add(new Expected { X = x, Y = y, C = new Color32((byte)Mathf.RoundToInt(Mathf.Clamp01(p.r) * 255f), (byte)Mathf.RoundToInt(Mathf.Clamp01(p.g) * 255f), (byte)Mathf.RoundToInt(Mathf.Clamp01(p.b) * 255f), (byte)Mathf.RoundToInt(Mathf.Clamp01(p.a) * 255f)) });
                        }
                    var bytes = new byte[u16.Length * 2];
                    Buffer.BlockCopy(u16, 0, bytes, 0, bytes.Length);
                    png = ImageConversion.EncodeArrayToPNG(bytes, GraphicsFormat.R16G16B16A16_UNorm, (uint)w, (uint)h);
                    UnityEngine.Object.DestroyImmediate(tex);
                }
            }
            finally
            {
                RenderTexture.active = prev;
                UnityEngine.Object.DestroyImmediate(rt);
            }
            if (png == null || png.Length == 0) return Fail("PNG encoding failed.");

            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, png);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);

            var imp = AssetImporter.GetAtPath(path) as TextureImporter;
            if (imp == null) return Fail("Saved '" + path + "' but could not configure its importer.");

            // Packed data: Default texture type (NOT Normal Map), linear, alpha kept as data.
            imp.textureType = TextureImporterType.Default;
            imp.textureShape = TextureImporterShape.Texture2D;
            imp.sRGBTexture = false;
            imp.alphaSource = TextureImporterAlphaSource.FromInput;     // the height lives in alpha
            imp.alphaIsTransparency = false;                            // would bleed colour into low-alpha texels and corrupt the normal
            imp.mipMapsPreserveCoverage = false;                        // would rewrite alpha during mip generation
            imp.mipmapEnabled = s.mipmaps;
            imp.filterMode = s.filter;
            imp.wrapMode = s.wrap;
            imp.npotScale = TextureImporterNPOTScale.None;
            imp.isReadable = false;
            imp.maxTextureSize = Mathf.Min(16384, Mathf.NextPowerOfTwo(Mathf.Max(plan.Width, plan.Height)));   // never downscale silently
            switch (sixteen ? OSMCompressionChoice.Uncompressed : s.compression)
            {
                case OSMCompressionChoice.Uncompressed: imp.textureCompression = TextureImporterCompression.Uncompressed; break;
                case OSMCompressionChoice.Compressed: imp.textureCompression = TextureImporterCompression.Compressed; break;
                default: imp.textureCompression = TextureImporterCompression.CompressedHQ; break;
            }
            OSMNormalHeightTools.WriteMetadata(imp, new OSMNormalHeightMetadata
            {
                convention = OSMNormalHeightTools.ConventionFor(s.encoding),
                encoding = (int)s.encoding,
                heightChannel = "A",
                width = plan.Width, height = plan.Height, bitDepth = sixteen ? 16 : 8,
                sourceGraphGuid = graph != null ? graph.graphGuid : null,
                bakedUtc = DateTime.UtcNow.ToString("o")
            });
            imp.SaveAndReimport();

            var result = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            var r = new OSMNormalHeightBakeResult { Texture = result };
            var sb = new System.Text.StringBuilder();
            sb.Append("Baked Normal + Height ").Append(plan.Width).Append('x').Append(plan.Height).Append(" (").Append(sixteen ? 16 : 8).Append("-bit, ")
              .Append(s.encoding == OSMNormalEncoding.RGReconstructZ ? "RG + reconstructed Z" : "RGB").Append(") to ").Append(path).Append('.');

            if (result == null) { r.Message = sb.Append(" WARNING: the imported asset could not be loaded for verification.").ToString(); r.Warning = true; return r; }

            if (sixteen)
            {
                uint bpp = GraphicsFormatUtility.GetBlockSize(result.graphicsFormat);
                if (bpp < 8) { sb.Append(" WARNING: Unity imported it as 8-bit; 16-bit precision is NOT preserved on this setup."); r.Warning = true; }
                else sb.Append(" 16-bit precision was preserved by the importer.");
            }

            bool hasAlpha = GraphicsFormatUtility.HasAlphaChannel(result.graphicsFormat);
            sb.Append(" Imported format: ").Append(result.graphicsFormat).Append('.');
            if (!hasAlpha)
            {
                sb.Append(" WARNING: this format has no alpha channel, so the height is NOT preserved. Use an RGBA format (BC7/DXT5, ASTC, or uncompressed).");
                r.Warning = true;
            }
            string bad = OSMNormalHeightTools.FindAlphaLosingOverride(imp);
            if (bad != null)
            {
                sb.Append(" WARNING: ").Append(bad).Append(" and cannot hold the height alpha. Use an RGBA format.");
                r.Warning = true;
            }

            bool compressed = GraphicsFormatUtility.IsCompressedFormat(result.graphicsFormat);
            if ((long)plan.Width * plan.Height <= MaxVerifyPixels)
            {
                string v = Verify(result, expected, plan.Width, plan.Height, compressed, ref r.Warning);
                sb.Append(' ').Append(v);
            }
            else sb.Append(" Post-import pixel verification was skipped (texture larger than 8192x8192).");

            if (compile.Textures.Count > 0 && plan.Inputs.Count > 0)
            {
                int resampled = 0;
                foreach (var i in plan.Inputs) if (i.Value.x != plan.Width || i.Value.y != plan.Height) resampled++;
                if (resampled > 0) sb.Append(' ').Append(resampled).Append(" input(s) were resampled to the output size.");
            }
            sb.Append(" Both maps now share this texture's resolution, compression, mipmaps, filter, wrap and UVs.");
            r.Message = sb.ToString();
            return r;
        }

        /// <summary>
        /// Reads the imported texture back through the GPU (as a shader would sample it) and compares it with what was baked.
        /// Checks RGB (normal) and alpha (height) after compression and mip generation of the imported asset.
        /// </summary>
        static string Verify(Texture2D tex, List<Expected> expected, int w, int h, bool compressed, ref bool warning)
        {
            if (tex.width != w || tex.height != h)
            {
                warning = true;
                return "WARNING: the imported size (" + tex.width + "x" + tex.height + ") differs from the baked size (" + w + "x" + h + ").";
            }
            var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            var prev = RenderTexture.active;
            Unity.Collections.NativeArray<Color32> px;
            Texture2D rb = null;
            try
            {
                OSMUtilityShaders.BlitChannel(tex, rt, 5);              // raw RGBA
                RenderTexture.active = rt;
                rb = new Texture2D(w, h, TextureFormat.RGBA32, false, true);
                rb.ReadPixels(new Rect(0, 0, w, h), 0, 0, false);
                px = rb.GetRawTextureData<Color32>();
            }
            finally
            {
                RenderTexture.active = prev;
                RenderTexture.ReleaseTemporary(rt);
            }

            double rgbSum = 0, aSum = 0; float rgbMax = 0, aMax = 0;
            foreach (var e in expected)
            {
                var g = px[e.Y * w + e.X];
                float dr = Mathf.Abs(g.r - e.C.r), dg = Mathf.Abs(g.g - e.C.g), db = Mathf.Abs(g.b - e.C.b), da = Mathf.Abs(g.a - e.C.a);
                float rgb = Mathf.Max(dr, Mathf.Max(dg, db));
                rgbSum += (dr + dg + db) / 3f; aSum += da;
                rgbMax = Mathf.Max(rgbMax, rgb); aMax = Mathf.Max(aMax, da);
            }
            UnityEngine.Object.DestroyImmediate(rb);
            double rgbMean = rgbSum / Mathf.Max(1, expected.Count), aMean = aSum / Mathf.Max(1, expected.Count);
            bool ok = compressed
                ? rgbMean <= TolCompressedRgbMean && aMean <= TolCompressedAlphaMean
                : rgbMax <= TolUncompressed && aMax <= TolUncompressed;
            if (!ok) warning = true;
            return (ok ? "Verified" : "WARNING: verification outside tolerance") + " after import (" + (compressed ? "compressed" : "uncompressed") + ", " + expected.Count + " samples): "
                   + "normal RGB mean error " + rgbMean.ToString("0.00") + "/255 (max " + rgbMax.ToString("0") + "), "
                   + "height alpha mean error " + aMean.ToString("0.00") + "/255 (max " + aMax.ToString("0") + "). "
                   + (compressed ? "Tolerance: mean <= " + TolCompressedRgbMean + " (RGB) / " + TolCompressedAlphaMean + " (alpha)." : "Tolerance: <= " + TolUncompressed + " per channel.");
        }
    }
}
