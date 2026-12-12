using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Simargl.World
{
    public enum Season
    {
        Spring,
        Summer,
        Autumn,
        Winter
    }

    [Serializable]
    public class TreeSpecies
    {
        public GameObject prefab;
        public float weight = 1f;
        public float minScale = 0.9f;
        public float maxScale = 1.55f;
    }

    [DisallowMultipleComponent]
    public sealed class ForestTerrainGenerator : MonoBehaviour
    {
        [Header("Terrain")]
        [Min(33)] public int heightmapRes = 513;
        public Vector3 size = new Vector3(1000f, 110f, 1000f);
        [Min(0.1f)] public float hillScale = 2.8f;
        [Range(0.1f, 1.5f)] public float hillHeight = 0.8f;
        [Range(2, 10)] public int octaves = 7;
        public bool autoTuneLayerTiling = true;
        public bool createProceduralFallback = true;
        public bool findTexturesInResources = true;

        [Header("Terrain Layers: 0 Ground, 1 Grass, 2 Snow")]
        public TerrainLayer[] layers = new TerrainLayer[3];
        [Range(0f, 1f)] public float terrainTextureScale = 1f;

        [Header("Trees")]
        [Min(0f)] public float minimumTreeSpacingMeters = 1.25f;
        public List<TreeSpecies> species = new List<TreeSpecies>();
        [Range(0.1f, 0.95f)] public float forestCoverage = 0.66f;
        [Min(0.1f)] public float forestNoiseScale = 4.1f;
        [Min(0)] public int groveTrees = 22000;
        [Min(0)] public int lonelyTrees = 650;
        [Range(0, 40)] public int shelterBelts = 12;
        [Range(0.3f, 3f)] public float globalTreeScale = 1.35f;
        [Range(0f, 55f)] public float maxSlopeDeg = 32f;
        [Min(100)] public int maxTreePlacementAttemptsPerTree = 9;
        [Min(100f)] public float treeRenderDistance = 3200f;
        [Min(0f)] public float billboardDistance = 1300f;

        [Header("HDRP Instanced Grass")]
        [Range(25f, 250f)] public float grassDistanceMeters = 80f;
        public Texture2D grassTexture;
        public GameObject grassPrefab;
        public bool generateGrass = true;
        [Range(64, 1024)] public int detailRes = 384;
        [Range(0, 32)] public int summerGrassDensity = 15;
        [Range(0, 32)] public int winterGrassDensity = 2;

        private Terrain _activeTerrain;
        private TerrainData _activeData;
        private GameObject _generatedTerrainObject;
        private GameObject _runtimeGrassPrefab;
        private Mesh _runtimeGrassMesh;
        private Material _runtimeGrassMaterial;
        private readonly List<TerrainLayer> _activeRuntimeLayers = new List<TerrainLayer>();
        private readonly Dictionary<string, Texture2D> _generatedTextures = new Dictionary<string, Texture2D>();
        private Texture2D[] _resourceTextures;
        private float _forestOffX;
        private float _forestOffZ;

        public Terrain ActiveTerrain
        {
            get { return _activeTerrain; }
        }

        public int LastSeed { get; private set; }
        public int LastTreeCount { get; private set; }
        public Season LastSeason { get; private set; }

        public static bool IsValidTerrainTree(GameObject prefab)
        {
            if (prefab == null)
                return false;

            Renderer[] renderers = prefab.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                MeshRenderer meshRenderer = renderers[i] as MeshRenderer;
                if (meshRenderer != null)
                {
                    MeshFilter filter = meshRenderer.GetComponent<MeshFilter>();
                    if (filter != null && filter.sharedMesh != null && filter.sharedMesh.vertexCount >= 3)
                        return true;
                }

                SkinnedMeshRenderer skinnedRenderer = renderers[i] as SkinnedMeshRenderer;
                if (skinnedRenderer != null && skinnedRenderer.sharedMesh != null && skinnedRenderer.sharedMesh.vertexCount >= 3)
                    return true;
            }

            LODGroup[] groups = prefab.GetComponentsInChildren<LODGroup>(true);
            for (int i = 0; i < groups.Length; i++)
            {
                if (groups[i] == null)
                    continue;

                LOD[] lods = groups[i].GetLODs();
                for (int l = 0; l < lods.Length; l++)
                {
                    Renderer[] lodRenderers = lods[l].renderers;
                    if (lodRenderers == null)
                        continue;

                    for (int r = 0; r < lodRenderers.Length; r++)
                    {
                        MeshRenderer meshRenderer = lodRenderers[r] as MeshRenderer;
                        if (meshRenderer != null)
                        {
                            MeshFilter filter = meshRenderer.GetComponent<MeshFilter>();
                            if (filter != null && filter.sharedMesh != null && filter.sharedMesh.vertexCount >= 3)
                                return true;
                        }

                        SkinnedMeshRenderer skinnedRenderer = lodRenderers[r] as SkinnedMeshRenderer;
                        if (skinnedRenderer != null && skinnedRenderer.sharedMesh != null && skinnedRenderer.sharedMesh.vertexCount >= 3)
                            return true;
                    }
                }
            }

            return false;
        }

        public static int CountValidTreeRenderers(GameObject prefab)
        {
            if (prefab == null)
                return 0;

            int count = 0;
            Renderer[] renderers = prefab.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                MeshRenderer meshRenderer = renderers[i] as MeshRenderer;
                if (meshRenderer != null)
                {
                    MeshFilter filter = meshRenderer.GetComponent<MeshFilter>();
                    if (filter != null && filter.sharedMesh != null && filter.sharedMesh.vertexCount >= 3)
                        count++;
                }

                SkinnedMeshRenderer skinnedRenderer = renderers[i] as SkinnedMeshRenderer;
                if (skinnedRenderer != null && skinnedRenderer.sharedMesh != null && skinnedRenderer.sharedMesh.vertexCount >= 3)
                    count++;
            }

            return count;
        }

        public Terrain Generate(int seed, Season season)
        {
            ClearGeneratedWorld();
            LastSeed = seed;
            LastSeason = season;

            System.Random rng = new System.Random(seed);
            _forestOffX = NextFloat(rng) * 10000f;
            _forestOffZ = NextFloat(rng) * 10000f;

            int resolution = Mathf.ClosestPowerOfTwo(Mathf.Clamp(heightmapRes, 33, 4097) - 1) + 1;
            _activeData = new TerrainData();
            _activeData.heightmapResolution = resolution;
            _activeData.alphamapResolution = Mathf.Clamp(Mathf.ClosestPowerOfTwo(resolution - 1), 128, 1024);
            _activeData.baseMapResolution = Mathf.Clamp(Mathf.ClosestPowerOfTwo(resolution - 1), 128, 1024);
            _activeData.size = new Vector3(Mathf.Max(100f, size.x), Mathf.Max(20f, size.y), Mathf.Max(100f, size.z));

            GenerateHeights(_activeData, resolution, rng);
            ApplyLayers(_activeData, season, rng);
            PopulateTrees(_activeData, season, rng);
            if (generateGrass)
                PopulateGrass(_activeData, season, rng);

            _generatedTerrainObject = Terrain.CreateTerrainGameObject(_activeData);
            _generatedTerrainObject.name = "GeneratedTerrain";
            _generatedTerrainObject.transform.SetParent(transform, false);
            _generatedTerrainObject.transform.localPosition = Vector3.zero;
            _activeTerrain = _generatedTerrainObject.GetComponent<Terrain>();
            _activeTerrain.heightmapPixelError = 2.5f;
            _activeTerrain.basemapDistance = 2500f;
            _activeTerrain.detailObjectDistance = grassDistanceMeters;
            _activeTerrain.detailObjectDensity = 1f;
            _activeTerrain.treeDistance = Mathf.Max(500f, treeRenderDistance);
            _activeTerrain.treeBillboardDistance = Mathf.Clamp(billboardDistance, 0f, _activeTerrain.treeDistance);
            _activeTerrain.treeCrossFadeLength = 55f;
            _activeTerrain.treeMaximumFullLODCount = Mathf.Clamp(LastTreeCount, 20000, 50000);
            _activeTerrain.drawTreesAndFoliage = true;
            _activeTerrain.drawInstanced = true;
            _activeTerrain.Flush();

            return _activeTerrain;
        }

        public void ClearGeneratedWorld()
        {
            if (_generatedTerrainObject != null)
            {
                if (_activeTerrain != null)
                {
                    _activeTerrain.Flush();
                    _activeTerrain.terrainData = null;
                }
                DestroyRuntimeObject(_generatedTerrainObject);
                _generatedTerrainObject = null;
            }
            else
            {
                for (int i = transform.childCount - 1; i >= 0; i--)
                {
                    Transform child = transform.GetChild(i);
                    if (child != null && child.name == "GeneratedTerrain")
                        DestroyRuntimeObject(child.gameObject);
                }
            }

            if (_activeData != null)
            {
                DestroyRuntimeObject(_activeData);
                _activeData = null;
            }

            for (int i = 0; i < _activeRuntimeLayers.Count; i++)
                DestroyRuntimeObject(_activeRuntimeLayers[i]);
            _activeRuntimeLayers.Clear();

            _activeTerrain = null;
            LastTreeCount = 0;
        }

        public void ApplyWeatherSurface(float wetness)
        {
            float value = Mathf.Clamp01(wetness);
            float smoothness = Mathf.Lerp(0.05f, 0.58f, value);
            for (int i = 0; i < _activeRuntimeLayers.Count; i++)
            {
                TerrainLayer layer = _activeRuntimeLayers[i];
                if (layer != null)
                {
                    layer.smoothness = smoothness;
                    float brightness = 1f - value * .28f;
                    layer.diffuseRemapMax = new Vector4(brightness,brightness,brightness,1f);
                }
            }

            if (_activeTerrain != null)
                _activeTerrain.Flush();
        }

        private void GenerateHeights(TerrainData data, int resolution, System.Random rng)
        {
            float[,] heights = new float[resolution, resolution];
            float offsetX = NextFloat(rng) * 10000f;
            float offsetZ = NextFloat(rng) * 10000f;
            float warpX = NextFloat(rng) * 10000f;
            float warpZ = NextFloat(rng) * 10000f;
            float valleyX = NextFloat(rng) * 10000f;
            float valleyZ = NextFloat(rng) * 10000f;
            float ridgeX = NextFloat(rng) * 10000f;
            float ridgeZ = NextFloat(rng) * 10000f;
            float microX = NextFloat(rng) * 10000f;
            float microZ = NextFloat(rng) * 10000f;

            for (int z = 0; z < resolution; z++)
            {
                float nz = z / (float)(resolution - 1);
                for (int x = 0; x < resolution; x++)
                {
                    float nx = x / (float)(resolution - 1);
                    float domainX = (Mathf.PerlinNoise(nx * 2.35f + warpX, nz * 2.35f + warpZ) - 0.5f) * 0.19f;
                    float domainZ = (Mathf.PerlinNoise(nx * 2.35f + warpX + 193.7f, nz * 2.35f + warpZ + 71.3f) - 0.5f) * 0.19f;
                    float qx = nx + domainX;
                    float qz = nz + domainZ;
                    float fbm = DomainWarpedFbm(qx, qz, offsetX, offsetZ);
                    float ridgedSource = Mathf.PerlinNoise(qx * hillScale * 1.8f + ridgeX, qz * hillScale * 1.8f + ridgeZ);
                    float ridges = Mathf.Pow(1f - Mathf.Abs(ridgedSource * 2f - 1f), 1.65f);
                    float valleySource = Mathf.PerlinNoise(qx * 4.7f + valleyX, qz * 4.7f + valleyZ);
                    float valleyDistance = Mathf.Abs(valleySource - 0.5f);
                    float channel = 1f - Mathf.SmoothStep(0.018f, 0.095f, valleyDistance);
                    float channelBank = 1f - Mathf.SmoothStep(0.075f, 0.22f, valleyDistance);
                    float micro = (Mathf.PerlinNoise(nx * 88f + microX, nz * 88f + microZ) - 0.5f) * 0.018f;
                    float lowFrequency = Mathf.PerlinNoise(qx * 1.2f + offsetX * 0.17f, qz * 1.2f + offsetZ * 0.17f);
                    float broadTerrain = fbm * 0.58f + lowFrequency * 0.14f + ridges * 0.28f;
                    float height = 0.11f + broadTerrain * hillHeight * 0.83f;
                    height -= channel * 0.105f * hillHeight;
                    height -= channelBank * 0.025f * hillHeight;
                    height += micro;
                    float edgeDistance = Mathf.Min(Mathf.Min(nx, 1f - nx), Mathf.Min(nz, 1f - nz));
                    float edgeBlend = Mathf.SmoothStep(0f, 0.09f, edgeDistance);
                    height = Mathf.Lerp(0.12f, height, edgeBlend);
                    heights[z, x] = Mathf.Clamp01(height);
                }
            }

            data.SetHeights(0, 0, heights);
        }

        private float DomainWarpedFbm(float x, float z, float offsetX, float offsetZ)
        {
            float amplitude = 1f;
            float frequency = Mathf.Max(0.1f, hillScale);
            float sum = 0f;
            float normalizer = 0f;

            for (int octave = 0; octave < Mathf.Max(2, octaves); octave++)
            {
                float sample = Mathf.PerlinNoise(x * frequency + offsetX + octave * 113.1f, z * frequency + offsetZ + octave * 59.7f);
                sum += sample * amplitude;
                normalizer += amplitude;
                amplitude *= 0.49f;
                frequency *= 2.08f;
            }

            return normalizer > 0f ? sum / normalizer : 0.5f;
        }

        private void ApplyLayers(TerrainData data, Season season, System.Random rng)
        {
            TerrainLayer groundLayer = CreateRuntimeLayer(0, season, ResolveTerrainTexture(0), "SIMARGL_Ground");
            TerrainLayer grassLayer = CreateRuntimeLayer(1, season, ResolveTerrainTexture(1), "SIMARGL_Grass");
            TerrainLayer snowLayer = CreateRuntimeLayer(2, season, ResolveTerrainTexture(2), "SIMARGL_Snow");
            TerrainLayer[] activeLayers = new TerrainLayer[] { groundLayer, grassLayer, snowLayer };
            data.terrainLayers = activeLayers;

            int alphaResolution = data.alphamapResolution;
            float[,,] splat = new float[alphaResolution, alphaResolution, activeLayers.Length];
            float noiseX = NextFloat(rng) * 6000f;
            float noiseZ = NextFloat(rng) * 6000f;
            float forestThreshold = 1f - forestCoverage;

            for (int z = 0; z < alphaResolution; z++)
            {
                float nz = z / (float)(alphaResolution - 1);
                for (int x = 0; x < alphaResolution; x++)
                {
                    float nx = x / (float)(alphaResolution - 1);
                    float steepness = data.GetSteepness(nx, nz);
                    float normalizedHeight = data.GetInterpolatedHeight(nx, nz) / Mathf.Max(1f, data.size.y);
                    float patch = Mathf.PerlinNoise(nx * 18f + noiseX, nz * 18f + noiseZ);
                    float finePatch = Mathf.PerlinNoise(nx * 63f + noiseZ * 0.31f, nz * 63f + noiseX * 0.27f);
                    float forestFloor = Mathf.Clamp01((SampleForestDensity(nx, nz) - forestThreshold) * 2.8f);
                    float slopeDirt = Mathf.Clamp01((steepness - 14f) / 28f);
                    float naturalDirt = Mathf.Clamp01((patch - 0.52f) * 1.8f) * (0.22f + forestFloor * 0.55f);
                    float dirt = Mathf.Clamp01(slopeDirt + naturalDirt + (finePatch > 0.78f ? 0.12f : 0f));
                    float grass = Mathf.Clamp01(1f - dirt);
                    float snow = 0f;

                    if (season == Season.Spring)
                    {
                        dirt = Mathf.Clamp01(dirt * 0.82f + (patch > 0.7f ? 0.12f : 0f));
                        grass = 1f - dirt;
                    }
                    else if (season == Season.Autumn)
                    {
                        dirt = Mathf.Clamp01(dirt + Mathf.Clamp01((patch - 0.38f) * 1.7f) * 0.3f);
                        grass = 1f - dirt;
                    }
                    else if (season == Season.Winter)
                    {
                        float altitudeSnow = Mathf.SmoothStep(0.55f, 0.9f, normalizedHeight);
                        float snowNoise = Mathf.PerlinNoise(nx * 25f + noiseZ * 0.2f, nz * 25f + noiseX * 0.2f);
                        snow = Mathf.Clamp01((1.02f - steepness / 95f) * (0.72f + snowNoise * 0.24f + altitudeSnow * 0.12f));
                        snow = Mathf.Clamp01(snow);
                        grass = (1f - snow) * 0.13f;
                        dirt = Mathf.Max(0f, 1f - snow - grass);
                    }

                    float total = Mathf.Max(0.0001f, dirt + grass + snow);
                    splat[z, x, 0] = dirt / total;
                    splat[z, x, 1] = grass / total;
                    splat[z, x, 2] = snow / total;
                }
            }

            data.SetAlphamaps(0, 0, splat);
        }

        private TerrainLayer CreateRuntimeLayer(int index, Season season, Texture2D texture, string layerName)
        {
            TerrainLayer source = layers != null && layers.Length > index ? layers[index] : null;
            TerrainLayer layer = new TerrainLayer();
            layer.name = index == 2 ? "Layer_Snow" : layerName + "_" + season;
            layer.diffuseTexture = texture;
            layer.normalMapTexture = source != null ? source.normalMapTexture : null;
            layer.tileOffset = source != null ? source.tileOffset : Vector2.zero;
            layer.tileSize = autoTuneLayerTiling ? new Vector2(25f, 25f) * Mathf.Max(0.1f, terrainTextureScale) : (source != null ? source.tileSize : new Vector2(25f, 25f));
            layer.metallic = 0f;
            layer.smoothness = 0.05f;
            layer.specular = source != null ? source.specular : new Color(0.04f, 0.04f, 0.04f, 1f);
            _activeRuntimeLayers.Add(layer);
            return layer;
        }

        private Texture2D ResolveTerrainTexture(int index)
        {
            if (layers != null && layers.Length > index && layers[index] != null && layers[index].diffuseTexture != null)
                return layers[index].diffuseTexture;

            if (findTexturesInResources)
            {
                string[] terms = index == 0 ? new[] { "ground", "dirt", "soil", "terrain" } : index == 1 ? new[] { "grass", "meadow", "field" } : new[] { "snow", "ice" };
                Texture2D found = FindResourceTexture(terms);
                if (found != null)
                    return found;
            }

            string key = index == 0 ? "ground" : index == 1 ? "grass_" + LastSeason : "snow";
            Texture2D cached;
            if (_generatedTextures.TryGetValue(key, out cached) && cached != null)
                return cached;

            Texture2D generated = CreateProceduralTexture(index, LastSeason);
            _generatedTextures[key] = generated;
            return generated;
        }

        private Texture2D FindResourceTexture(string[] terms)
        {
            if (_resourceTextures == null)
                _resourceTextures = Resources.LoadAll<Texture2D>(string.Empty);
            if (_resourceTextures == null || _resourceTextures.Length == 0)
                return null;

            for (int termIndex = 0; termIndex < terms.Length; termIndex++)
            {
                for (int i = 0; i < _resourceTextures.Length; i++)
                {
                    Texture2D texture = _resourceTextures[i];
                    if (texture != null && texture.name.IndexOf(terms[termIndex], StringComparison.OrdinalIgnoreCase) >= 0)
                        return texture;
                }
            }

            return null;
        }

        private Texture2D CreateProceduralTexture(int index, Season season)
        {
            const int resolution = 256;
            Texture2D texture = new Texture2D(resolution, resolution, TextureFormat.RGBA32, true, false);
            texture.name = "SIMARGL_Procedural_" + index + "_" + season;
            texture.wrapMode = TextureWrapMode.Repeat;
            texture.filterMode = FilterMode.Bilinear;
            texture.anisoLevel = 8;
            texture.hideFlags = HideFlags.DontSave;
            Color baseColor;
            Color accentColor;

            if (index == 0)
            {
                baseColor = new Color(0.25f, 0.20f, 0.15f, 1f);
                accentColor = new Color(0.43f, 0.34f, 0.24f, 1f);
            }
            else if (index == 2)
            {
                baseColor = new Color(0.72f, 0.78f, 0.84f, 1f);
                accentColor = new Color(0.94f, 0.96f, 0.98f, 1f);
            }
            else
            {
                switch (season)
                {
                    case Season.Spring:
                        baseColor = new Color(0.20f, 0.39f, 0.13f, 1f);
                        accentColor = new Color(0.38f, 0.61f, 0.22f, 1f);
                        break;
                    case Season.Autumn:
                        baseColor = new Color(0.38f, 0.27f, 0.10f, 1f);
                        accentColor = new Color(0.69f, 0.42f, 0.14f, 1f);
                        break;
                    case Season.Winter:
                        baseColor = new Color(0.38f, 0.43f, 0.41f, 1f);
                        accentColor = new Color(0.61f, 0.65f, 0.64f, 1f);
                        break;
                    default:
                        baseColor = new Color(0.15f, 0.31f, 0.10f, 1f);
                        accentColor = new Color(0.31f, 0.49f, 0.16f, 1f);
                        break;
                }
            }

            Color[] pixels = new Color[resolution * resolution];
            float seedOffset = index * 31.7f + (int)season * 101.3f;
            for (int y = 0; y < resolution; y++)
            {
                for (int x = 0; x < resolution; x++)
                {
                    float n1 = Mathf.PerlinNoise(x * 0.035f + seedOffset, y * 0.035f + seedOffset * 0.7f);
                    float n2 = Mathf.PerlinNoise(x * 0.11f + seedOffset * 1.7f, y * 0.11f + seedOffset * 0.4f);
                    float blend = Mathf.Clamp01(n1 * 0.68f + n2 * 0.32f);
                    float grain = (Mathf.PerlinNoise(x * 0.37f + 17f, y * 0.37f + 91f) - 0.5f) * 0.08f;
                    Color color = Color.Lerp(baseColor, accentColor, blend);
                    color *= 1f + grain;
                    pixels[y * resolution + x] = color;
                }
            }

            texture.SetPixels(pixels);
            texture.Apply(true, false);
            return texture;
        }

        private void PopulateTrees(TerrainData data, Season season, System.Random rng)
        {
            List<TreeSpecies> validSpecies = new List<TreeSpecies>();
            List<TreePrototype> prototypes = new List<TreePrototype>();
            float totalWeight = 0f;

            if (species != null)
            {
                for (int i = 0; i < species.Count; i++)
                {
                    TreeSpecies candidate = species[i];
                    if (candidate == null || candidate.prefab == null || candidate.weight <= 0f || !IsValidTerrainTree(candidate.prefab))
                        continue;

                    validSpecies.Add(candidate);
                    // Terrain expects the LODGroup on the prototype root. Keep the
                    // assigned wrapper (and its material overrides) in Species.
                    var groups = candidate.prefab.GetComponentsInChildren<LODGroup>(true);
                    var prototypeRoot = groups.Length == 1 ? groups[0].gameObject : candidate.prefab;
                    prototypes.Add(new TreePrototype { prefab = prototypeRoot, bendFactor = 0.12f });
                    totalWeight += candidate.weight;
                }
            }

            if (prototypes.Count == 0 || totalWeight <= 0f)
            {
                Debug.LogError("[SIMARGL] Не знайдено жодного валідного tree prefab. Запустіть SIMARGL > Fix All Materials & Setup Scene та перевірте папки дерев.", this);
                return;
            }

            data.treePrototypes = prototypes.ToArray();
            data.RefreshPrototypes();
            int targetGroveCount = Mathf.Max(0, groveTrees);
            List<TreeInstance> instances = new List<TreeInstance>(targetGroveCount + lonelyTrees * 2 + shelterBelts * 450);
            float densityThreshold = 1f - forestCoverage;
            int attemptLimit = Mathf.Max(targetGroveCount, targetGroveCount * Mathf.Max(2, maxTreePlacementAttemptsPerTree));

            for (int attempt = 0; attempt < attemptLimit && instances.Count < targetGroveCount; attempt++)
            {
                float nx = NextFloat(rng);
                float nz = NextFloat(rng);
                if (data.GetSteepness(nx, nz) > maxSlopeDeg)
                    continue;

                float density = SampleForestDensity(nx, nz);
                if (density < densityThreshold)
                    continue;

                float probability = Mathf.Clamp01((density - densityThreshold) / Mathf.Max(0.08f, forestCoverage));
                if (NextFloat(rng) > Mathf.Pow(probability, 0.34f))
                    continue;

                instances.Add(CreateTreeInstance(data, nx, nz, validSpecies, totalWeight, season, rng, 1f));
            }

            int fallbackAttempts = 0;
            int fallbackLimit = targetGroveCount * 12;
            while (instances.Count < targetGroveCount && fallbackAttempts < fallbackLimit)
            {
                fallbackAttempts++;
                float nx = NextFloat(rng);
                float nz = NextFloat(rng);
                if (data.GetSteepness(nx, nz) > Mathf.Min(52f, maxSlopeDeg + 18f))
                    continue;
                instances.Add(CreateTreeInstance(data, nx, nz, validSpecies, totalWeight, season, rng, 0.92f));
            }

            while (instances.Count < targetGroveCount)
            {
                float nx = 0.02f + NextFloat(rng) * 0.96f;
                float nz = 0.02f + NextFloat(rng) * 0.96f;
                instances.Add(CreateTreeInstance(data, nx, nz, validSpecies, totalWeight, season, rng, 0.88f));
            }

            for (int i = 0; i < lonelyTrees; i++)
            {
                float nx = 0.03f + NextFloat(rng) * 0.94f;
                float nz = 0.03f + NextFloat(rng) * 0.94f;
                if (data.GetSteepness(nx, nz) <= Mathf.Min(55f, maxSlopeDeg + 20f))
                {
                    instances.Add(CreateTreeInstance(data, nx, nz, validSpecies, totalWeight, season, rng, 0.82f));
                    int clusterSize = rng.Next(1, 4);
                    for (int c = 0; c < clusterSize; c++)
                    {
                        float cx = nx + (NextFloat(rng) - 0.5f) * 0.022f;
                        float cz = nz + (NextFloat(rng) - 0.5f) * 0.022f;
                        if (cx > 0.01f && cx < 0.99f && cz > 0.01f && cz < 0.99f && data.GetSteepness(cx, cz) < 48f)
                            instances.Add(CreateTreeInstance(data, cx, cz, validSpecies, totalWeight, season, rng, 0.75f));
                    }
                }
            }

            GenerateShelterBelts(data, season, rng, validSpecies, totalWeight, instances);
            EnforceSpacing(instances, data.size, minimumTreeSpacingMeters);
            data.SetTreeInstances(instances.ToArray(), true);
            LastTreeCount = instances.Count;

            if (LastTreeCount < 20000)
                Debug.LogWarning("[SIMARGL] Розміщено " + LastTreeCount + " дерев. Перевірте кількість валідних префабів та параметри Terrain.", this);
            else
                Debug.Log("[SIMARGL] Згенеровано дерев: " + LastTreeCount + ", валідних видів: " + validSpecies.Count + ", seed: " + LastSeed, this);
        }

        private static void EnforceSpacing(List<TreeInstance> trees, Vector3 size, float spacing)
        {
            if (spacing <= 0f) return;
            // With a cell diagonal below the minimum distance, one point per cell suffices.
            float cell = spacing * .7f;
            var occupied = new Dictionary<Vector2Int, Vector2>(trees.Count);
            int keep = 0;
            for (int i = 0; i < trees.Count; i++)
            {
                Vector3 pos = trees[i].position;
                var point = new Vector2(pos.x * size.x, pos.z * size.z);
                var key = Vector2Int.FloorToInt(point / cell);
                bool blocked = false;
                for (int dx = -2; dx <= 2 && !blocked; dx++)
                    for (int dz = -2; dz <= 2; dz++)
                        if (occupied.TryGetValue(key + new Vector2Int(dx, dz), out var neighbor) &&
                            (point - neighbor).sqrMagnitude < spacing * spacing)
                        {
                            blocked = true;
                            break;
                        }
                if (blocked) continue;
                occupied[key] = point;
                trees[keep++] = trees[i];
            }
            trees.RemoveRange(keep, trees.Count - keep);
        }

        private void GenerateShelterBelts(TerrainData data, Season season, System.Random rng, List<TreeSpecies> activeSpecies, float totalWeight, List<TreeInstance> instances)
        {
            for (int belt = 0; belt < shelterBelts; belt++)
            {
                Vector2 start = new Vector2(0.04f + NextFloat(rng) * 0.82f, 0.04f + NextFloat(rng) * 0.82f);
                float angle = (rng.Next(0, 4) * 0.5f + (NextFloat(rng) - 0.5f) * 0.11f) * Mathf.PI;
                Vector2 direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                Vector2 perpendicular = new Vector2(-direction.y, direction.x);
                float length = 0.25f + NextFloat(rng) * 0.52f;
                int rows = rng.Next(3, 6);
                int treesPerRow = Mathf.RoundToInt(length * 135f);

                for (int row = 0; row < rows; row++)
                {
                    float rowOffset = (row - (rows - 1) * 0.5f) * 0.0065f;
                    for (int tree = 0; tree < treesPerRow; tree++)
                    {
                        float along = (tree / (float)Mathf.Max(1, treesPerRow - 1)) * length + (NextFloat(rng) - 0.5f) * 0.003f;
                        float across = rowOffset + (NextFloat(rng) - 0.5f) * 0.0035f;
                        Vector2 point = start + direction * along + perpendicular * across;
                        if (point.x < 0.01f || point.x > 0.99f || point.y < 0.01f || point.y > 0.99f)
                            continue;
                        if (data.GetSteepness(point.x, point.y) > Mathf.Min(50f, maxSlopeDeg + 16f))
                            continue;
                        instances.Add(CreateTreeInstance(data, point.x, point.y, activeSpecies, totalWeight, season, rng, 0.95f));
                    }
                }
            }
        }

        private TreeInstance CreateTreeInstance(TerrainData data, float nx, float nz, List<TreeSpecies> activeSpecies, float totalWeight, Season season, System.Random rng, float extraScale)
        {
            float pick = NextFloat(rng) * totalWeight;
            int chosenIndex = 0;
            float accumulated = 0f;
            for (int i = 0; i < activeSpecies.Count; i++)
            {
                accumulated += Mathf.Max(0.001f, activeSpecies[i].weight);
                if (pick <= accumulated)
                {
                    chosenIndex = i;
                    break;
                }
            }

            TreeSpecies selected = activeSpecies[chosenIndex];
            float minScale = Mathf.Max(0.35f, Mathf.Min(selected.minScale, selected.maxScale));
            float maxScale = Mathf.Max(minScale, Mathf.Max(selected.minScale, selected.maxScale));
            float scale = Mathf.Lerp(minScale, maxScale, NextFloat(rng)) * Mathf.Max(0.3f, globalTreeScale) * extraScale;
            float normalizedY = data.GetInterpolatedHeight(nx, nz) / Mathf.Max(1f, data.size.y);

            return new TreeInstance
            {
                prototypeIndex = chosenIndex,
                position = new Vector3(nx, normalizedY, nz),
                widthScale = scale * Mathf.Lerp(0.88f, 1.12f, NextFloat(rng)),
                heightScale = scale,
                rotation = NextFloat(rng) * Mathf.PI * 2f,
                color = GetSeasonTreeTint(season, rng),
                lightmapColor = Color.white
            };
        }

        private float SampleForestDensity(float nx, float nz)
        {
            float warpX = (Mathf.PerlinNoise(nx * 2.8f + _forestOffX + 113f, nz * 2.8f + _forestOffZ + 47f) - 0.5f) * 0.16f;
            float warpZ = (Mathf.PerlinNoise(nx * 2.8f + _forestOffX + 271f, nz * 2.8f + _forestOffZ + 193f) - 0.5f) * 0.16f;
            float broad = Mathf.PerlinNoise((nx + warpX) * forestNoiseScale + _forestOffX, (nz + warpZ) * forestNoiseScale + _forestOffZ);
            float medium = Mathf.PerlinNoise(nx * forestNoiseScale * 2.5f + _forestOffX + 53f, nz * forestNoiseScale * 2.5f + _forestOffZ + 97f);
            float small = Mathf.PerlinNoise(nx * forestNoiseScale * 5.1f + _forestOffZ + 211f, nz * forestNoiseScale * 5.1f + _forestOffX + 41f);
            return broad * 0.62f + medium * 0.27f + small * 0.11f;
        }

        private static Color32 GetSeasonTreeTint(Season season, System.Random rng)
        {
            float variation = NextFloat(rng);
            switch (season)
            {
                case Season.Spring:
                    return Color32.Lerp(new Color32(208, 235, 196, 255), new Color32(238, 250, 223, 255), variation);
                case Season.Autumn:
                    return Color32.Lerp(new Color32(224, 159, 91, 255), new Color32(188, 105, 66, 255), variation);
                case Season.Winter:
                    return Color32.Lerp(new Color32(184, 197, 207, 255), new Color32(226, 232, 237, 255), variation);
                default:
                    return Color32.Lerp(new Color32(220, 237, 208, 255), new Color32(250, 255, 234, 255), variation);
            }
        }

        private void PopulateGrass(TerrainData data, Season season, System.Random rng)
        {
            GameObject prototype = ResolveGrassPrototype();
            if (prototype == null)
                return;

            int resolution = Mathf.Clamp(Mathf.RoundToInt(detailRes / 16f) * 16, 64, 1024);
            // Each density cell stores tuft counts, not fractional area coverage.
            data.SetDetailScatterMode(DetailScatterMode.InstanceCountMode);
            data.SetDetailResolution(resolution, 16);
            Color healthy;
            Color dry;
            switch (season)
            {
                case Season.Spring:
                    healthy = new Color(0.48f, 0.75f, 0.32f, 1f);
                    dry = new Color(0.62f, 0.72f, 0.34f, 1f);
                    break;
                case Season.Autumn:
                    healthy = new Color(0.72f, 0.52f, 0.22f, 1f);
                    dry = new Color(0.48f, 0.33f, 0.16f, 1f);
                    break;
                case Season.Winter:
                    healthy = new Color(0.72f, 0.76f, 0.79f, 1f);
                    dry = new Color(0.58f, 0.61f, 0.65f, 1f);
                    break;
                default:
                    healthy = new Color(0.39f, 0.63f, 0.25f, 1f);
                    dry = new Color(0.61f, 0.56f, 0.28f, 1f);
                    break;
            }

            DetailPrototype detail = new DetailPrototype
            {
                prototype = prototype,
                usePrototypeMesh = true,
                useInstancing = true,
                renderMode = DetailRenderMode.VertexLit,
                healthyColor = healthy,
                dryColor = dry,
                minWidth = season == Season.Winter ? 0.28f : 0.55f,
                maxWidth = season == Season.Winter ? 0.65f : 1.25f,
                minHeight = season == Season.Winter ? 0.12f : 0.45f,
                maxHeight = season == Season.Winter ? 0.35f : 1.25f,
                noiseSpread = 0.55f
            };
            data.detailPrototypes = new[] { detail };

            int[,] densityMap = new int[resolution, resolution];
            float offsetX = NextFloat(rng) * 5000f;
            float offsetZ = NextFloat(rng) * 5000f;
            int maxDensity = season == Season.Winter ? winterGrassDensity : summerGrassDensity;
            float forestThreshold = 1f - forestCoverage;

            for (int z = 0; z < resolution; z++)
            {
                float nz = z / (float)(resolution - 1);
                for (int x = 0; x < resolution; x++)
                {
                    float nx = x / (float)(resolution - 1);
                    if (data.GetSteepness(nx, nz) > maxSlopeDeg + 8f)
                    {
                        densityMap[z, x] = 0;
                        continue;
                    }

                    float forest = SampleForestDensity(nx, nz);
                    float forestReduction = forest > forestThreshold ? 0.58f : 1f;
                    float patch = Mathf.PerlinNoise(nx * 30f + offsetX, nz * 30f + offsetZ);
                    float dirtMask = Mathf.Clamp01((data.GetSteepness(nx, nz) - 12f) / 26f);
                    float density = Mathf.Clamp01((patch - 0.13f) / 0.87f) * (1f - dirtMask) * forestReduction;
                    densityMap[z, x] = Mathf.Clamp(Mathf.RoundToInt(density * maxDensity), 0,
                        Mathf.Min(maxDensity, data.maxDetailScatterPerRes));
                }
            }

            data.SetDetailLayer(0, 0, 0, densityMap);
        }

        private GameObject ResolveGrassPrototype()
        {
            if (grassPrefab != null)
            {
                MeshRenderer renderer = grassPrefab.GetComponentInChildren<MeshRenderer>(true);
                MeshFilter filter = renderer != null ? renderer.GetComponent<MeshFilter>() : null;
                if (renderer != null && filter != null && filter.sharedMesh != null)
                    return grassPrefab;
            }

            if (_runtimeGrassPrefab != null)
                return _runtimeGrassPrefab;

            _runtimeGrassMesh = CreateGrassMesh();
            Shader shader = Shader.Find("HDRP/Lit");
            if (shader == null)
                shader = Shader.Find("Standard");
            if (shader == null)
                return null;

            _runtimeGrassMaterial = new Material(shader);
            _runtimeGrassMaterial.name = "SIMARGL_RuntimeGrass_Material";
            _runtimeGrassMaterial.enableInstancing = true;
            _runtimeGrassMaterial.SetColor("_BaseColor", Color.white);
            _runtimeGrassMaterial.SetColor("_Color", Color.white);
            _runtimeGrassMaterial.SetFloat("_Metallic", 0f);
            _runtimeGrassMaterial.SetFloat("_Smoothness", 0.05f);
            _runtimeGrassMaterial.SetFloat("_AlphaCutoffEnable", 1f);
            _runtimeGrassMaterial.SetFloat("_AlphaCutoff", 0.35f);
            _runtimeGrassMaterial.SetFloat("_AlphaCutoffShadow", 0.35f);
            _runtimeGrassMaterial.SetFloat("_DoubleSidedEnable", 1f);
            _runtimeGrassMaterial.EnableKeyword("_ALPHATEST_ON");
            _runtimeGrassMaterial.EnableKeyword("_DOUBLESIDED_ON");
            _runtimeGrassMaterial.renderQueue = (int)RenderQueue.AlphaTest;

            Texture2D bladeTexture = grassTexture;
            if (bladeTexture == null)
                bladeTexture = CreateGrassAlphaTexture();
            if (_runtimeGrassMaterial.HasProperty("_BaseColorMap"))
                _runtimeGrassMaterial.SetTexture("_BaseColorMap", bladeTexture);
            else if (_runtimeGrassMaterial.HasProperty("_MainTex"))
                _runtimeGrassMaterial.SetTexture("_MainTex", bladeTexture);

            _runtimeGrassPrefab = new GameObject("SIMARGL_RuntimeGrassPrototype");
            _runtimeGrassPrefab.hideFlags = HideFlags.HideAndDontSave;
            _runtimeGrassPrefab.transform.position = new Vector3(0f, -100000f, 0f);
            MeshFilter meshFilter = _runtimeGrassPrefab.AddComponent<MeshFilter>();
            meshFilter.sharedMesh = _runtimeGrassMesh;
            MeshRenderer meshRenderer = _runtimeGrassPrefab.AddComponent<MeshRenderer>();
            meshRenderer.sharedMaterial = _runtimeGrassMaterial;
            meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
            meshRenderer.receiveShadows = false;
            return _runtimeGrassPrefab;
        }

        private Mesh CreateGrassMesh()
        {
            Mesh mesh = new Mesh();
            mesh.name = "SIMARGL_InstancedGrassMesh";
            List<Vector3> vertices = new List<Vector3>();
            List<Vector2> uvs = new List<Vector2>();
            List<Vector3> normals = new List<Vector3>();
            List<int> triangles = new List<int>();
            float[] angles = { 0f, 55f, 110f };
            float[] heights = { 0.9f, 1.15f, 0.78f };

            for (int i = 0; i < angles.Length; i++)
            {
                float angle = angles[i] * Mathf.Deg2Rad;
                Vector3 right = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * 0.38f;
                int start = vertices.Count;
                vertices.Add(-right);
                vertices.Add(right);
                vertices.Add(right + Vector3.up * heights[i]);
                vertices.Add(-right + Vector3.up * heights[i]);
                uvs.Add(new Vector2(0f, 0f));
                uvs.Add(new Vector2(1f, 0f));
                uvs.Add(new Vector2(1f, 1f));
                uvs.Add(new Vector2(0f, 1f));
                normals.Add(Vector3.up);
                normals.Add(Vector3.up);
                normals.Add(Vector3.up);
                normals.Add(Vector3.up);
                triangles.Add(start);
                triangles.Add(start + 2);
                triangles.Add(start + 1);
                triangles.Add(start);
                triangles.Add(start + 3);
                triangles.Add(start + 2);
                triangles.Add(start + 1);
                triangles.Add(start + 2);
                triangles.Add(start);
                triangles.Add(start + 2);
                triangles.Add(start + 3);
                triangles.Add(start);
            }

            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.SetNormals(normals);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        private Texture2D CreateGrassAlphaTexture()
        {
            const int resolution = 128;
            Texture2D texture = new Texture2D(resolution, resolution, TextureFormat.RGBA32, true, false);
            texture.name = "SIMARGL_GrassAlpha_Runtime";
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.filterMode = FilterMode.Bilinear;
            texture.hideFlags = HideFlags.DontSave;
            Color[] pixels = new Color[resolution * resolution];
            for (int y = 0; y < resolution; y++)
            {
                float v = y / (float)(resolution - 1);
                for (int x = 0; x < resolution; x++)
                {
                    float u = x / (float)(resolution - 1);
                    float center = Mathf.Lerp(0.5f, 0.5f + Mathf.Sin(v * 4.7f) * 0.18f, v);
                    float halfWidth = Mathf.Lerp(0.23f, 0.012f, v);
                    float alpha = Mathf.Clamp01((halfWidth - Mathf.Abs(u - center)) * 80f);
                    float variation = Mathf.PerlinNoise(x * 0.12f, y * 0.08f);
                    Color color = Color.Lerp(new Color(0.12f, 0.27f, 0.08f, alpha), new Color(0.5f, 0.72f, 0.25f, alpha), variation);
                    color.a = alpha;
                    pixels[y * resolution + x] = color;
                }
            }
            texture.SetPixels(pixels);
            texture.Apply(true, false);
            _generatedTextures["grass_alpha"] = texture;
            return texture;
        }

        private static float NextFloat(System.Random rng)
        {
            return (float)rng.NextDouble();
        }

        private static void DestroyRuntimeObject(UnityEngine.Object target)
        {
            if (target == null)
                return;
            if (Application.isPlaying)
                Destroy(target);
            else
                DestroyImmediate(target);
        }

        private void OnDestroy()
        {
            ClearGeneratedWorld();
            if (_runtimeGrassPrefab != null)
                DestroyRuntimeObject(_runtimeGrassPrefab);
            if (_runtimeGrassMesh != null)
                DestroyRuntimeObject(_runtimeGrassMesh);
            if (_runtimeGrassMaterial != null)
                DestroyRuntimeObject(_runtimeGrassMaterial);
            foreach (KeyValuePair<string, Texture2D> pair in _generatedTextures)
            {
                if (pair.Value != null)
                    DestroyRuntimeObject(pair.Value);
            }
            _generatedTextures.Clear();
        }
    }
}
