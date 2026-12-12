#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Simargl.World;
using Simargl.Flight;

namespace Simargl.Editor
{
    public static class SimarglSceneAutoFixEditor
    {
        internal const string GeneratedFolder = "Assets/Generated/Simargl";
        private const string GroundLayerPath = GeneratedFolder + "/SIMARGL_Ground.terrainlayer";
        private const string GrassLayerPath = GeneratedFolder + "/SIMARGL_Grass.terrainlayer";
        private const string SnowLayerPath = GeneratedFolder + "/SIMARGL_Snow.terrainlayer";
        private const string GroundTexturePath = GeneratedFolder + "/SIMARGL_GroundAlbedo.asset";
        private const string GrassTerrainTexturePath = GeneratedFolder + "/SIMARGL_GrassAlbedo.asset";
        private const string SnowTexturePath = GeneratedFolder + "/SIMARGL_SnowAlbedo.asset";
        private const string GrassTexturePath = GeneratedFolder + "/SIMARGL_GrassAlpha.asset";
        private const string GrassMeshPath = GeneratedFolder + "/SIMARGL_GrassMesh.asset";
        private const string GrassMaterialPath = GeneratedFolder + "/SIMARGL_Grass_HDRP.mat";
        private const string GrassPrefabPath = GeneratedFolder + "/SIMARGL_GrassPrototype.prefab";

        private static readonly string[] MainTextureProperties =
        {
            "_BaseColorMap", "_MainTex", "_BaseMap", "_Diffuse", "_DiffuseMap", "_Albedo", "_AlbedoMap", "_ColorMap"
        };

        private static readonly string[] NormalTextureProperties =
        {
            "_NormalMap", "_BumpMap", "_Normal", "_NormalTex", "_DetailNormalMap"
        };

        private static readonly string[] TreeFolderCandidates =
        {
            "Assets/_Project/Prefabs/Environment/Trees",
            "Assets/Plugins/Realistic Tree",
            "Assets/Plugins/ALP_Assets/Poplar Tree FREE",
            "Assets/Realistic Tree",
            "Assets/ALP_Assets"
        };

        [MenuItem("SIMARGL/Validate Tree Species")]
        public static void ValidateTreeSpecies()
        {
            if (Application.isBatchMode)
            {
                var args = Environment.GetCommandLineArgs();
                int index = Array.IndexOf(args, "-treeScene");
                if (index >= 0 && index + 1 < args.Length)
                    EditorSceneManager.OpenScene(args[index + 1], OpenSceneMode.Single);
            }
            var generators = UnityEngine.Object.FindObjectsOfType<ForestTerrainGenerator>(true);
            if (generators.Length == 0)
            {
                if (Application.isBatchMode)
                    throw new InvalidOperationException("ForestTerrainGenerator missing");
                Debug.LogWarning("[SIMARGL] Генератор дерев у відкритих сценах не знайдено.");
            }
            foreach (var generator in generators)
                if (CountValidSpecies(generator) == 0 && Application.isBatchMode)
                    throw new InvalidOperationException("No valid tree species: " + generator.name);
        }

        [MenuItem("SIMARGL/Fix All Materials & Setup Scene", priority = 10)]
        public static void FixAllMaterialsAndSetupScene()
        {
            Shader hdrpLit = Shader.Find("HDRP/Lit");
            if (hdrpLit == null)
            {
                Debug.LogError("[SIMARGL] Shader HDRP/Lit не знайдено. Перевірте, що активним Render Pipeline Asset є HDRP і пакет HDRP встановлений.");
                return;
            }
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            var generators = scene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<ForestTerrainGenerator>(true)).ToArray();
            var generator = generators.FirstOrDefault(g => g.gameObject == Selection.activeGameObject);
            if (generator == null && generators.Length > 1)
            {
                Debug.LogError("[SIMARGL] Виберіть об'єкт з ForestTerrainGenerator в активній сцені.");
                return;
            }
            if (generator == null)
                generator = generators.FirstOrDefault();


            EnsureGeneratedFolder();
            int hdrpFlagsUpdated = EnableHdrpVolumetricFeatures();
            List<string> folders = GetExistingTreeFolders();
            int materialCount = ConvertTreeMaterialAssets(hdrpLit, folders);
            List<GameObject> validPrefabs = FindAndRepairTreePrefabs(folders, hdrpLit, out int repairedLods);
            if (generator == null)
            {
                GameObject worldObject = new GameObject("SIMARGL_World");
                Undo.RegisterCreatedObjectUndo(worldObject, "Create SIMARGL World Generator");
                generator = worldObject.AddComponent<ForestTerrainGenerator>();
            }

            Undo.RecordObject(generator, "Setup forest terrain");
            int addedSpecies = FillTreeSpecies(generator, validPrefabs);
            SetupTerrainLayers(generator);
            SetupGrassPrototype(generator, hdrpLit);
            SetGeneratorDefaults(generator);

            EnvironmentWeatherController environment = UnityEngine.Object.FindObjectOfType<EnvironmentWeatherController>(true);
            if (environment == null)
            {
                environment = generator.gameObject.GetComponent<EnvironmentWeatherController>();
                if (environment == null)
                {
                    environment = Undo.AddComponent<EnvironmentWeatherController>(generator.gameObject);
                }
            }

            SequenceRunner runner = UnityEngine.Object.FindObjectOfType<SequenceRunner>(true);
            if (runner == null)
                runner = Undo.AddComponent<SequenceRunner>(generator.gameObject);
            runner.terrain = generator;
            runner.environment = environment;
            if (runner.cam == null)
                runner.cam = Camera.main != null ? Camera.main : UnityEngine.Object.FindObjectOfType<Camera>(true);
            EditorUtility.SetDirty(runner);
            EditorUtility.SetDirty(environment);
            EditorUtility.SetDirty(generator);
            EditorSceneManager.MarkSceneDirty(generator.gameObject.scene);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Selection.activeGameObject = generator.gameObject;

            int validSpeciesAfterSetup = CountValidSpecies(generator);
            Debug.Log("[SIMARGL] Setup завершено. Папок дерев знайдено: " + folders.Count + ". HDRP volumetrics змінено: " + hdrpFlagsUpdated + ". Матеріалів оброблено: " + materialCount + ". Нових валідних префабів знайдено: " + validPrefabs.Count + ". Додано до Species: " + addedSpecies + ". Валідних записів Species після Setup: " + validSpeciesAfterSetup + ". LODGroup виправлено: " + repairedLods + ". Автоматичний SequenceRunner: " + runner.name + ". Генератор: " + generator.name + ".");
            if (validSpeciesAfterSetup == 0)
                Debug.LogWarning("[SIMARGL] Немає активних видів дерев. Перевірте діагностику Species. Записи збережено.", generator);
        }


        private static int EnableHdrpVolumetricFeatures()
        {
            string[] guids = AssetDatabase.FindAssets("t:HDRenderPipelineAsset");
            int changedCount = 0;
            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                UnityEngine.Object asset = AssetDatabase.LoadMainAssetAtPath(path);
                if (asset == null)
                    continue;

                SerializedObject serialized = new SerializedObject(asset);
                SerializedProperty iterator = serialized.GetIterator();
                bool enterChildren = true;
                bool changed = false;
                while (iterator.Next(enterChildren))
                {
                    enterChildren = true;
                    if (iterator.propertyType != SerializedPropertyType.Boolean)
                        continue;

                    string propertyName = iterator.name.ToLowerInvariant();
                    bool isVolumetrics = propertyName.Contains("supportvolumetrics");
                    bool isVolumetricClouds = propertyName.Contains("supportvolumetricclouds");
                    if (!isVolumetrics && !isVolumetricClouds)
                        continue;

                    if (!iterator.boolValue)
                    {
                        iterator.boolValue = true;
                        changed = true;
                        changedCount++;
                    }
                }

                if (changed)
                {
                    serialized.ApplyModifiedPropertiesWithoutUndo();
                    EditorUtility.SetDirty(asset);
                }
            }

            return changedCount;
        }

        internal static void EnsureGeneratedFolder()
        {
            if (!AssetDatabase.IsValidFolder("Assets/Generated"))
                AssetDatabase.CreateFolder("Assets", "Generated");
            if (!AssetDatabase.IsValidFolder(GeneratedFolder))
                AssetDatabase.CreateFolder("Assets/Generated", "Simargl");
        }

        private static List<string> GetExistingTreeFolders()
        {
            List<string> result = new List<string>();
            for (int i = 0; i < TreeFolderCandidates.Length; i++)
            {
                if (AssetDatabase.IsValidFolder(TreeFolderCandidates[i]) && !result.Contains(TreeFolderCandidates[i]))
                    result.Add(TreeFolderCandidates[i]);
            }
            return result;
        }

        private static int ConvertTreeMaterialAssets(Shader hdrpLit, List<string> folders)
        {
            if (folders.Count == 0)
            {
                Debug.LogWarning("[SIMARGL] Папки пакетів дерев не знайдені за вказаними шляхами. Перевірте Assets/Plugins/Realistic Tree та Assets/Plugins/ALP_Assets/Poplar Tree FREE.");
                return 0;
            }

            string[] materialGuids = AssetDatabase.FindAssets("t:Material", folders.ToArray());
            HashSet<Material> converted = new HashSet<Material>();
            int count = 0;
            AssetDatabase.StartAssetEditing();
            try
            {
                for (int i = 0; i < materialGuids.Length; i++)
                {
                    string path = AssetDatabase.GUIDToAssetPath(materialGuids[i]);
                    Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
                    if (material == null || converted.Contains(material))
                        continue;
                    converted.Add(material);
                    ConvertTreeMaterial(material, hdrpLit);
                    EditorUtility.SetDirty(material);
                    count++;
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }

            return count;
        }

        private static void ConvertTreeMaterial(Material material, Shader hdrpLit)
        {
            string shaderName = material.shader != null ? material.shader.name.ToLowerInvariant() : string.Empty;
            string materialName = material.name.ToLowerInvariant();
            Color baseColor = material.HasProperty("_BaseColor") ? material.GetColor("_BaseColor") : material.HasProperty("_Color") ? material.GetColor("_Color") : Color.white;
            Texture mainTexture = FindTexture(material, MainTextureProperties, false);
            Texture normalTexture = FindTexture(material, NormalTextureProperties, true);
            Texture maskTexture = FindMaskTexture(material);
            string sourceMainProperty = FindTextureProperty(material, mainTexture);
            Vector2 textureScale = Vector2.one;
            Vector2 textureOffset = Vector2.zero;
            if (!string.IsNullOrEmpty(sourceMainProperty))
            {
                textureScale = material.GetTextureScale(sourceMainProperty);
                textureOffset = material.GetTextureOffset(sourceMainProperty);
            }

            material.shader = hdrpLit;
            material.SetFloat("_SurfaceType", 0f);
            material.SetFloat("_MaterialID", 1f);
            material.SetColor("_BaseColor", baseColor);
            if (mainTexture != null)
            {
                material.SetTexture("_BaseColorMap", mainTexture);
                material.SetTextureScale("_BaseColorMap", textureScale);
                material.SetTextureOffset("_BaseColorMap", textureOffset);
            }
            if (normalTexture != null)
            {
                material.SetTexture("_NormalMap", normalTexture);
                material.SetFloat("_NormalScale", 1f);
                material.EnableKeyword("_NORMALMAP");
            }
            if (maskTexture != null)
                material.SetTexture("_MaskMap", maskTexture);

            material.SetFloat("_Metallic", 0f);
            material.SetFloat("_Smoothness", 0.05f);
            material.SetFloat("_AlphaCutoffEnable", 1f);
            material.SetFloat("_AlphaCutoff", 0.4f);
            material.SetFloat("_AlphaCutoffShadow", 0.4f);
            material.SetFloat("_DoubleSidedEnable", 1f);
            material.SetFloat("_DoubleSidedNormalMode", 1f);
            material.SetFloat("_CullMode", 0f);
            material.SetFloat("_CullModeForward", 0f);
            material.SetFloat("_UseShadowThreshold", 0f);
            material.DisableKeyword("_MATERIAL_FEATURE_SUBSURFACE_SCATTERING");
            material.DisableKeyword("_MATERIAL_FEATURE_TRANSMISSION");
            material.DisableKeyword("_MATERIAL_FEATURE_COAT");
            material.DisableKeyword("_MATERIAL_FEATURE_IRIDESCENCE");
            material.DisableKeyword("_MATERIAL_FEATURE_SPECULAR_COLOR");
            material.EnableKeyword("_ALPHATEST_ON");
            material.EnableKeyword("_DOUBLESIDED_ON");
            material.enableInstancing = true;
            material.renderQueue = (int)RenderQueue.AlphaTest;
            ResetHdrpKeywords(material);
            material.SetFloat("_MaterialID", 1f);
            material.SetFloat("_AlphaCutoffEnable", 1f);
            material.SetFloat("_AlphaCutoff", 0.4f);
            material.SetFloat("_AlphaCutoffShadow", 0.4f);
            material.SetFloat("_DoubleSidedEnable", 1f);
            material.EnableKeyword("_ALPHATEST_ON");
            material.EnableKeyword("_DOUBLESIDED_ON");
            material.DisableKeyword("_MATERIAL_FEATURE_SUBSURFACE_SCATTERING");
            material.renderQueue = (int)RenderQueue.AlphaTest;

            if (shaderName.Contains("foliage") || materialName.Contains("leaf") || materialName.Contains("leaves") || materialName.Contains("foliage") || materialName.Contains("billboard"))
                material.SetFloat("_Smoothness", 0.04f);

            EditorUtility.SetDirty(material);
        }

        private static void ResetHdrpKeywords(Material material)
        {
            Type utilityType = Type.GetType("UnityEditor.Rendering.HighDefinition.HDShaderUtils, Unity.RenderPipelines.HighDefinition.Editor");
            if (utilityType == null)
                return;
            MethodInfo method = utilityType.GetMethod("ResetMaterialKeywords", BindingFlags.Public | BindingFlags.Static);
            if (method == null)
                return;
            try
            {
                method.Invoke(null, new object[] { material });
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[SIMARGL] Не вдалося оновити HDRP keywords матеріалу " + material.name + ": " + exception.Message);
            }
        }

        private static Texture FindTexture(Material material, string[] candidates, bool normalOnly)
        {
            for (int i = 0; i < candidates.Length; i++)
            {
                if (material.HasProperty(candidates[i]))
                {
                    Texture texture = material.GetTexture(candidates[i]);
                    if (texture != null)
                        return texture;
                }
            }

            string[] properties = material.GetTexturePropertyNames();
            Texture fallback = null;
            for (int i = 0; i < properties.Length; i++)
            {
                Texture texture = material.GetTexture(properties[i]);
                if (texture == null)
                    continue;
                string propertyName = properties[i].ToLowerInvariant();
                string textureName = texture.name.ToLowerInvariant();
                bool normal = propertyName.Contains("normal") || propertyName.Contains("bump") || textureName.Contains("normal") || textureName.Contains("_nrm") || textureName.Contains("_nor");
                bool mask = propertyName.Contains("mask") || propertyName.Contains("rough") || propertyName.Contains("metal") || propertyName.Contains("occl") || propertyName.Contains("height") || textureName.Contains("mask") || textureName.Contains("rough") || textureName.Contains("_ao");
                if (normalOnly)
                {
                    if (normal)
                        return texture;
                }
                else if (!normal && !mask)
                {
                    if (propertyName.Contains("base") || propertyName.Contains("diffuse") || propertyName.Contains("albedo") || propertyName.Contains("main") || propertyName.Contains("color"))
                        return texture;
                    if (fallback == null)
                        fallback = texture;
                }
            }
            return normalOnly ? null : fallback;
        }

        private static Texture FindMaskTexture(Material material)
        {
            string[] properties = material.GetTexturePropertyNames();
            for (int i = 0; i < properties.Length; i++)
            {
                string property = properties[i].ToLowerInvariant();
                if (property.Contains("mask"))
                {
                    Texture texture = material.GetTexture(properties[i]);
                    if (texture != null)
                        return texture;
                }
            }
            return null;
        }

        private static string FindTextureProperty(Material material, Texture texture)
        {
            if (texture == null)
                return string.Empty;
            string[] properties = material.GetTexturePropertyNames();
            for (int i = 0; i < properties.Length; i++)
            {
                if (material.GetTexture(properties[i]) == texture)
                    return properties[i];
            }
            return string.Empty;
        }

        private static List<GameObject> FindAndRepairTreePrefabs(List<string> folders, Shader hdrpLit, out int repairedLods)
        {
            repairedLods = 0;
            List<GameObject> result = new List<GameObject>();
            if (folders.Count == 0)
                return result;

            string[] prefabGuids = AssetDatabase.FindAssets("t:Prefab", folders.ToArray());
            HashSet<string> seenPaths = new HashSet<string>();
            for (int i = 0; i < prefabGuids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(prefabGuids[i]);
                if (string.IsNullOrEmpty(path) || !seenPaths.Add(path))
                    continue;
                if (!path.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase))
                    continue;

                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab == null)
                    continue;

                GameObject root = null;
                bool changed = false;
                try
                {
                    root = PrefabUtility.LoadPrefabContents(path);
                    if (root == null)
                        continue;

                    LODGroup[] groups = root.GetComponentsInChildren<LODGroup>(true);
                    for (int groupIndex = 0; groupIndex < groups.Length; groupIndex++)
                    {
                        if (RepairLodGroup(groups[groupIndex]))
                        {
                            changed = true;
                            repairedLods++;
                        }
                    }

                    Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
                    for (int rendererIndex = 0; rendererIndex < renderers.Length; rendererIndex++)
                    {
                        Renderer renderer = renderers[rendererIndex];
                        if (renderer == null)
                            continue;
                        Material[] materials = renderer.sharedMaterials;
                        for (int materialIndex = 0; materialIndex < materials.Length; materialIndex++)
                        {
                            Material material = materials[materialIndex];
                            if (material == null)
                                continue;
                            ConvertTreeMaterial(material, hdrpLit);
                            EditorUtility.SetDirty(material);
                        }
                    }

                    if (ForestTerrainGenerator.IsValidTerrainTree(root) && IsLikelyTreePrefab(prefab, path, root))
                    {
                        result.Add(prefab);
                        if (changed)
                            PrefabUtility.SaveAsPrefabAsset(root, path);
                    }
                }
                catch (Exception exception)
                {
                    Debug.LogWarning("[SIMARGL] Префаб пропущено: " + path + ". Причина: " + exception.Message);
                }
                finally
                {
                    if (root != null)
                        PrefabUtility.UnloadPrefabContents(root);
                }
            }

            return result;
        }

        private static bool IsLikelyTreePrefab(GameObject prefab, string path, GameObject root)
        {
            string name = prefab.name.ToLowerInvariant();
            string lowerPath = path.ToLowerInvariant();
            string[] excluded = { "leaf", "leaves", "branch", "twig", "billboard", "bark", "stump", "log", "root", "foliage_card" };
            for (int i = 0; i < excluded.Length; i++)
            {
                if (name.Contains(excluded[i]))
                    return false;
            }

            string[] treeTerms = { "tree", "poplar", "birch", "oak", "pine", "spruce", "fir", "maple", "willow", "elm", "alder", "aspen", "cypress", "larch", "cedar", "beech", "ash", "juniper", "acacia" };
            bool namedAsTree = false;
            for (int i = 0; i < treeTerms.Length; i++)
            {
                if (name.Contains(treeTerms[i]))
                {
                    namedAsTree = true;
                    break;
                }
            }

            bool hasLod = root.GetComponentInChildren<LODGroup>(true) != null;
            int meshCount = ForestTerrainGenerator.CountValidTreeRenderers(root);
            return hasLod || namedAsTree || meshCount >= 2 || lowerPath.Contains("poplar tree");
        }

        private static bool RepairLodGroup(LODGroup group)
        {
            if (group == null)
                return false;

            LOD[] existingLods = group.GetLODs();
            List<LOD> validLods = new List<LOD>();
            bool changed = existingLods == null || existingLods.Length == 0;

            if (existingLods != null)
            {
                for (int i = 0; i < existingLods.Length; i++)
                {
                    Renderer[] source = existingLods[i].renderers ?? new Renderer[0];
                    List<Renderer> validRenderers = new List<Renderer>();
                    for (int r = 0; r < source.Length; r++)
                    {
                        Renderer renderer = source[r];
                        if (IsValidMeshRenderer(renderer))
                            validRenderers.Add(renderer);
                    }

                    if (validRenderers.Count == 0)
                    {
                        changed = true;
                        continue;
                    }

                    Renderer[] renderers = validRenderers.ToArray();
                    if (renderers.Length != source.Length)
                        changed = true;

                    LOD lod = existingLods[i];
                    lod.renderers = renderers;
                    validLods.Add(lod);
                }
            }

            if (validLods.Count == 0)
            {
                MeshRenderer[] allRenderers = group.GetComponentsInChildren<MeshRenderer>(true);
                MeshRenderer bestRenderer = null;
                int bestVertexCount = -1;
                for (int i = 0; i < allRenderers.Length; i++)
                {
                    MeshRenderer renderer = allRenderers[i];
                    MeshFilter filter = renderer != null ? renderer.GetComponent<MeshFilter>() : null;
                    if (filter == null || filter.sharedMesh == null || filter.sharedMesh.vertexCount < 3)
                        continue;

                    string lowerName = renderer.name.ToLowerInvariant();
                    if (lowerName.Contains("lod0") || lowerName.Contains("lod_0") || lowerName.Contains("lod 0"))
                    {
                        bestRenderer = renderer;
                        break;
                    }

                    if (filter.sharedMesh.vertexCount > bestVertexCount)
                    {
                        bestVertexCount = filter.sharedMesh.vertexCount;
                        bestRenderer = renderer;
                    }
                }

                if (bestRenderer != null)
                {
                    validLods.Add(new LOD(0.003f, new Renderer[] { bestRenderer }));
                    changed = true;
                }
            }

            if (validLods.Count == 0)
                return false;
            if (changed)
            {
                group.SetLODs(validLods.ToArray());
                group.RecalculateBounds();
                EditorUtility.SetDirty(group);
            }

            return changed;
        }

        private static bool IsValidMeshRenderer(Renderer renderer)
        {
            if (renderer == null)
                return false;
            MeshRenderer meshRenderer = renderer as MeshRenderer;
            if (meshRenderer != null)
            {
                MeshFilter filter = meshRenderer.GetComponent<MeshFilter>();
                return filter != null && filter.sharedMesh != null && filter.sharedMesh.vertexCount >= 3;
            }
            SkinnedMeshRenderer skinned = renderer as SkinnedMeshRenderer;
            return skinned != null && skinned.sharedMesh != null && skinned.sharedMesh.vertexCount >= 3;
        }

        private static int FillTreeSpecies(ForestTerrainGenerator generator, List<GameObject> prefabs)
        {
            SerializedObject serialized = new SerializedObject(generator);
            SerializedProperty speciesProperty = serialized.FindProperty("species");
            if (speciesProperty == null || !speciesProperty.isArray)
                return 0;

            HashSet<UnityEngine.Object> existing = new HashSet<UnityEngine.Object>();
            for (int i = speciesProperty.arraySize - 1; i >= 0; i--)
            {
                SerializedProperty element = speciesProperty.GetArrayElementAtIndex(i);
                SerializedProperty prefabProperty = element.FindPropertyRelative("prefab");
                GameObject prefab = prefabProperty != null ? prefabProperty.objectReferenceValue as GameObject : null;
                // Keep unresolved references and user-defined weights, including disabled entries.
                if (prefab != null)
                    existing.Add(prefab);
            }

            int added = 0;
            for (int i = 0; i < prefabs.Count; i++)
            {
                GameObject prefab = prefabs[i];
                if (prefab == null || existing.Contains(prefab) || !ForestTerrainGenerator.IsValidTerrainTree(prefab))
                    continue;

                int index = speciesProperty.arraySize;
                speciesProperty.InsertArrayElementAtIndex(index);
                SerializedProperty element = speciesProperty.GetArrayElementAtIndex(index);
                SerializedProperty prefabProperty = element.FindPropertyRelative("prefab");
                if (prefabProperty != null)
                    prefabProperty.objectReferenceValue = prefab;
                element.FindPropertyRelative("weight").floatValue = 1f;
                element.FindPropertyRelative("minScale").floatValue = 0.9f;
                element.FindPropertyRelative("maxScale").floatValue = 1.55f;
                existing.Add(prefab);
                added++;
            }

            serialized.ApplyModifiedProperties();
            EditorUtility.SetDirty(generator);
            return added;
        }

        private static int CountValidSpecies(ForestTerrainGenerator generator)
        {
            if (generator == null || generator.species == null)
                return 0;

            int count = 0, assigned = 0, disabled = 0;
            for (int i = 0; i < generator.species.Count; i++)
            {
                var item = generator.species[i];
                if (item?.prefab == null)
                {
                    Debug.LogWarning($"[SIMARGL] Species[{i}] відсутнє посилання на префаб.", generator);
                    continue;
                }
                assigned++;
                if (!ForestTerrainGenerator.IsValidTerrainTree(item.prefab))
                {
                    string path = AssetDatabase.GetAssetPath(item.prefab);
                    int filters = item.prefab.GetComponentsInChildren<MeshFilter>(true).Length;
                    Debug.LogWarning($"[SIMARGL] Species[{i}] {path} не має придатного меша. MeshFilter: {filters}.", item.prefab);
                    continue;
                }
                if (item.weight > 0f) count++;
                else disabled++;
            }
            Debug.Log($"[SIMARGL] {generator.gameObject.scene.name}/{generator.name} Species: {generator.species.Count}, призначено: {assigned}, активні: {count}, вимкнено вагою: {disabled}.", generator);
            return count;
        }

        private static void SetupTerrainLayers(ForestTerrainGenerator generator)
        {
            Texture2D ground = FindProjectTexture(new[] { "ground", "soil", "dirt", "terrain" });
            Texture2D grass = FindProjectTexture(new[] { "grass", "meadow", "field" });
            Texture2D snow = FindProjectTexture(new[] { "snow", "ice" });

            ground = GetOrCreateTerrainTexture(ground, GroundTexturePath, 0);
            grass = GetOrCreateTerrainTexture(grass, GrassTerrainTexturePath, 1);
            snow = GetOrCreateTerrainTexture(snow, SnowTexturePath, 2);

            if (generator.layers == null || generator.layers.Length < 3)
                Array.Resize(ref generator.layers, 3);

            generator.layers[0] = ConfigureTerrainLayer(generator.layers[0], GroundLayerPath, ground);
            generator.layers[1] = ConfigureTerrainLayer(generator.layers[1], GrassLayerPath, grass);
            generator.layers[2] = ConfigureTerrainLayer(generator.layers[2], SnowLayerPath, snow);
            generator.autoTuneLayerTiling = true;
            generator.createProceduralFallback = true;
        }

        private static Texture2D GetOrCreateTerrainTexture(Texture2D source, string path, int index)
        {
            if (source != null)
                return source;
            Texture2D existing = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (existing != null)
                return existing;
            Texture2D generated = CreateProceduralTerrainTexture(index);
            AssetDatabase.CreateAsset(generated, path);
            return generated;
        }

        private static Texture2D CreateProceduralTerrainTexture(int index)
        {
            const int resolution = 256;
            Texture2D texture = new Texture2D(resolution, resolution, TextureFormat.RGBA32, true, false);
            texture.name = index == 0 ? "SIMARGL_GroundAlbedo" : index == 1 ? "SIMARGL_GrassAlbedo" : "SIMARGL_SnowAlbedo";
            texture.wrapMode = TextureWrapMode.Repeat;
            texture.filterMode = FilterMode.Bilinear;
            texture.anisoLevel = 8;
            Color baseColor = index == 0 ? new Color(0.24f, 0.19f, 0.14f, 1f) : index == 1 ? new Color(0.16f, 0.31f, 0.09f, 1f) : new Color(0.69f, 0.76f, 0.84f, 1f);
            Color accentColor = index == 0 ? new Color(0.46f, 0.35f, 0.23f, 1f) : index == 1 ? new Color(0.38f, 0.56f, 0.19f, 1f) : new Color(0.95f, 0.97f, 0.99f, 1f);
            Color[] pixels = new Color[resolution * resolution];
            for (int y = 0; y < resolution; y++)
            {
                for (int x = 0; x < resolution; x++)
                {
                    float broad = Mathf.PerlinNoise(x * 0.025f + index * 31f, y * 0.025f + index * 53f);
                    float detail = Mathf.PerlinNoise(x * 0.13f + 71f + index * 17f, y * 0.13f + 19f + index * 43f);
                    float grain = (Mathf.PerlinNoise(x * 0.39f + 5f, y * 0.39f + 83f) - 0.5f) * 0.075f;
                    Color color = Color.Lerp(baseColor, accentColor, Mathf.Clamp01(broad * 0.7f + detail * 0.3f));
                    color *= 1f + grain;
                    pixels[y * resolution + x] = color;
                }
            }
            texture.SetPixels(pixels);
            texture.Apply(true, false);
            return texture;
        }

        private static TerrainLayer ConfigureTerrainLayer(TerrainLayer existing, string path, Texture2D texture)
        {
            if (existing != null && AssetDatabase.GetAssetPath(existing) != path)
                return existing;
            TerrainLayer layer = existing;
            if (layer == null)
                layer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(path);
            if (layer == null)
            {
                layer = new TerrainLayer();
                layer.name = System.IO.Path.GetFileNameWithoutExtension(path);
                AssetDatabase.CreateAsset(layer, path);
            }
            if (layer.diffuseTexture == null && texture != null)
                layer.diffuseTexture = texture;
            layer.name = path == SnowLayerPath ? "Layer_Snow" : System.IO.Path.GetFileNameWithoutExtension(path);
            layer.tileSize = new Vector2(25f, 25f);
            layer.metallic = 0f;
            layer.smoothness = 0.05f;
            EditorUtility.SetDirty(layer);
            return layer;
        }

        private static Texture2D FindProjectTexture(string[] terms)
        {
            string[] guids = AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets" });
            List<Tuple<int, Texture2D>> candidates = new List<Tuple<int, Texture2D>>();
            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                Texture2D texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                if (texture == null)
                    continue;
                string name = texture.name.ToLowerInvariant();
                string lowerPath = path.ToLowerInvariant();
                for (int t = 0; t < terms.Length; t++)
                {
                    if (!name.Contains(terms[t]))
                        continue;
                    if (name.Contains("normal") || name.Contains("_nrm") || name.Contains("_n") || name.Contains("mask") || name.Contains("rough") || name.Contains("ao"))
                        continue;
                    int score = 10;
                    if (lowerPath.Contains("terrain") || lowerPath.Contains("ground")) score += 12;
                    if (lowerPath.Contains("texture") || lowerPath.Contains("surface")) score += 5;
                    if (lowerPath.Contains("realistic tree") || lowerPath.Contains("poplar")) score -= 25;
                    if (name.Contains("albedo") || name.Contains("diffuse") || name.Contains("basecolor")) score += 8;
                    candidates.Add(Tuple.Create(score, texture));
                }
            }
            if (candidates.Count == 0)
                return null;
            candidates.Sort((a, b) => b.Item1.CompareTo(a.Item1));
            return candidates[0].Item2;
        }

        internal static void SetupGrassPrototype(ForestTerrainGenerator generator, Shader hdrpLit, bool rebuild = false)
        {
            Texture2D texture = generator.grassTexture;
            if (texture == null || rebuild)
            {
                texture = AssetDatabase.LoadAssetAtPath<Texture2D>(GrassTexturePath);
                if (texture == null)
                {
                    texture = CreateGrassTexture();
                    AssetDatabase.CreateAsset(texture, GrassTexturePath);
                }
                else if (rebuild)
                    ReplaceGeneratedAsset(CreateGrassTexture(), texture);
            }

            Mesh mesh = AssetDatabase.LoadAssetAtPath<Mesh>(GrassMeshPath);
            if (mesh == null)
            {
                mesh = CreateGrassMesh();
                AssetDatabase.CreateAsset(mesh, GrassMeshPath);
            }
            else if (rebuild)
                ReplaceGeneratedAsset(CreateGrassMesh(), mesh);

            Material material = AssetDatabase.LoadAssetAtPath<Material>(GrassMaterialPath);
            if (material == null)
            {
                material = new Material(hdrpLit);
                material.name = "SIMARGL_Grass_HDRP";
                AssetDatabase.CreateAsset(material, GrassMaterialPath);
            }
            material.shader = hdrpLit;
            material.SetTexture("_BaseColorMap", texture);
            material.SetColor("_BaseColor", Color.white);
            material.SetFloat("_SurfaceType", 0f);
            material.SetFloat("_MaterialID", 1f);
            material.SetFloat("_Metallic", 0f);
            material.SetFloat("_Smoothness", 0.05f);
            material.SetFloat("_AlphaCutoffEnable", 1f);
            material.SetFloat("_AlphaCutoff", 0.22f);
            material.SetFloat("_AlphaCutoffShadow", 0.22f);
            material.SetFloat("_DoubleSidedEnable", 1f);
            material.SetFloat("_DoubleSidedNormalMode", 1f);
            material.SetFloat("_CullMode", 0f);
            material.SetFloat("_CullModeForward", 0f);
            material.EnableKeyword("_ALPHATEST_ON");
            material.EnableKeyword("_DOUBLESIDED_ON");
            material.enableInstancing = true;
            material.renderQueue = (int)RenderQueue.AlphaTest;
            ResetHdrpKeywords(material);
            material.SetFloat("_AlphaCutoffEnable", 1f);
            material.SetFloat("_AlphaCutoff", 0.22f);
            material.SetFloat("_DoubleSidedEnable", 1f);
            material.EnableKeyword("_ALPHATEST_ON");
            material.EnableKeyword("_DOUBLESIDED_ON");
            EditorUtility.SetDirty(material);

            GameObject temporary = new GameObject("SIMARGL_GrassPrototype");
            MeshFilter filter = temporary.AddComponent<MeshFilter>();
            filter.sharedMesh = mesh;
            MeshRenderer renderer = temporary.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = true;
            GameObject prefab;
            try { prefab = PrefabUtility.SaveAsPrefabAsset(temporary, GrassPrefabPath); }
            finally { UnityEngine.Object.DestroyImmediate(temporary); }
            if (!prefab) throw new InvalidOperationException(GrassPrefabPath);

            generator.grassTexture = texture;
            generator.grassPrefab = prefab;
            generator.generateGrass = true;
        }

        private static void ReplaceGeneratedAsset(UnityEngine.Object source, UnityEngine.Object target)
        {
            try
            {
                source.name = target.name;
                EditorUtility.CopySerialized(source, target);
                EditorUtility.SetDirty(target);
            }
            finally { UnityEngine.Object.DestroyImmediate(source); }
        }

        private static Texture2D CreateGrassTexture()
        {
            const int size = 256;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, true, false)
            {
                name = "SIMARGL_GrassAlpha", wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Trilinear, anisoLevel = 4
            };
            var colors = new Color[size * size];
            var rng = new System.Random(314);
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                    colors[y * size + x] = new Color(.35f, .49f, .16f, 0);
            for (int blade = 0; blade < 36; blade++)
            {
                float start = .16f + .68f * (float)rng.NextDouble();
                float bend = (start - .5f) * .32f + .11f * ((float)rng.NextDouble() - .5f);
                float height = (.4f + .57f * (float)rng.NextDouble()) * (1f - Mathf.Abs(bend));
                float width = .007f + .012f * (float)rng.NextDouble();
                var tip = Color.Lerp(new Color(.32f, .52f, .14f), new Color(.73f, .79f, .32f), (float)rng.NextDouble());
                for (int y = 0; y < size * height; y++)
                {
                    float t = y / (size * height);
                    float mid = size * (start + bend * t * t);
                    float half = size * width * (1f - t * t);
                    for (int x = Mathf.Max(0, Mathf.FloorToInt(mid-half)); x <= mid+half && x < size; x++)
                    {
                        var col = Color.Lerp(new Color(.12f,.24f,.05f), tip, Mathf.Sqrt(t));
                        col.a = Mathf.Clamp01(half - Mathf.Abs(x-mid) + .5f);
                        if (col.a >= colors[y*size+x].a) colors[y*size+x] = col;
                    }
                }
            }
            tex.SetPixels(colors);
            tex.Apply();
            return tex;
        }

        private static Mesh CreateGrassMesh()
        {
            var mesh = new Mesh { name = "SIMARGL_GrassMesh" };
            var vertices = new List<Vector3>();
            var uv = new List<Vector2>();
            var triangles = new List<int>();
            for (int i = 0; i < 3; i++)
            {
                var rotation = Quaternion.Euler(0, i * 60f, 0);
                var right = rotation * Vector3.right * .4f;
                var top = Vector3.up * (.55f - .04f * i) + rotation * Vector3.forward * .05f;
                int n = vertices.Count;
                vertices.AddRange(new[] { -right, right, right + top, -right + top });
                uv.AddRange(new[] { Vector2.zero, Vector2.right, Vector2.one, Vector2.up });
                // HDRP renders both faces. Coincident reversed triangles cause overdraw.
                triangles.AddRange(new[] { n, n+2, n+1, n, n+3, n+2 });
            }
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            var normals = mesh.normals;
            for (int i = 0; i < normals.Length; i++)
                normals[i] = (normals[i] + 2 * Vector3.up).normalized;
            mesh.normals = normals;
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static void SetGeneratorDefaults(ForestTerrainGenerator generator)
        {
            generator.heightmapRes = Mathf.Clamp(generator.heightmapRes, 257, 1025);
            generator.size = new Vector3(Mathf.Max(1000f, generator.size.x), Mathf.Max(80f, generator.size.y), Mathf.Max(1000f, generator.size.z));
            generator.hillScale = Mathf.Max(2.5f, generator.hillScale);
            generator.hillHeight = Mathf.Clamp(generator.hillHeight, 0.55f, 1.1f);
            generator.octaves = Mathf.Clamp(generator.octaves, 5, 8);
            generator.autoTuneLayerTiling = true;
            generator.forestCoverage = Mathf.Max(0.64f, generator.forestCoverage);
            generator.forestNoiseScale = Mathf.Max(3.2f, generator.forestNoiseScale);
            generator.groveTrees = Mathf.Max(22000, generator.groveTrees);
            generator.lonelyTrees = Mathf.Max(500, generator.lonelyTrees);
            generator.shelterBelts = Mathf.Clamp(generator.shelterBelts, 8, 20);
            generator.globalTreeScale = Mathf.Clamp(generator.globalTreeScale, 0.8f, 1.8f);
            generator.maxSlopeDeg = Mathf.Clamp(generator.maxSlopeDeg, 25f, 38f);
            generator.treeRenderDistance = Mathf.Max(3000f, generator.treeRenderDistance);
            generator.billboardDistance = Mathf.Max(1000f, generator.billboardDistance);
            generator.createProceduralFallback = true;
            generator.findTexturesInResources = true;
        }
    }
}
#endif
