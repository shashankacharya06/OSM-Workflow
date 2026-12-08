using System.Collections.Generic;
using UnityEngine;

namespace OSMWorkflow
{
    // =====================================================================================
    //  Feature B: Metallic/Smoothness (Substance Painter) + AO  ->  OSM
    // =====================================================================================

    public sealed class OSMMetalSmoothAONode : OSMNodeDef
    {
        static readonly OSMParamDef[] P =
        {
            OSMParamDef.Tex("msTexture", "Metallic/Smoothness Texture", "white", "Texture exported by Substance Painter (Unity preset): Metallic in R, Smoothness in A."),
            OSMParamDef.Choice("metalCh", "Metallic Channel", NodeCommon.ChannelNames, 0, "Channel of the Metallic/Smoothness texture that holds Metallic. Default R."),
            OSMParamDef.Choice("smoothCh", "Smoothness Channel", NodeCommon.ChannelNames, 3, "Channel that holds Smoothness (NOT roughness, it is never inverted). Default A."),
            OSMParamDef.Tex("aoTexture", "AO Texture", "white", "Separate ambient occlusion map. 1 = no occlusion."),
            OSMParamDef.Choice("aoCh", "AO Channel", NodeCommon.ChannelNames, 0, "Channel of the AO texture that holds occlusion. Default R."),
            OSMParamDef.Slider("aoStrength", "AO Strength", 0f, 1f, 1f, "Blends from no occlusion (0) to the full AO map (1). Exposed as a material property."),
            OSMParamDef.Slider("metalStrength", "Metallic Multiplier", 0f, 2f, 1f, "Multiplies Metallic; the result is clamped to 0-1."),
            OSMParamDef.Slider("smoothStrength", "Smoothness Multiplier", 0f, 2f, 1f, "Multiplies Smoothness; the result is clamped to 0-1."),
            OSMParamDef.Slider("fbMetal", "Metallic (no texture)", 0f, 1f, 0f, "Used when no Metallic/Smoothness texture is assigned."),
            OSMParamDef.Slider("fbSmooth", "Smoothness (no texture)", 0f, 1f, 0.5f, "Used when no Metallic/Smoothness texture is assigned."),
            OSMParamDef.Slider("fbAO", "AO (no texture)", 0f, 1f, 1f, "Used when no AO texture is assigned."),
            NodeCommon.Tiling(), NodeCommon.Offset(),
            OSMParamDef.Toggle("sepAO", "Separate AO Tiling/Offset", false, "Off: both textures share Tiling/Offset. On: the AO texture uses its own UV transform."),
            OSMParamDef.Vec2("aoTiling", "AO Tiling", Vector2.one).When(d => d.GetBool("sepAO")),
            OSMParamDef.Vec2("aoOffset", "AO Offset", Vector2.zero).When(d => d.GetBool("sepAO"))
        };
        static readonly OSMPortDef[] Out = { new OSMPortDef("osm", "OSM", OSMPortType.OSM) };

        public override string TypeId { get { return OSMNodeIds.MetalSmoothAO; } }
        public override string Title { get { return "Metallic Smoothness + AO"; } }
        public override string Category { get { return "Packing"; } }
        public override string Help
        {
            get
            {
                return "Reads Metallic and Smoothness from a packed texture and AO from a separate texture, then outputs OSM. " +
                       "Default channels: Metallic R, Smoothness A, AO R. Bake using Bake OSM…. " +
                       "Substance Painter's Unity export already stores Smoothness (not Roughness) in alpha, so it is never inverted. " +
                       "Use the channel selectors for custom export presets. Roughness exports still use Roughness Map > Roughness to Smoothness > OSM Combiner.";
            }
        }
        public override IReadOnlyList<OSMParamDef> Params { get { return P; } }
        public override IReadOnlyList<OSMPortDef> Outputs(OSMNodeData d) { return Out; }

        static int Channel(OSMEmitContext c, OSMNodeData d, string key, int def, string label)
        {
            int ch = d.GetInt(key, def);
            if (ch < 0 || ch > 3)
            {
                c.Error(d, label + " channel index " + ch + " is invalid (valid: 0-3 = R, G, B, A).");
                return Mathf.Clamp(ch, 0, 3);
            }
            return ch;
        }

        public override void Emit(OSMEmitContext c, OSMNodeData d)
        {
            int mc = Channel(c, d, "metalCh", 0, "Metallic");
            int sc = Channel(c, d, "smoothCh", 3, "Smoothness");
            int ac = Channel(c, d, "aoCh", 0, "AO");

            var ms = d.GetObject<Texture>("msTexture");
            var ao = d.GetObject<Texture>("aoTexture");

            string metal, smooth, occ;

            if (ms == null)
            {
                c.Warn(d, "No Metallic/Smoothness texture assigned. Using the fallback Metallic and Smoothness values.");
                metal = c.PropFloat(d, "fbMetal", d.GetFloat("fbMetal", 0f));
                smooth = c.PropFloat(d, "fbSmooth", d.GetFloat("fbSmooth", 0.5f));
            }
            else
            {
                OSMNormalHeightTools.CheckMetalSmoothTexture(c, d, ms, mc, sc);
                if (mc == sc) c.Warn(d, "Metallic and Smoothness read the same channel (" + NodeCommon.ChannelNames[mc] + "). Check the channel selectors.");
                string s = c.SampleTextureAt(d, "msTexture", "white", "tiling", "offset", "st", "Metallic/Smoothness");
                metal = s + NodeCommon.ChannelSwizzle[mc];
                smooth = s + NodeCommon.ChannelSwizzle[sc];
            }

            if (ao == null)
            {
                c.Warn(d, "No AO texture assigned. AO uses the fallback value (1 = no occlusion unless changed).");
                occ = c.PropFloat(d, "fbAO", d.GetFloat("fbAO", 1f));
            }
            else
            {
                OSMTextureTools.CheckLinearData(c, d, ao, "AO");
                bool sep = d.GetBool("sepAO");
                string s = sep
                    ? c.SampleTextureAt(d, "aoTexture", "white", "aoTiling", "aoOffset", "aoSt", "AO")
                    : c.SampleTextureAt(d, "aoTexture", "white", "tiling", "offset", "st", "AO");
                occ = s + NodeCommon.ChannelSwizzle[ac];
            }

            string kAO = c.PropFloat(d, "aoStrength", d.GetFloat("aoStrength", 1f));
            string kM = c.PropFloat(d, "metalStrength", d.GetFloat("metalStrength", 1f));
            string kS = c.PropFloat(d, "smoothStrength", d.GetFloat("smoothStrength", 1f));

            // R = AO, G = Smoothness, B = Metallic, A = 1: exactly the OSM convention. No inversion anywhere.
            c.Output(d, "osm", OSMPortType.OSM,
                "float4(saturate(lerp(1.0, " + occ + ", " + kAO + ")), saturate((" + smooth + ") * " + kS + "), saturate((" + metal + ") * " + kM + "), 1.0)");
        }
    }

    // =====================================================================================
    //  Feature A: packed Normal (RGB / RG) + Height (A) input
    // =====================================================================================

    public sealed class OSMNormalHeightMapNode : OSMNodeDef
    {
        public static readonly string[] EncodingNames =
        {
            "Auto (metadata, else RGB XYZ)",
            "RGB: XYZ stored",
            "RG: Z reconstructed"
        };

        static readonly OSMParamDef[] P =
        {
            OSMParamDef.Tex("packed", "Packed Texture", "bump", "RGBA texture: normal in RGB (or RG), height in A. Import as Default, linear (sRGB off), never as Normal Map."),
            OSMParamDef.Choice("encoding", "Normal Encoding", EncodingNames, 0,
                "RGB: x = r*2-1, y = g*2-1, z = b*2-1 (normalized). RG: z = sqrt(1 - x² - y²), blue is ignored. Auto reads the metadata written by the Normal + Height bake and falls back to RGB."),
            OSMParamDef.Slider("strength", "Normal Strength", 0f, 4f, 1f, "Scales the X/Y components. Exposed as a material property."),
            OSMParamDef.Toggle("flipX", "Flip X (Red)", false, "x' = -x (OpenGL/DirectX difference on X)."),
            OSMParamDef.Toggle("flipY", "Flip Y (Green)", false, "y' = -y. This is the usual DirectX/OpenGL difference. Tick both for 'Flip both'."),
            OSMParamDef.Choice("heightCh", "Height Channel", NodeCommon.ChannelNames, 3, "Channel that holds the height. Default A. R/G always hold the normal; B holds it too unless the encoding is RG."),
            OSMParamDef.Number("hMin", "Height Range Min", 0f, "Input value that maps to 0."),
            OSMParamDef.Number("hMax", "Height Range Max", 1f, "Input value that maps to 1."),
            OSMParamDef.Slider("hIntensity", "Height Intensity", 0f, 4f, 1f, "Scales the height around 0.5 (0.5 stays 'no shift'). The final parallax strength is still set by OSM Lit > Height Scale."),
            OSMParamDef.Toggle("hInvert", "Invert Height", false, "Height = 1 - Height (for depth maps)."),
            OSMParamDef.Toggle("parallaxResample", "Re-sample Normal at Parallax UV", true,
                "Only matters when Height feeds OSM Lit. On (default): the normal is sampled again at the shifted UV so it lines up with the other maps (two samples, same memory). Off: ONE texture sample; the normal uses the UV before the parallax shift and can look misaligned."),
            NodeCommon.Tiling(), NodeCommon.Offset()
        };
        static readonly OSMPortDef[] Out =
        {
            new OSMPortDef("normal", "Normal", OSMPortType.Vector3),
            new OSMPortDef("height", "Height", OSMPortType.Float)
        };

        public override string TypeId { get { return OSMNodeIds.NormalHeightMap; } }
        public override string Title { get { return "Normal + Height Map"; } }
        public override string Category { get { return "Input"; } }
        public override string Help
        {
            get
            {
                return "Optional: samples one packed RGBA texture (normal in RGB or RG, height in A) and outputs Normal and Height. " +
                       "Not an OSM texture. Both maps share resolution, compression, mipmaps, filtering and UVs. " +
                       "Connect Normal and Height to OSM Lit. The separate Normal Map and Height Map nodes stay available as the quality/flexibility option.";
            }
        }
        public override IReadOnlyList<OSMParamDef> Params { get { return P; } }
        public override IReadOnlyList<OSMPortDef> Outputs(OSMNodeData d) { return Out; }

        /// <summary>Resolves the Auto setting: metadata first, otherwise RGB.</summary>
        public static OSMNormalEncoding ResolveEncoding(OSMNodeData d, Texture tex, out string how)
        {
            int e = d.GetInt("encoding", 0);
            if (e == 1) { how = "selected on the node"; return OSMNormalEncoding.RGB; }
            if (e == 2) { how = "selected on the node"; return OSMNormalEncoding.RGReconstructZ; }
            OSMNormalHeightMetadata meta;
            if (tex != null && OSMNormalHeightTools.TryReadMetadata(tex, out meta))
            {
                how = "read from the texture metadata";
                return meta.encoding == (int)OSMNormalEncoding.RGReconstructZ ? OSMNormalEncoding.RGReconstructZ : OSMNormalEncoding.RGB;
            }
            how = "Auto fallback (no metadata)";
            return OSMNormalEncoding.RGB;
        }

        public override void Emit(OSMEmitContext c, OSMNodeData d)
        {
            var tex = d.GetObject<Texture>("packed");
            if (tex == null)
            {
                c.Output(d, "normal", OSMPortType.Vector3, "float3(0.0, 0.0, 1.0)");
                c.Output(d, "height", OSMPortType.Float, "0.5");
                c.Info(d, "No texture assigned. Outputs a flat normal and a neutral height of 0.5.");
                return;
            }

            int hc = d.GetInt("heightCh", 3);
            if (hc < 0 || hc > 3) { c.Error(d, "Height channel index " + hc + " is invalid (valid: 0-3 = R, G, B, A)."); hc = Mathf.Clamp(hc, 0, 3); }

            string how;
            var enc = ResolveEncoding(d, tex, out how);
            bool rg = enc == OSMNormalEncoding.RGReconstructZ;
            if (rg) c.RequireHelper(OSMHelpers.RGNormal);

            if (hc <= 1 || (hc == 2 && !rg))
                c.Warn(d, "Height is read from channel " + NodeCommon.ChannelNames[hc] + ", which also stores the normal in this encoding. Use A" + (rg ? " or B" : "") + ".");
            c.Info(d, "Normal encoding: " + (rg ? "RG with reconstructed Z" : "RGB (XYZ)") + " (" + how + "). Height channel: " + NodeCommon.ChannelNames[hc] + ".");
            OSMNormalHeightTools.CheckPackedTexture(c, d, tex, hc, enc);

            // Is Height feeding the parallax of OSM Lit? Then the height has to be sampled before the UV shift.
            var outNode = c.Graph.OutputNode;
            var hconn = outNode != null ? c.Graph.GetConnectionInto(outNode.id, "height") : null;
            bool feedsParallax = hconn != null && hconn.fromNode == d.id;
            bool resample = feedsParallax && d.GetBool("parallaxResample", true);
            if (feedsParallax)
                c.Info(d, resample
                    ? "Parallax is active: the normal is re-sampled at the shifted UV (2 texture samples)."
                    : "Parallax is active: ONE texture sample is used, so the normal is evaluated at the UV before the parallax shift. Enable 'Re-sample Normal at Parallax UV' for an exact (2-sample) result.");
            else if (!d.GetBool("parallaxResample", true))
                c.Info(d, "'Re-sample Normal at Parallax UV' has no effect: Height of this node is not connected to OSM Lit > Height.");

            string k = c.PropFloat(d, "strength", d.GetFloat("strength", 1f));
            string sx = c.PropFloat(d, "signX", d.GetBool("flipX") ? -1f : 1f);
            string sy = c.PropFloat(d, "signY", d.GetBool("flipY") ? -1f : 1f);
            string decode = rg ? "OSM_RGNormal(" : "OSM_RawNormal(";

            // Height: invert -> range remap -> intensity around 0.5. Defaults are an identity.
            string s = c.SampleTexture(d, "packed", "bump");
            string inv = c.PropFloat(d, "hInv", d.GetBool("hInvert") ? 1f : 0f);
            string hMin = c.PropFloat(d, "hMin", d.GetFloat("hMin", 0f));
            float range = Mathf.Max(1e-4f, d.GetFloat("hMax", 1f) - d.GetFloat("hMin", 0f));
            string hScale = c.PropFloat(d, "hScale", 1f / range);
            string hK = c.PropFloat(d, "hIntensity", d.GetFloat("hIntensity", 1f));
            string h0 = "abs(" + inv + " - " + s + NodeCommon.ChannelSwizzle[hc] + ")";
            string h1 = "saturate((" + h0 + " - " + hMin + ") * " + hScale + ")";
            c.Output(d, "height", OSMPortType.Float, "saturate((" + h1 + " - 0.5) * " + hK + " + 0.5)");

            if (resample)
            {
                // Evaluated lazily, when the first consumer reads it, i.e. after "uv += parallax offset".
                string tp = c.PropName(d, "packed");
                string st = c.PropName(d, "st");
                c.OutputLazy(d, "normal", OSMPortType.Vector3,
                    decode + "OSM_SAMPLE(" + tp + ", uv * " + st + ".xy + " + st + ".zw), " + k + ") * float3(" + sx + ", " + sy + ", 1.0)");
            }
            else
            {
                c.Output(d, "normal", OSMPortType.Vector3, decode + s + ", " + k + ") * float3(" + sx + ", " + sy + ", 1.0)");
            }
        }
    }

    // =====================================================================================
    //  Feature A: Normal + Height Combiner (processing/packing node, bakeable)
    // =====================================================================================

    public sealed class OSMNormalHeightPackerNode : OSMNodeDef
    {
        static readonly OSMParamDef[] P =
        {
            OSMParamDef.Choice("encoding", "Normal Encoding", new[] { "RGB: XYZ stored", "RG: Z reconstructed" }, 0,
                "RGB stores X, Y, Z. RG stores X, Y and the shader reconstructs Z (blue is written as 1 and ignored). Recorded in the baked texture's metadata.")
        };
        static readonly OSMPortDef[] In =
        {
            new OSMPortDef("normal", "Normal → RGB/RG", OSMPortType.Vector3),
            new OSMPortDef("height", "Height → A", OSMPortType.Float)
        };
        static readonly OSMPortDef[] Out = { new OSMPortDef("packed", "Normal + Height", OSMPortType.NormalHeight) };

        public override string TypeId { get { return OSMNodeIds.NormalHeightPacker; } }
        public override string Title { get { return "Normal + Height Combiner"; } }
        public override string Category { get { return "Packing"; } }
        public override string Help
        {
            get
            {
                return "Combines a tangent-space normal and height value into RGBA (RGB = encoded normal, A = height). Use Bake Normal + Height… to save the packed texture. " +
                       "Connect a Normal Map (or Normal Convention Converter) and a Height Map. Not OSM: it cannot connect to the OSM input. " +
                       "Normal and height will share one resolution, compression, mip chain and UV layout. Read the baked texture with the 'Normal + Height Map' node.";
            }
        }
        public override IReadOnlyList<OSMParamDef> Params { get { return P; } }
        public override IReadOnlyList<OSMPortDef> Inputs(OSMNodeData d) { return In; }
        public override IReadOnlyList<OSMPortDef> Outputs(OSMNodeData d) { return Out; }

        public static OSMNormalEncoding EncodingOf(OSMNodeData d)
        {
            return d.GetInt("encoding", 0) == 1 ? OSMNormalEncoding.RGReconstructZ : OSMNormalEncoding.RGB;
        }

        public override void Emit(OSMEmitContext c, OSMNodeData d)
        {
            var nconn = c.Graph.GetConnectionInto(d.id, "normal");
            if (nconn != null && nconn.fromPort != "normal")
                c.Warn(d, "The normal input is not connected to a recognised normal output (Normal Map, Normal Convention Converter, Normal + Height Map). Check that it is a tangent-space normal.");
            string n = c.Input(d, "normal");
            if (n == null) { c.Warn(d, "No normal connected. Using a flat normal."); n = "float3(0.0, 0.0, 1.0)"; }
            string h = c.Input(d, "height");
            if (h == null) { c.Warn(d, "No height connected. Using a neutral height of 0.5."); h = "0.5"; }

            // Safe normalisation: a zero vector must never write NaN into the texture.
            string nv = c.NewVar(OSMPortType.Vector3, "(" + n + ") * rsqrt(max(dot(" + n + ", " + n + "), 1e-8))", "nrm");
            string expr = EncodingOf(d) == OSMNormalEncoding.RGReconstructZ
                ? "float4(" + nv + ".xy * 0.5 + 0.5, 1.0, saturate(" + h + "))"
                : "float4(" + nv + " * 0.5 + 0.5, saturate(" + h + "))";
            c.Output(d, "packed", OSMPortType.NormalHeight, expr);
        }
    }
}
