using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace GhostTag.EditorTools
{
    /// <summary>
    /// Dresses platforms with Kenney (CC0) props: Nature Kit boulders on rock islands, Platformer Kit crates/barrels on
    /// wooden rafts, a flag on each summit (the safe zones). Small and kept to platform rims so they don't block jumps.
    /// </summary>
    public static class KenneyDecor
    {
        public const string Root = "Assets/Art/ThirdParty/Kenney";

        public static GameObject Find(string fileName)
        {
            var guid = AssetDatabase.FindAssets(fileName + " t:Model", new[] { Root })
                .FirstOrDefault(g => System.IO.Path.GetFileNameWithoutExtension(AssetDatabase.GUIDToAssetPath(g)) == fileName);
            return guid == null ? null : AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
        }

        public static GameObject Put(string model, Transform parent, Vector3 localPos, float yaw, float scale, bool solid = false)
        {
            var src = Find(model);
            if (src == null) { Debug.LogWarning("[GT] Kenney model missing: " + model); return null; }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(src, parent);
            go.transform.localPosition = localPos; go.transform.localRotation = Quaternion.Euler(0, yaw, 0);
            go.transform.localScale = Vector3.one * scale;
            foreach (var r in go.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = ShadowCastingMode.On;
            if (solid)
            {
                var mf = go.GetComponentInChildren<MeshFilter>();
                if (mf != null) { var c = mf.gameObject.AddComponent<BoxCollider>(); }
            }
            return go;
        }
    }
}
