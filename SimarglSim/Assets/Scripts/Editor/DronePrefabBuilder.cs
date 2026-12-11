using System.IO;
using UnityEditor;
using UnityEngine;

namespace Simargl.Editor
{
    public static class DronePrefabBuilder
    {
        private const string PrefabFolder = "Assets/Prefabs";
        private const float ShahedLengthMeters = 3.5f;

        [MenuItem("SIMARGL/Build Shahed Prefab From Selected Model")]
        private static void Build()
        {
            var model = Selection.activeObject as GameObject;

            if (model == null || !AssetDatabase.Contains(model))
            {
                Debug.LogError("Select the drone model asset in the Project window.");
                return;
            }

            var root = new GameObject("Shahed136");
            var visual = (GameObject)PrefabUtility.InstantiatePrefab(model, root.transform);

            FitToLength(visual.transform, ShahedLengthMeters);
            Center(visual.transform);

            Directory.CreateDirectory(PrefabFolder);
            PrefabUtility.SaveAsPrefabAsset(root, $"{PrefabFolder}/Shahed136.prefab");
            Object.DestroyImmediate(root);
            AssetDatabase.Refresh();
        }

        private static void FitToLength(Transform visual, float length)
        {
            var size = CalculateBounds(visual).size;
            visual.localScale *= length / Mathf.Max(size.x, size.y, size.z);
        }

        private static void Center(Transform visual)
        {
            visual.position -= CalculateBounds(visual).center;
        }

        private static Bounds CalculateBounds(Transform visual)
        {
            var renderers = visual.GetComponentsInChildren<Renderer>();
            var bounds = renderers[0].bounds;

            foreach (var renderer in renderers)
            {
                bounds.Encapsulate(renderer.bounds);
            }

            return bounds;
        }
    }
}
