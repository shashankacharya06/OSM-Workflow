using System;
using UnityEngine;

namespace OSMWorkflow
{
    /// <summary>A ready-wired group of nodes that can be inserted into the current graph (node search / library > Presets).</summary>
    public sealed class OSMPreset
    {
        public string Id, Title, Help;
        /// <summary>Adds the nodes and connections to the graph. Returns a message for the user, or null.</summary>
        public Func<OSMGraphAsset, Vector2, string> Build;
    }

    /// <summary>
    /// Presets only add nodes. They never delete anything and only fill OSM Lit inputs that are still empty,
    /// so inserting one cannot change an existing material setup.
    /// </summary>
    public static class OSMPresets
    {
        public static readonly OSMPreset[] All =
        {
            new OSMPreset
            {
                Id = "sp.msao", Title = "Substance Painter: Metallic/Smoothness + AO",
                Help = "Inserts a 'Metallic Smoothness + AO' node (Metallic R, Smoothness A, AO R) and connects it to OSM Lit if that input is free. Bake with Bake OSM….",
                Build = (g, p) =>
                {
                    var n = g.AddNode(OSMNodeIds.MetalSmoothAO, p);
                    var o = g.OutputNode;
                    return ConnectFree(g, n, "osm", o, "osm") ? null : "Inserted, but OSM Lit > OSM was already connected, so the new node is not connected.";
                }
            },
            new OSMPreset
            {
                Id = "nh.map", Title = "Packed Normal + Height texture",
                Help = "Inserts a 'Normal + Height Map' node (one texture sample) and connects Normal and Height to OSM Lit where those inputs are free.",
                Build = (g, p) =>
                {
                    var n = g.AddNode(OSMNodeIds.NormalHeightMap, p);
                    var o = g.OutputNode;
                    bool a = ConnectFree(g, n, "normal", o, "normal");
                    bool b = ConnectFree(g, n, "height", o, "height");
                    return a && b ? null : "Inserted. Some OSM Lit inputs were already connected and were left untouched.";
                }
            },
            new OSMPreset
            {
                Id = "nh.combiner", Title = "Normal + Height Combiner (bake setup)",
                Help = "Inserts a Normal Map, a Height Map and a 'Normal + Height Combiner' wired together. Assign the textures, then use Bake Normal + Height….",
                Build = (g, p) =>
                {
                    var nm = g.AddNode(OSMNodeIds.NormalMap, p);
                    var hm = g.AddNode(OSMNodeIds.HeightMap, p + new Vector2(0, 260));
                    var cb = g.AddNode(OSMNodeIds.NormalHeightPacker, p + new Vector2(360, 100));
                    g.Connect(nm.id, "normal", cb.id, "normal");
                    g.Connect(hm.id, "height", cb.id, "height");
                    return null;
                }
            }
        };

        public static OSMPreset Find(string id)
        {
            foreach (var p in All) if (p.Id == id) return p;
            return null;
        }

        static bool ConnectFree(OSMGraphAsset g, OSMNodeData from, string fromPort, OSMNodeData to, string toPort)
        {
            if (from == null || to == null || g.GetConnectionInto(to.id, toPort) != null) return false;
            return g.Connect(from.id, fromPort, to.id, toPort);
        }
    }
}
