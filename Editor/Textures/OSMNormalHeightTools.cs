using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

namespace OSMWorkflow
{
    /// <summary>Names of optional HLSL helper functions (see OSMEmitContext.RequireHelper).</summary>
    public static class OSMHelpers
    {
        public const string RGNormal = "rgnormal";
        public const string ParallaxFade = "parallaxfade";
    }

    /// <summary>
    /// Metadata of a baked Normal + Height texture. It uses its own prefix and format id, so a Normal + Height
    /// texture can never be mistaken for an OSM texture (and vice versa).
    /// </summary>
    [Serializable]
    public sealed class OSMNormalHeightMetadata
    {
        public string format = OSMNormalHeightTools.FormatId;
        public string convention;
        public int encoding;              // OSMNormalEncoding
        public string heightChannel = "A";
        public int version = 1;
        public int width;
        public int height;
        public int bitDepth = 8;
        public string sourceGraphGuid;
        public string bakedUtc;
    }

    /// <summary>Metadata, import checks and diagnostics for the optional Normal + Height texture and the Metallic/Smoothness input.</summary>
    public static class OSMNormalHeightTools
    {
        public const string FormatId = "OSMWorkflow.NormalHeightTexture";
        public const string ConventionRGB = "NORMALHEIGHT_RGB_XYZ_A_HEIGHT";
        public const string ConventionRG = "NORMALHEIGHT_RG_RECONSTRUCTZ_A_HEIGHT";
        const string Prefix = "OSMNH1:";

        static readonly string[] NoAlphaFormats =
        {
            "DXT1", "DXT1Crunched", "ETC_RGB4", "ETC_RGB4Crunched", "ETC2_RGB4", "ETC2_RGB4_PUNCHTHROUGH_ALPHA",
            "PVRTC_RGB2", "PVRTC_RGB4", "RGB16", "RGB24", "RGB48", "BC4", "BC5", "R8", "R16", "RG16", "RG32",
            "EAC_R", "EAC_RG", "EAC_R_SIGNED", "EAC_RG_SIGNED", "RHalf", "RGHalf", "RFloat", "RGFloat"
        };

        static readonly string[] PlatformNames = { "Standalone", "iPhone", "Android", "WebGL" };

        public static string ConventionFor(OSMNormalEncoding e)
        {
            return e == OSMNormalEncoding.RGReconstructZ ? ConventionRG : ConventionRGB;
        }

        // Compiles run on every (debounced) edit; the source-alpha query is cached per asset until the asset changes.
        static readonly Dictionary<string, KeyValuePair<Hash128, bool>> AlphaCache =
            new Dictionary<string, KeyValuePair<Hash128, bool>>();

        public static bool SourceHasAlpha(TextureImporter imp)
        {
            string path = imp.assetPath;
            Hash128 h = AssetDatabase.GetAssetDependencyHash(path);
            KeyValuePair<Hash128, bool> e;
            if (AlphaCache.TryGetValue(path, out e) && e.Key == h) return e.Value;
            bool has = imp.DoesSourceTextureHaveAlpha();
            AlphaCache[path] = new KeyValuePair<Hash128, bool>(h, has);
            return has;
        }

        // ------------------------------------------------------------------ metadata

        public static bool TryReadMetadata(Texture tex, out OSMNormalHeightMetadata meta)
        {
            meta = null;
            var imp = OSMTextureTools.GetImporter(tex);
            if (imp == null || string.IsNullOrEmpty(imp.userData) || !imp.userData.StartsWith(Prefix, StringComparison.Ordinal)) return false;
            try { meta = JsonUtility.FromJson<OSMNormalHeightMetadata>(imp.userData.Substring(Prefix.Length)); }
            catch (Exception) { meta = null; }
            return meta != null && meta.format == FormatId;
        }

        public static void WriteMetadata(TextureImporter imp, OSMNormalHeightMetadata meta)
        {
            imp.userData = Prefix + JsonUtility.ToJson(meta);
        }

        // ------------------------------------------------------------------ format helpers

        /// <summary>True for texture formats that cannot store an 8-bit alpha channel (so they would destroy packed height).</summary>
        public static bool FormatLacksAlpha(TextureImporterFormat f)
        {
            string n = f.ToString();
            if (Array.IndexOf(NoAlphaFormats, n) >= 0) return true;
            return n.StartsWith("ASTC_RGB_", StringComparison.Ordinal);   // legacy ASTC RGB-only names
        }

        /// <summary>Reports platform overrides whose format cannot hold the height alpha.</summary>
        public static string FindAlphaLosingOverride(TextureImporter imp)
        {
            if (imp == null) return null;
            foreach (var p in PlatformNames)
            {
                var s = imp.GetPlatformTextureSettings(p);
                if (s != null && s.overridden && FormatLacksAlpha(s.format))
                    return p + " override uses " + s.format;
            }
            return null;
        }

        // ------------------------------------------------------------------ diagnostics: packed Normal + Height

        public static void CheckPackedTexture(OSMEmitContext c, OSMNodeData n, Texture tex, int heightChannel, OSMNormalEncoding encoding)
        {
            var imp = OSMTextureTools.GetImporter(tex);
            if (imp == null) return;

            if (imp.textureType == TextureImporterType.NormalMap)
                c.Warn(n, "Packed texture '" + tex.name + "' is imported as a Normal Map. The importer swizzles/compresses it for normals only and the height alpha is not usable. Use the Default texture type.",
                    "Set to Default", () => OSMTextureTools.Fix(tex, i => { i.textureType = TextureImporterType.Default; i.sRGBTexture = false; }));
            if (imp.sRGBTexture)
                c.Warn(n, "Packed texture '" + tex.name + "' has sRGB enabled. Normal and height are data and would be gamma-decoded.",
                    "Disable sRGB", () => OSMTextureTools.Fix(tex, i => i.sRGBTexture = false));

            if (heightChannel == 3)
            {
                if (!SourceHasAlpha(imp))
                    c.Warn(n, "Packed texture '" + tex.name + "' has no alpha channel in its source file, so the height reads as 1. Re-export it as RGBA or choose another height channel.");
                else
                {
                    if (imp.alphaSource == TextureImporterAlphaSource.None)
                        c.Warn(n, "Packed texture '" + tex.name + "' ignores its alpha channel (Alpha Source = None), so the height is lost.",
                            "Use Input Texture Alpha", () => OSMTextureTools.Fix(tex, i => i.alphaSource = TextureImporterAlphaSource.FromInput));
                    if (imp.alphaIsTransparency)
                        c.Warn(n, "Packed texture '" + tex.name + "' has 'Alpha Is Transparency' on. Unity then bleeds colours into low-alpha areas, which corrupts the normal wherever the height is low.",
                            "Disable Alpha Is Transparency", () => OSMTextureTools.Fix(tex, i => i.alphaIsTransparency = false));
                }
                if (!GraphicsFormatUtility.HasAlphaChannel(tex.graphicsFormat))
                    c.Warn(n, "The imported format of '" + tex.name + "' (" + tex.graphicsFormat + ") has no alpha channel, so height cannot be stored. Choose an RGBA format such as BC7, DXT5, ASTC or uncompressed RGBA.");
                string bad = FindAlphaLosingOverride(imp);
                if (bad != null)
                    c.Warn(n, "Platform format problem for '" + tex.name + "': " + bad + ". That format cannot preserve the height alpha. Use an RGBA format (BC7/DXT5 on desktop, ASTC on mobile).");
            }

            OSMNormalHeightMetadata meta;
            if (TryReadMetadata(tex, out meta))
            {
                if (meta.encoding != (int)encoding)
                    c.Warn(n, "The texture was baked as '" + meta.convention + "' but the node decodes it as '" + ConventionFor(encoding) + "'. Set Encoding to Auto.");
                else
                    c.Info(n, "Recognised as a Normal + Height texture by OSM Workflow (" + meta.convention + ", " + meta.width + "x" + meta.height + ", " + meta.bitDepth + "-bit).");
            }
            else
            {
                c.Info(n, "No Normal + Height metadata found. The texture is assumed to follow the encoding selected on the node, with height in the selected channel.");
            }
        }

        // ------------------------------------------------------------------ diagnostics: Metallic/Smoothness + AO

        /// <summary>
        /// Linear-data checks plus alpha-channel checks when one of the used channels is alpha
        /// (Substance Painter's Unity preset stores smoothness there).
        /// </summary>
        public static void CheckMetalSmoothTexture(OSMEmitContext c, OSMNodeData n, Texture tex, int metalChannel, int smoothChannel)
        {
            OSMTextureTools.CheckLinearData(c, n, tex, "Metallic/Smoothness");
            if (metalChannel != 3 && smoothChannel != 3) return;
            var imp = OSMTextureTools.GetImporter(tex);
            if (imp == null) return;
            string what = smoothChannel == 3 ? "smoothness" : "metallic";
            if (!SourceHasAlpha(imp))
            {
                c.Warn(n, "The " + what + " is read from Alpha, but '" + tex.name + "' has no alpha channel in its source file (it will read as 1). Re-export it as RGBA or change the channel.");
                return;
            }
            if (imp.alphaSource == TextureImporterAlphaSource.None)
                c.Warn(n, "The " + what + " is read from Alpha, but '" + tex.name + "' ignores its alpha (Alpha Source = None).",
                    "Use Input Texture Alpha", () => OSMTextureTools.Fix(tex, i => i.alphaSource = TextureImporterAlphaSource.FromInput));
            if (imp.alphaIsTransparency)
                c.Warn(n, "'" + tex.name + "' has 'Alpha Is Transparency' on, which bleeds colours into low-alpha areas and corrupts the other channels.",
                    "Disable Alpha Is Transparency", () => OSMTextureTools.Fix(tex, i => i.alphaIsTransparency = false));
            if (!GraphicsFormatUtility.HasAlphaChannel(tex.graphicsFormat))
                c.Warn(n, "The imported format of '" + tex.name + "' (" + tex.graphicsFormat + ") has no alpha channel. Use an RGBA format.");
        }
    }
}
