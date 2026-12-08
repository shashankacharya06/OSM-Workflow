using UnityEditor;

namespace OSMWorkflow
{
    /// <summary>
    /// Tracks a graph asset by GUID. A direct object reference can go stale when Unity reloads the asset
    /// (renaming or moving it, especially right after creation), so windows re-resolve it from the GUID.
    /// </summary>
    internal static class OSMGraphRef
    {
        public static string GuidOf(UnityEngine.Object o)
        {
            if (o == null) return "";
            string path = AssetDatabase.GetAssetPath(o);
            return string.IsNullOrEmpty(path) ? "" : AssetDatabase.AssetPathToGUID(path);
        }

        public static OSMGraphAsset Resolve(string guid)
        {
            if (string.IsNullOrEmpty(guid)) return null;
            string path = AssetDatabase.GUIDToAssetPath(guid);
            return string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<OSMGraphAsset>(path);
        }
    }
}
