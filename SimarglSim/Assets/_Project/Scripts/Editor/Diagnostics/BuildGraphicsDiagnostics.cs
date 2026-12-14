using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Simargl.Diagnostics
{
    public static class BuildGraphicsDiagnostics
    {
        private const string BillboardShader = "Nature/Terrain/BillboardTree";

        [MenuItem("Tools/Build Diagnostics/Include Terrain Billboard Shader")]
        private static void IncludeShader()
        {
            var shader = Shader.Find(BillboardShader);
            if (!shader)
            {
                Debug.LogError("[BuildDiagnostics] Shader not found: " + BillboardShader);
                return;
            }

            var assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset");
            if (assets == null || assets.Length == 0 || !assets[0])
            {
                Debug.LogError("[BuildDiagnostics] GraphicsSettings asset not found.");
                return;
            }

            var settings = new SerializedObject(assets[0]);
            var shaders = settings.FindProperty("m_AlwaysIncludedShaders");
            if (shaders == null || !shaders.isArray)
            {
                Debug.LogError("[BuildDiagnostics] Always Included Shaders property not found.");
                return;
            }

            for (int i = 0; i < shaders.arraySize; i++)
            {
                if (shaders.GetArrayElementAtIndex(i).objectReferenceValue == shader)
                {
                    Debug.Log("[BuildDiagnostics] Shader already included: " + BillboardShader);
                    return;
                }
            }

            Undo.RecordObject(assets[0], "Include Terrain Billboard Shader");
            int index = shaders.arraySize;
            shaders.InsertArrayElementAtIndex(index);
            shaders.GetArrayElementAtIndex(index).objectReferenceValue = shader;
            settings.ApplyModifiedProperties();
            EditorUtility.SetDirty(assets[0]);
            AssetDatabase.SaveAssets();
            Debug.Log("[BuildDiagnostics] Added shader: " + BillboardShader);
        }

        [MenuItem("Tools/Build Diagnostics/Scan Open Scenes For Missing Scripts")]
        private static void ScanMissingScripts()
        {
            int count = 0;
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (!scene.isLoaded) continue;
                foreach (var root in scene.GetRootGameObjects())
                {
                    foreach (var item in root.GetComponentsInChildren<Transform>(true))
                    {
                        int missing = GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(item.gameObject);
                        if (missing == 0) continue;
                        count += missing;
                        Debug.LogWarning("[BuildDiagnostics] Missing scripts: " + missing
                            + "; scene=" + scene.name + "; object=" + item.name, item.gameObject);
                    }
                }
            }
            Debug.Log("[BuildDiagnostics] Missing scripts in open scenes: " + count);
        }
    }
}
