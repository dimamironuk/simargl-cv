using System;
using System.Linq;
using Simargl.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace Simargl.Editor
{
    public static class WorldChecks
    {
        private static void Require(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException(message);
        }

        public static void Run()
        {
            Require(Application.isBatchMode, "Batch mode required");
            var scene = EditorSceneManager.OpenScene("Assets/_Project/Scenes/SampleScene.unity");
            var source = scene.GetRootGameObjects()
                .SelectMany(go => go.GetComponentsInChildren<ForestTerrainGenerator>(true)).Single();
            var config = EditorJsonUtility.ToJson(source);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var root = new GameObject("World check");
            var world = root.AddComponent<ForestTerrainGenerator>();
            EditorJsonUtility.FromJsonOverwrite(config, world);
            world.Library = AssetDatabase.LoadAssetAtPath<LandscapeLibrary>("Assets/_Project/Configs/SeasonalLandscape.asset");

            var weather = root.AddComponent<EnvironmentWeatherController>();
            var trees = world.species.Where(s => s != null && s.weight > 0).ToArray();

            int lodCount = 0, materialCount = 0, issues = 0;
            foreach (var tree in trees)
            {
                Require(ForestTerrainGenerator.IsValidTerrainTree(tree.prefab), "Invalid tree");
                foreach (var group in tree.prefab.GetComponentsInChildren<LODGroup>(true))
                {
                    float previous = 1.01f;
                    Require(group.lodCount > 0, group.name);
                    foreach (var lod in group.GetLODs())
                    {
                        if (lod.screenRelativeTransitionHeight >= previous ||
                            lod.renderers.Length == 0 || lod.renderers.Any(r => r == null))
                        {
                            issues++;
                            Debug.LogWarning($"[WorldChecks] LOD {group.name} height={lod.screenRelativeTransitionHeight} prev={previous} slots={lod.renderers.Length} missing={lod.renderers.Count(r => !r)}");
                        }
                        previous = lod.screenRelativeTransitionHeight;
                        lodCount++;
                    }
                }
                foreach (var filter in tree.prefab.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (!filter.sharedMesh) continue;
                    var renderer = filter.GetComponent<MeshRenderer>();
                    Require(renderer && renderer.sharedMaterials.Length > 0, filter.name);
                    foreach (var mat in renderer.sharedMaterials)
                    {
                        Require(mat && mat.shader && mat.shader.name != "Hidden/InternalErrorShader", filter.name);
                        materialCount++;
                    }
                }
            }
            Debug.Log($"[WorldChecks] trees={trees.Length} LODs={lodCount} material slots={materialCount}");
            int presets = 0;
            void Capture(string message, string stack, LogType type)
            {
                if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert ||
                    message.Contains("couldn't be instanced")) issues++;
            }
            Application.logMessageReceived += Capture;
            try
            {
                presets = CheckSeasons(world, weather);
            }
            finally
            {
                Application.logMessageReceived -= Capture;
                UnityEngine.Object.DestroyImmediate(root);
            }
            Require(issues == 0, $"World check failures: {issues}");
            Debug.Log($"[WorldChecks] PASS presets={presets}");
        }

        private static int CheckSeasons(ForestTerrainGenerator world, EnvironmentWeatherController weather)
        {
            int presets = 0;
            foreach (Season season in Enum.GetValues(typeof(Season)))
            {
                var terrain = world.Generate(17, season);
                var data = terrain.terrainData;
                Require(data.terrainLayers.Length > 0 && data.terrainLayers.All(l => l && l.diffuseTexture), "Layers");
                Require(data.treeInstanceCount == world.LastTreeCount, "Tree count");
                Require(data.detailPrototypes.All(p => p.useInstancing && p.prototype), "Details");
                var heights = data.GetHeights(0, 0, data.heightmapResolution, data.heightmapResolution);
                float low = 1, high = 0;
                foreach (float h in heights)
                {
                    Require(h >= 0 && h <= 1, "Height");
                    low = Mathf.Min(low,h);
                    high = Mathf.Max(high,h);
                }
                Require(high >= low, "Height bounds");
                foreach (WeatherPreset preset in Enum.GetValues(typeof(WeatherPreset)))
                {
                    weather.Apply(season, preset, null, null, world);
                    Require(weather.CurrentWeather == world.ResolveWeather(preset) && weather.CurrentSeason == world.LastSeason &&
                        weather.CurrentWetness >= 0 && weather.CurrentWetness <= 1, preset.ToString());
                    Require(weather.directionalLight && weather.directionalLight.type == LightType.Directional, "Light");
                    foreach (var name in new[]{"Fog","VolumetricClouds","Exposure","VisualEnvironment","PhysicallyBasedSky","Tonemapping","HDShadowSettings","ContactShadows","ScreenSpaceAmbientOcclusion","Bloom"})
                        Require(weather.globalVolume.profile.components.Count(c => c && c.GetType().Name == name) == 1, name);
                    presets++;
                }
                Debug.Log($"[WorldChecks] {season} trees={data.treeInstanceCount} heights={low}..{high}");
            }
            world.ClearGeneratedWorld();
            Require(world.ActiveTerrain == null, "Terrain cleanup");
            return presets;
        }
    }
}
