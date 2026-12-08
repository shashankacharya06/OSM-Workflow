using System.Collections.Generic;

namespace OSMWorkflow
{
    /// <summary>One selectable output port of a node that can feed a bake.</summary>
    public struct OSMBakeSource
    {
        public string NodeId, Port, Label;
    }

    /// <summary>
    /// Typed source discovery for the bake window. Each bake target only sees compatible outputs, so the original OSM
    /// path is untouched and nothing is inferred from file names.
    /// </summary>
    public static class OSMBakeSources
    {
        /// <summary>OSM-typed outputs (unchanged rule: every OSM port except the one of an already baked OSM Texture Input).</summary>
        public static List<OSMBakeSource> FindOsm(OSMGraphAsset g, out int defaultIndex)
        {
            var list = new List<OSMBakeSource>();
            defaultIndex = 0;
            if (g == null) return list;
            var o = g.OutputNode;
            var feeding = o != null ? g.GetConnectionInto(o.id, "osm") : null;
            foreach (var n in g.nodes)
            {
                var def = OSMNodeRegistry.Get(n.typeId);
                if (def == null || n.typeId == OSMNodeIds.OSMTexture) continue;
                foreach (var p in def.Outputs(n))
                {
                    if (p.Type != OSMPortType.OSM) continue;
                    list.Add(new OSMBakeSource { NodeId = n.id, Port = p.Key, Label = g.DisplayName(n) });
                    if (feeding != null && feeding.fromNode == n.id && feeding.fromPort == p.Key) defaultIndex = list.Count - 1;
                }
            }
            return list;
        }

        /// <summary>Normal + Height typed outputs (the Normal + Height Combiner).</summary>
        public static List<OSMBakeSource> FindNormalHeight(OSMGraphAsset g)
        {
            var list = new List<OSMBakeSource>();
            if (g == null) return list;
            foreach (var n in g.nodes)
            {
                var def = OSMNodeRegistry.Get(n.typeId);
                if (def == null) continue;
                foreach (var p in def.Outputs(n))
                    if (p.Type == OSMPortType.NormalHeight)
                        list.Add(new OSMBakeSource { NodeId = n.id, Port = p.Key, Label = g.DisplayName(n) });
            }
            return list;
        }

        /// <summary>
        /// Returns null when the packing node is set up well enough to bake, otherwise a message naming what is missing.
        /// Only the new packing nodes are gated; the OSM Combiner behaves exactly as before.
        /// </summary>
        public static string Readiness(OSMGraphAsset g, OSMBakeSource src)
        {
            var n = g.FindNode(src.NodeId);
            if (n == null) return "The source node no longer exists.";
            var missing = new List<string>();
            if (n.typeId == OSMNodeIds.NormalHeightPacker)
            {
                if (g.GetConnectionInto(n.id, "normal") == null) missing.Add("a normal (connect a Normal Map)");
                if (g.GetConnectionInto(n.id, "height") == null) missing.Add("a height (connect a Height Map)");
            }
            else if (n.typeId == OSMNodeIds.MetalSmoothAO)
            {
                if (n.GetObject<UnityEngine.Texture>("msTexture") == null) missing.Add("the Metallic/Smoothness texture");
                if (n.GetObject<UnityEngine.Texture>("aoTexture") == null) missing.Add("the AO texture");
            }
            if (missing.Count == 0) return null;
            return "Assign " + string.Join(" and ", missing) + " on '" + OSMNodeRegistry.Get(n.typeId).Title + "' before baking.";
        }

        /// <summary>Normal sources: Vector3 outputs named "normal" (Normal Map, Normal Convention Converter, Normal + Height Map...).</summary>
        public static List<OSMBakeSource> FindNormals(OSMGraphAsset g, out int defaultIndex)
        {
            return Find(g, "normal", OSMPortType.Vector3, true, out defaultIndex);
        }

        /// <summary>Height sources: every scalar (Float) output, ports named "height" first.</summary>
        public static List<OSMBakeSource> FindHeights(OSMGraphAsset g, out int defaultIndex)
        {
            return Find(g, "height", OSMPortType.Float, false, out defaultIndex);
        }

        static List<OSMBakeSource> Find(OSMGraphAsset g, string outputInput, OSMPortType type, bool onlyNamedPort, out int defaultIndex)
        {
            var list = new List<OSMBakeSource>();
            var preferred = new List<OSMBakeSource>();
            defaultIndex = 0;
            if (g == null) return list;
            var o = g.OutputNode;
            var feeding = o != null ? g.GetConnectionInto(o.id, outputInput) : null;
            foreach (var n in g.nodes)
            {
                var def = OSMNodeRegistry.Get(n.typeId);
                if (def == null) continue;
                foreach (var p in def.Outputs(n))
                {
                    if (p.Type != type) continue;
                    bool named = p.Key == outputInput;
                    if (onlyNamedPort && !named) continue;
                    var src = new OSMBakeSource { NodeId = n.id, Port = p.Key, Label = g.DisplayName(n) + " > " + p.Label };
                    (named ? preferred : list).Add(src);
                }
            }
            preferred.AddRange(list);
            if (feeding != null)
                for (int i = 0; i < preferred.Count; i++)
                    if (preferred[i].NodeId == feeding.fromNode && preferred[i].Port == feeding.fromPort) { defaultIndex = i; break; }
            return preferred;
        }

        public static int IndexOf(List<OSMBakeSource> list, string nodeId, string port)
        {
            for (int i = 0; i < list.Count; i++)
                if (list[i].NodeId == nodeId && list[i].Port == port) return i;
            return -1;
        }
    }
}
