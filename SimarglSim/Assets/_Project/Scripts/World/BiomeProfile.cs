using System;
using System.Collections.Generic;
using UnityEngine;

namespace Simargl.World
{
    public enum BiomeSelectionMode { WeightedRandom, Forced }

    [Serializable]
    public sealed class TerrainShapeSettings
    {
        [Min(0)] public float HeightMultiplier = .65f;
        [Min(.01f)] public float NoiseScale = 3f;
        [Range(1,10)] public int Octaves = 5;
        [Range(0,1)] public float Persistence = .48f;
        [Min(1)] public float Lacunarity = 2f;
        public AnimationCurve HeightRemapCurve = AnimationCurve.Linear(0,.06f,1,.85f);
        [Range(0,64)] public int ClearingCount = 10;
        [Min(0)] public float ClearingRadius = 45f;
    }

    [Serializable]
    public sealed class TerrainLayerRule
    {
        public TerrainLayer Layer;
        [ColorUsage(false,true)] public Color Tint=Color.white;
        public bool Enabled = true;
        public Vector2 HeightRange = new Vector2(0,1);
        public Vector2 SlopeRange = new Vector2(0,90);
        [Min(.01f)] public float NoiseScale = 9f;
        [Min(0)] public float BlendStrength = 1f;
        public Vector2 TileSize = new Vector2(4,4);
        [Range(0,1)] public float SurfaceWetness;
        [Range(-1,1)] public float WoodlandAffinity;
        public bool AutumnLitter;
        public bool SnowLayer;
        public bool PuddleLayer;
    }

    [Serializable]
    public sealed class BiomePropRule
    {
        public PlantSeason Plant=new PlantSeason();
        [Range(0,2)] public float LocalAbundance=1;
        public GameObject Model(Season season)=>Plant.Select(Prefab,season);
        public GameObject Prefab;
        public bool Enabled = true;
        [Min(0)] public float SpawnWeight = 1f;
        [Min(0)] public float DensityPer100m2 = 1f;
        public Vector2 ScaleRange = new Vector2(.9f,1.5f);
        [Range(0,90)] public float MaxSlopeAngle = 32f;
        [Min(0)] public float MinSpacing = 2f;
        [Min(0)] public float BillboardDistance = 160f;
        public bool CastShadows = true;
    }

    [Serializable]
    public sealed class BiomeDetailRule
    {
        public PlantKind Kind=PlantKind.Grass;
        public DetailHabitat Habitat;
        public GameObject BotanicalPrefab;
        public GameObject Model=>BotanicalPrefab?BotanicalPrefab:Prefab;
        public Vector2 HeightMetres;
        [Range(.1f,6)] public float Abundance=1;
        public GameObject Prefab;
        public bool Enabled = true;
        [Range(0,32)] public int DetailDensity = 8;
        [Min(0)] public float DetailDistance = 45f;
        public Color HealthyColor = new Color(.45f,.65f,.28f);
        public Color DryColor = new Color(.65f,.55f,.32f);
        [Range(0,90)] public float MaxSlopeAngle = 35f;
        public Vector2 ScaleRange = new Vector2(.6f,1.2f);
    }

    [Serializable]
    public sealed class BiomeAtmosphereSettings
    {
        public List<WeatherPreset> AllowedWeather = new List<WeatherPreset> { WeatherPreset.ClearSunny, WeatherPreset.PartlyCloudy, WeatherPreset.Overcast, WeatherPreset.LightRain };
        [Min(0)] public float CloudSpeed = 12f;
        [Range(0,360)] public float CloudDirection = 35f;
        [Min(0)] public float WindStrength = 3f;
        [Range(0,1)] public float Wetness;
        [Range(0,1)] public float SnowCoverage;
        [Range(0,1)] public float WeatherWetnessInfluence = 1f;
        [Range(0,1)] public float WeatherSnowInfluence = 1f;
        public Color VegetationTint = Color.white;
        public bool GenerateHorizon;

        public WeatherPreset Resolve(WeatherPreset requested)
        {
            if (AllowedWeather == null || AllowedWeather.Count == 0) return WeatherPreset.ClearSunny;
            return AllowedWeather.Contains(requested) ? requested : AllowedWeather[0];
        }

        public WeatherPreset RandomWeather(System.Random rng)
        {
            return AllowedWeather == null || AllowedWeather.Count == 0 ? WeatherPreset.ClearSunny : AllowedWeather[rng.Next(AllowedWeather.Count)];
        }
    }

    [Serializable]
    public sealed class TerrainSurfaceSettings
    {
        [Range(.01f,1)] public float HeightTransition=.37f;
        [Range(0,1)] public float MacroVariation=.36f, MicroStrength=.32f;
        [Range(5,150)] public float MacroStart=32;
        [Range(20,88)] public float TriplanarSlope=48;
        [Range(0,.08f)] public float Relief=.028f;
    }

    [Serializable]
    public sealed class VegetationRenderingSettings
    {
        public bool Enabled=true;
        [Range(0,1)] public float Clustering=.54f, ColorVariation=.16f;
        [Range(.1f,5)] public float DetailMultiplier=1;
        [Range(0,3)] public float Response=1;
        [Range(.1f,2)] public float DistanceScale=1;
    }

    [Serializable]
    public sealed class WaterRenderingSettings
    {
        public WaterProfile Profile;
        public Vector2 Center=new Vector2(.5f,.5f), Extent=new Vector2(90,65);
        public float LocalHeight=20, Rotation;
        [Min(0)] public float CarveDepth;
        public bool Frozen;
    }

    [Serializable]
    public sealed class SnowRenderingSettings
    {
        public SnowRenderingProfile Profile;
        public bool Enabled=true;
        [Range(0,1)] public float MinUp=.24f, Smoothness=.34f;
        [Min(.1f)] public float MeltSeconds=15;
        [Range(0,1)] public float Freshness=.83f;
    }

    [Serializable]
    public sealed class LandscapeLightSettings
    {
        [Range(.25f,2)] public float SunMultiplier=1, Ambient=1.23f;
        [Range(-3,3)] public float ExposureOffset;
        [Range(.2f,4)] public float Visibility=1;
        [Range(0,1)] public float CloudShadow=.36f;
        [Range(.2f,2)] public float CloudDensity=1;
        public bool OverrideSun;
        public Vector2 ElevationAzimuth=new Vector2(16,115);
    }

    [Serializable]
    public sealed class WeatherEffectsSettings
    {
        [Range(0,2)] public float GustStrength=.42f, GustFrequency=.68f, Turbulence=.48f;
        [Min(.1f)] public float DrySeconds=24, WetSeconds=5;
        [Range(0,1)] public float PuddleStrength=.85f;
        public bool Precipitation=true;
    }

    public enum Skyline { Ridges, Dunes, Plain, Sea, FlatPlain, RollingHills, ForestHorizon, MountainRanges, WetlandHorizon, Custom }

    [Serializable]
    public sealed class HorizonSettings
    {
        public Skyline Shape=Skyline.FlatPlain;
        public AnimationCurve DistanceProfile=AnimationCurve.EaseInOut(0,0,1,1);
        [Min(0)] public float Height=135, Canopy=10;
        [Min(100)] public float Range=2400;
        [Min(.1f)] public float Frequency=1;
        public Color Color=new Color(.22f,.29f,.24f);
    }

    [Serializable]
    public sealed class LandscapeCompositionSettings
    {
        [Range(0,1)] public float GrassCover;
        [Min(0)] public float InteriorVisibility;
        public Texture2D Moss;
        public Texture2D MossNormals;
        [Range(0,1)] public float ForestCoverage=1;
        [Min(5)] public float PatchMetres=125;
        [Range(0,2)] public float Density=1;
        [Range(0,1)] public float CrownSpacing=.38f;
        [Range(0,1)] public float Treeline=1;
        [Range(0,1)] public float UnderstoryReduction=.7f;
        [Min(0)] public float ClearingRadiusOverride;
        [Min(0)] public float RidgeAmplitude;
        [Min(0)] public float ReliefMetres;
        public bool Fields;
        public Vector2 ParcelMetres=new Vector2(165,90);
        public float FieldRotation=18;
        [Min(.12f)] public float FurrowSpacing=.74f;
        public Color[] CropColors=Array.Empty<Color>();
    }

    [CreateAssetMenu(menuName = "SIMARGL/Biome Profile", fileName = "Biome_New")]
    public sealed class BiomeProfile : ScriptableObject
    {
        public UnderstoryProfile Understory;
        public LandscapeCompositionSettings Composition=new LandscapeCompositionSettings();
        public SeasonalSettings Seasonal=new SeasonalSettings();
        public TerrainSurfaceSettings Surface = new TerrainSurfaceSettings();
        public VegetationRenderingSettings Vegetation = new VegetationRenderingSettings();
        public WaterRenderingSettings Water = new WaterRenderingSettings();
        public SnowRenderingSettings Snow = new SnowRenderingSettings();
        public LandscapeLightSettings Lighting = new LandscapeLightSettings();
        public WeatherEffectsSettings Effects = new WeatherEffectsSettings();
        public HorizonSettings Horizon = new HorizonSettings();
        public string DisplayName;
        [Min(0)] public float SelectionWeight = 1f;
        public Season VisualSeason = Season.Summer;
        public TerrainShapeSettings TerrainShape = new TerrainShapeSettings();
        public List<TerrainLayerRule> TerrainLayers = new List<TerrainLayerRule>();
        public List<BiomePropRule> Props = new List<BiomePropRule>();
        public List<BiomeDetailRule> Details = new List<BiomeDetailRule>();
        public BiomeAtmosphereSettings Atmosphere = new BiomeAtmosphereSettings();
    }
}
