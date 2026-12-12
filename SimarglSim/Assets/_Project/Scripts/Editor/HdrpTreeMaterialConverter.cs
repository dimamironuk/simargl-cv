#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Rendering.HighDefinition;
using UnityEngine;

namespace Simargl.EditorTools
{

    public static class HdrpTreeMaterialConverter
    {
        static readonly string[] Folders =
            { "Assets/ALP_Assets", "Assets/Realistic Tree" };

        static readonly string[] MainTexProps = { "_BaseColorMap", "_MainTex", "_BaseMap", "_Diffuse", "_Albedo", "_AlbedoMap" };
        static readonly string[] NormalProps  = { "_NormalMap", "_BumpMap", "_Normal" };

        [MenuItem("Simargl/Convert Tree Materials to HDRP")]
        public static void Convert()
        {
            var lit = Shader.Find("HDRP/Lit");
            if (lit == null) { Debug.LogError("HDRP/Lit не знайдено — перевір, що HDRP встановлено."); return; }

            var guids = AssetDatabase.FindAssets("t:Material", Folders.Where(AssetDatabase.IsValidFolder).ToArray());
            int done = 0;
            try
            {
                AssetDatabase.StartAssetEditing();
                foreach (var guid in guids)
                {
                    var path = AssetDatabase.GUIDToAssetPath(guid);
                    var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                    if (mat == null || mat.shader == lit) continue;
                    ConvertMaterial(mat, lit);
                    EditorUtility.SetDirty(mat);
                    done++;
                }
            }
            finally { AssetDatabase.StopAssetEditing(); }
            AssetDatabase.SaveAssets();
            Debug.Log($"[Simargl] Конвертовано матеріалів: {done} з {guids.Length}");
        }

        static void ConvertMaterial(Material mat, Shader lit)
        {
            string shaderName = mat.shader != null ? mat.shader.name : "";
            Texture albedo = FindTex(mat, MainTexProps) ?? FirstTexture(mat);
            Texture normal = FindTex(mat, NormalProps);
            Color color = mat.HasProperty("_Color") ? mat.GetColor("_Color")
                        : mat.HasProperty("_BaseColor") ? mat.GetColor("_BaseColor") : Color.white;
            Vector2 tiling = albedo != null && mat.HasProperty("_MainTex") ? mat.GetTextureScale("_MainTex") : Vector2.one;

            bool foliage = shaderName.Contains("Cutout") || shaderName.Contains("Billboard")
                        || shaderName.Contains("Leaf") || shaderName.Contains("Transluc")
                        || mat.name.ToLower().Contains("leaf") || mat.name.ToLower().Contains("leav")
                        || mat.name.ToLower().Contains("billboard");

            mat.shader = lit;
            mat.SetColor("_BaseColor", color);
            if (albedo != null) { mat.SetTexture("_BaseColorMap", albedo); mat.SetTextureScale("_BaseColorMap", tiling); }
            if (normal != null) { mat.SetTexture("_NormalMap", normal); mat.EnableKeyword("_NORMALMAP"); }
            mat.SetFloat("_Smoothness", 0.1f);
            mat.SetFloat("_Metallic", 0f);

            if (foliage)
            {
                mat.SetFloat("_AlphaCutoffEnable", 1f);
                mat.SetFloat("_AlphaCutoff", 0.4f);
                mat.SetFloat("_DoubleSidedEnable", 1f);
                mat.SetFloat("_DoubleSidedNormalMode", 1f);
                mat.SetFloat("_CullMode", 0f);
                mat.SetFloat("_CullModeForward", 0f);
                mat.SetFloat("_Smoothness", 0.05f);
                mat.SetFloat("_MaterialID", 1f);
            }
            HDShaderUtils.ResetMaterialKeywords(mat);
            if (foliage) mat.renderQueue = 2450;
        }

        static Texture FindTex(Material m, IEnumerable<string> props)
        {
            foreach (var p in props)
                if (m.HasProperty(p)) { var t = m.GetTexture(p); if (t != null) return t; }
            return null;
        }

        static Texture FirstTexture(Material m)
        {
            var so = new SerializedObject(m);
            var envs = so.FindProperty("m_SavedProperties.m_TexEnvs");
            for (int i = 0; i < envs.arraySize; i++)
            {
                var tex = envs.GetArrayElementAtIndex(i).FindPropertyRelative("second.m_Texture").objectReferenceValue as Texture;
                var name = envs.GetArrayElementAtIndex(i).FindPropertyRelative("first").stringValue;
                if (tex != null && !name.ToLower().Contains("bump") && !name.ToLower().Contains("normal")) return tex;
            }
            return null;
        }
    }
}
#endif
