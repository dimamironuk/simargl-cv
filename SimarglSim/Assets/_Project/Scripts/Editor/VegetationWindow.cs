using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using Simargl.World;

namespace Simargl.Editor
{
    public static class VegetationWindow
    {
        private const string Folder = SimarglSceneAutoFixEditor.GeneratedFolder;
        private const string Leaf = "Assets/Plugins/Realistic Tree/Source/Materials/HDRP/Falling Leaves/Chestnut_Single.png";
        public static void Generate(ForestTerrainGenerator world)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Зупиніть Play Mode.");
            var lit = Shader.Find("HDRP/Lit");
            var source = AssetDatabase.LoadAssetAtPath<Texture2D>(Leaf);
            if (!lit || !source) throw new InvalidOperationException("Бракує HDRP/Lit або " + Leaf);
            if ((world.grassPrefab && !InFolder(world.grassPrefab)) || (world.grassTexture && !InFolder(world.grassTexture)))
                throw new InvalidOperationException("Збережено власну траву. Генерацію скасовано.");
            SimarglSceneAutoFixEditor.EnsureGeneratedFolder();
            Undo.RecordObject(world, "Vegetation");
            SimarglSceneAutoFixEditor.SetupGrassPrototype(world, lit, true);
            foreach (var path in new[] { "SIMARGL_GrassMesh.asset", "SIMARGL_GrassAlpha.asset", "SIMARGL_Grass_HDRP.mat" })
                AssetDatabase.SaveAssetIfDirty(AssetDatabase.LoadMainAssetAtPath(Folder + "/" + path));
            var leaves = Cutout(source, false);
            var flowers = Cutout(source, true);
            var seen = new HashSet<Material>();
            foreach (var item in world.species)
            {
                if (item == null || !item.prefab) continue;
                foreach (var renderer in item.prefab.GetComponentsInChildren<MeshRenderer>(true))
                foreach (var material in renderer.sharedMaterials)
                {
                    if (!material || !seen.Add(material) || material.shader != lit) continue;
                    if (!AssetDatabase.GetAssetPath(material).Contains("/HDRP/Leaves/Chestnut/")) continue;
                    if (material.mainTexture && material.mainTexture != leaves && material.mainTexture != flowers) continue;
                    var bloom = material.name == "Chestnut_Flower";
                    Undo.RecordObject(material, "Chestnut cutout");
                    material.SetTexture("_BaseColorMap", bloom ? flowers : leaves);
                    material.SetColor("_BaseColor", bloom ? Color.white :
                        material.name.Contains("Big") ? new Color(.58f,.79f,.48f) : new Color(.75f,.93f,.65f));
                    material.SetFloat("_DoubleSidedEnable", 1);
                    material.SetFloat("_DoubleSidedNormalMode", 1);
                    material.SetFloat("_AlphaCutoffEnable", 1);
                    material.SetFloat("_AlphaCutoff", .32f);
                    material.SetFloat("_AlphaCutoffShadow", .32f);
                    material.enableInstancing = true;
                    HDMaterial.ValidateMaterial(material);
                    EditorUtility.SetDirty(material);
                    AssetDatabase.SaveAssetIfDirty(material);
                }
            }
            EditorUtility.SetDirty(world);
            EditorSceneManager.MarkSceneDirty(world.gameObject.scene);
        }

        private static bool InFolder(UnityEngine.Object asset) =>
            AssetDatabase.GetAssetPath(asset) == "Assets/_Project/Prefabs/Environment/SIMARGL_GrassPrototype.prefab" ||
            AssetDatabase.GetAssetPath(asset).StartsWith(Folder + "/", StringComparison.OrdinalIgnoreCase);

        private static Texture2D Cutout(Texture2D source, bool bloom)
        {
            const int size = 512;
            string name = bloom ? "ChestnutBloom" : "ChestnutLeaf";
            string path = Folder + "/" + name + ".asset";
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (!texture)
            {
                texture = new Texture2D(size, size, TextureFormat.RGBA32, true) { name = name };
                AssetDatabase.CreateAsset(texture, path);
            }
            var pixels = new Color32[size * size];
            if (bloom)
            {
                var random = new System.Random(59);
                for (int i = 0; i < 230; i++)
                {
                    float v = (float)random.NextDouble();
                    int cx = size/2 + (int)((random.NextDouble()-.5) * (155 - 130*v));
                    int cy = 45 + (int)(420*v);
                    int r = random.Next(5, 14);
                    for (int y = -r; y <= r; y++)
                        for (int x = -r; x <= r; x++)
                            if (x*x+y*y <= r*r)
                                pixels[(cy+y)*size+cx+x] = new Color32(244, (byte)(205+30*y/r), 162, 255);
                }
            }
            else
            {

                var old = RenderTexture.active;
                var rt = RenderTexture.GetTemporary(size, size, 0, RenderTextureFormat.ARGB32);
                var read = new Texture2D(size, size, TextureFormat.RGBA32, false);
                try
                {
                    Graphics.Blit(source, rt);
                    RenderTexture.active = rt;
                    read.ReadPixels(new Rect(0,0,size,size),0,0);
                    read.Apply();
                    for (int i = -2; i <= 2; i++)
                    {
                        float angle = i * .56f;
                        float sin = Mathf.Sin(angle), cos = Mathf.Cos(angle);
                        float length = .79f - Mathf.Abs(i) * .14f;
                        for (int y = 0; y < size; y++)
                        for (int x = 0; x < size; x++)
                        {
                            float dx = x/(float)size - .5f, dy = y/(float)size - .15f;
                            float u = (cos*dx - sin*dy) / length + .5f;
                            float v = (sin*dx + cos*dy) / length;
                            if (u < .31f || u > .73f || v < 0 || v > 1) continue;
                            Color32 c = read.GetPixelBilinear(u, .20f + .75f*v);
                            int n = y*size+x;
                            if (c.a > pixels[n].a) pixels[n] = c;
                        }
                    }
                }
                finally
                {
                    RenderTexture.active = old;
                    RenderTexture.ReleaseTemporary(rt);
                    UnityEngine.Object.DestroyImmediate(read);
                }
            }
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.filterMode = FilterMode.Trilinear;
            texture.SetPixels32(pixels);
            texture.Apply();
            EditorUtility.SetDirty(texture);
            AssetDatabase.SaveAssetIfDirty(texture);
            return texture;
        }

        public static string Audit(ForestTerrainGenerator world)
        {
            int levels = 0, meshes = 0, issues = 0;
            var rows = new List<string> { "prefab,width_m,height_m,depth_m,minY_m,issues" };
            foreach (var item in world.species)
            {
                if (item == null || !item.prefab) { issues++; continue; }
                int before = issues;
                Bounds? bounds = null;
                var tree = item.prefab;
                foreach (var group in tree.GetComponentsInChildren<LODGroup>(true))
                {
                    float last = 1.01f;
                    foreach (var level in group.GetLODs())
                    {
                        levels++;
                        if (level.screenRelativeTransitionHeight >= last || level.renderers.Length == 0 ||
                            level.renderers.Any(r => !r)) issues++;
                        last = level.screenRelativeTransitionHeight;
                    }
                }
                foreach (var renderer in tree.GetComponentsInChildren<MeshRenderer>(true))
                {
                    var filter = renderer.GetComponent<MeshFilter>();
                    if (!filter || !filter.sharedMesh) continue;
                    meshes++;
                    var mesh = filter.sharedMesh;
                    if (!mesh.HasVertexAttribute(VertexAttribute.Normal) || !mesh.HasVertexAttribute(VertexAttribute.TexCoord0)) issues++;
                    foreach (var mat in renderer.sharedMaterials)
                    {
                        if (!mat || !mat.shader || !mat.shader.isSupported || !mat.mainTexture) { issues++; continue; }
                        if (AssetDatabase.GetAssetPath(mat).Contains("/Leaves/") &&
                            (!mat.IsKeywordEnabled("_ALPHATEST_ON") || !mat.IsKeywordEnabled("_DOUBLESIDED_ON"))) issues++;
                    }
                    var box = bounds ?? renderer.bounds;
                    box.Encapsulate(renderer.bounds);
                    bounds = box;
                }
                var b = bounds ?? new Bounds();
                if (b.size.y < 1 || b.size.y > 45 || Mathf.Abs(b.min.y) > 1) issues++;
                rows.Add(FormattableString.Invariant($"{tree.name},{b.size.x:F3},{b.size.y:F3},{b.size.z:F3},{b.min.y:F3},{issues-before}"));
            }
            var directory = System.IO.Path.GetFullPath(Application.dataPath + "/../../training/reports/vegetation");
            System.IO.Directory.CreateDirectory(directory);
            System.IO.File.WriteAllLines(System.IO.Path.Combine(directory, "sizes.csv"), rows);
            return $"Видів: {world.species.Count}, LOD: {levels}, мешів: {meshes}, зауважень: {issues}. Звіт: {directory}";
        }
    }
}
