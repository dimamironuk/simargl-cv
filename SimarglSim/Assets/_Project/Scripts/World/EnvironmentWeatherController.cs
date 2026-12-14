using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace Simargl.World
{
    public enum WeatherPreset
    {
        ClearSunny,
        PartlyCloudy,
        Overcast,
        LightRain,
        HeavyStorm,
        Snowfall,
        DenseFog,
        GoldenHourBacklight
    }

    [DisallowMultipleComponent]
    public sealed class EnvironmentWeatherController : MonoBehaviour
    {
        [Header("Scene References")]
        public Volume globalVolume;
        public Light directionalLight;
        public Camera weatherCamera;
        public ParticleSystem rainParticles;
        public ParticleSystem snowParticles;

        [Header("Environment")]
        [Range(0f, 1f)] public float cloudDensity = 0.35f;
        [Min(0f)] public float cloudWindMultiplier = 1f;
        [Min(100f)] public float clearVisibility = 20000f;
        public bool enableVolumetricClouds = true;
        public bool enableVolumetricFog = true;

        private VolumeProfile _runtimeProfile;
        private Volume _profileOwner;
        private VolumeProfile _previousProfile;
        private Material _rainMaterial, _snowMaterial;
        private Transform _particleAnchor;
        private Transform _droneRoot;
        private ForestTerrainGenerator _terrainGenerator;
        private readonly List<Renderer> _wetRenderers = new List<Renderer>();
        private readonly Dictionary<Renderer, MaterialPropertyBlock> _propertyBlocks = new Dictionary<Renderer, MaterialPropertyBlock>();

        public Season CurrentSeason { get; private set; }
        public WeatherPreset CurrentWeather { get; private set; }
        public float CurrentWindSpeed { get; private set; }
        public float CurrentWetness { get; private set; }

        private struct WeatherSettings
        {
            public float cloudDensity;
            public float cloudShape;
            public float cloudErosion;
            public float cloudBottomAltitude;
            public float cloudAltitudeRange;
            public float fogDistance;
            public float rainRate;
            public float snowRate;
            public float windSpeed;
            public float sunLux;
            public float wetness;
            public float exposure;
            public float ambient;
            public Color sunColor;
            public Color fogColor;
            public Color cloudTint;
        }

        private GraphicsQualityProfile graphics;
        private LandscapeLightSettings lighting;
        private WeatherEffectsSettings effects;
        private float desiredWetness,desiredSnow,snowAmount,meltSeconds,windAngle;
        private Terrain weatherTerrain;

        public void Apply(Season season, WeatherPreset weather, Camera targetCamera, Transform droneRoot, ForestTerrainGenerator generator)
        {

            weatherCamera = targetCamera != null ? targetCamera : weatherCamera;
            _droneRoot = droneRoot;
            _terrainGenerator = generator != null ? generator : FindObjectOfType<ForestTerrainGenerator>();

            var biome = _terrainGenerator ? _terrainGenerator.ActiveBiome : null;
            var atmosphere = biome ? biome.Atmosphere : null;
            if (biome) season=biome.VisualSeason;
            if (atmosphere != null) weather=atmosphere.Resolve(weather);
            CurrentSeason=season;CurrentWeather=weather;
            EnsureVolume();
            EnsureSun();
            EnsureSkyComponents();
            graphics=_terrainGenerator?_terrainGenerator.GraphicsProfile:GraphicsQualityProfile.Load(0);
            lighting=biome?biome.Lighting:new LandscapeLightSettings();
            effects=biome?biome.Effects:new WeatherEffectsSettings();
            windAngle=atmosphere?.CloudDirection??35;
            if(effects.Precipitation && (weather==WeatherPreset.LightRain || weather==WeatherPreset.HeavyStorm || weather==WeatherPreset.Snowfall))EnsureParticleSystems();

            WeatherSettings settings = BuildSettings(season, weather);
            float snow = season == Season.Winter ? 1f : weather == WeatherPreset.Snowfall ? .32f : 0f;
            if(atmosphere != null)
            {
                settings.windSpeed=Mathf.Max(0,atmosphere.WindStrength*Mathf.Max(1,settings.windSpeed/4));
                settings.wetness=Mathf.Clamp01(Mathf.Max(atmosphere.Wetness,settings.wetness*atmosphere.WeatherWetnessInfluence));
                snow=Mathf.Clamp01(Mathf.Max(atmosphere.SnowCoverage,weather==WeatherPreset.Snowfall ? .65f*atmosphere.WeatherSnowInfluence : 0));
            }
            CurrentWindSpeed = settings.windSpeed;
            settings.sunLux*=lighting.SunMultiplier;
            settings.cloudDensity=Mathf.Clamp01(settings.cloudDensity*lighting.CloudDensity);
            if(!effects.Precipitation)settings.rainRate=settings.snowRate=0;
            if(biome && season==Season.Winter)snow=Mathf.Max(snow,biome.Seasonal.WinterSnow);
            if(biome && !biome.Snow.Enabled){snow=0;settings.snowRate=0;}
            desiredWetness=settings.wetness;
            desiredSnow=snow;
            meltSeconds=biome?biome.Snow.MeltSeconds:15;
            var terrain=_terrainGenerator?_terrainGenerator.ActiveTerrain:null;
            if(!terrain || weatherTerrain!=terrain)
            {
                weatherTerrain=terrain;
                CurrentWetness=desiredWetness;
                snowAmount=snow;
            }
            if(terrain && terrain.TryGetComponent<LandscapeSurface>(out var surface))surface.Apply(graphics);
            if(terrain && terrain.TryGetComponent<LandscapeWater>(out var water))water.Weather(graphics,settings.windSpeed,windAngle,settings.rainRate>0);
            Shader.SetGlobalVector("_LandscapeGust",new Vector4(effects.GustStrength,effects.GustFrequency,effects.Turbulence,biome?biome.Vegetation.Response:1));
            Shader.SetGlobalFloat("_LandscapeVariation",biome?biome.Vegetation.ColorVariation:.15f);
            Shader.SetGlobalVector("_LandscapeRain",new Vector4(effects.PuddleStrength,graphics.RippleDistance,settings.rainRate,0));
            cloudDensity = settings.cloudDensity;

            ConfigureSky(season, weather, settings);
            ConfigureFog(settings);
            ConfigureExposure(settings);
            ConfigureClouds(settings,atmosphere);
            ConfigureSun(season, weather, settings);
            ConfigureParticles(settings);
            LandscapeLighting.Apply(_runtimeProfile,settings.sunLux,settings.fogDistance,settings.cloudDensity,graphics,biome,enableVolumetricFog);
            Shader.SetGlobalFloat("_SIMARGL_Snow",snowAmount);

            if (_terrainGenerator != null)
                _terrainGenerator.ApplyWeatherSurface(settings.wetness,snow);
            ApplyDroneWetness(settings.wetness);
            RenderSettings.ambientIntensity = settings.ambient;
            Shader.SetGlobalFloat("_SIMARGL_Wetness", CurrentWetness);
            Shader.SetGlobalFloat("_SIMARGL_WindSpeed", settings.windSpeed);
            float direction=(atmosphere != null ? atmosphere.CloudDirection : 35f)*Mathf.Deg2Rad;
            Shader.SetGlobalVector("_SIMARGL_WindDirection", new Vector4(Mathf.Cos(direction),0,Mathf.Sin(direction),settings.windSpeed));
            if(atmosphere != null) Shader.SetGlobalColor("_SIMARGL_Palette",atmosphere.VegetationTint);
        }

        public void ApplyCaptureTime(int phase, Camera camera, System.Random rng)
        {
            if (!directionalLight) return;
            float[] pitches = { 8f, 52f, 18f, 5f, -24f };
            float[] multipliers = { .48f, 1f, .75f, .3f, .001f };
            phase = Mathf.Clamp(phase,0,pitches.Length-1);
            float yaw = phase == 2 && camera ? camera.transform.eulerAngles.y + 180f : (float)rng.NextDouble()*360f;
            directionalLight.transform.rotation = Quaternion.Euler(pitches[phase],yaw,0);
            float intensity = directionalLight.intensity * multipliers[phase];
            directionalLight.intensity = intensity;
            var data = EnsureHdAdditionalLightData(directionalLight);
            if (data != null) SetMember(data,"intensity",intensity);
            if (phase == 4)
            {
                RenderSettings.ambientIntensity *= .05f;
                var exposure = GetVolumeComponent("Exposure");
                if (exposure != null)
                {
                    SetEnumParameter(exposure,"mode","Fixed");
                    SetParameter(exposure,"fixedExposure",8f);
                }
            }
        }

        public void SetWeatherAnchor(Camera targetCamera, Transform droneRoot)
        {
            weatherCamera = targetCamera;
            _droneRoot = droneRoot;
            EnsureParticleSystems();
        }

        private void EnsureVolume()
        {
            if (globalVolume == null)
            {
                Volume[] volumes = FindObjectsOfType<Volume>(true);
                for (int i = 0; i < volumes.Length; i++)
                {
                    if (volumes[i] != null && volumes[i].isActiveAndEnabled && volumes[i].isGlobal &&
                        volumes[i].gameObject.scene == gameObject.scene)
                    {
                        globalVolume = volumes[i];
                        break;
                    }
                }
            }

            if (globalVolume == null)
            {
                GameObject volumeObject = new GameObject("SIMARGL_GlobalVolume");
                volumeObject.transform.SetParent(transform, false);
                globalVolume = volumeObject.AddComponent<Volume>();
                globalVolume.isGlobal = true;
                globalVolume.priority = 100f;
            }

            if (_profileOwner != globalVolume || _runtimeProfile == null)
            {
                ReleaseWeatherProfile();
                _profileOwner = globalVolume;
                _previousProfile = globalVolume.HasInstantiatedProfile() ? globalVolume.profile : null;
                var source = _previousProfile != null ? _previousProfile : globalVolume.sharedProfile;
                _runtimeProfile = ScriptableObject.CreateInstance<VolumeProfile>();
                _runtimeProfile.name = "SIMARGL_Runtime_HDRP_Profile";
                _runtimeProfile.hideFlags = HideFlags.DontSave;
                if (source != null)
                {
                    foreach (var component in source.components)
                        if (component != null)
                            _runtimeProfile.components.Add(Instantiate(component));
                }
                globalVolume.profile = _runtimeProfile;
            }

            globalVolume.isGlobal = true;
            globalVolume.priority = Mathf.Max(globalVolume.priority, 100f);
            globalVolume.weight = 1f;
        }

        private void EnsureSun()
        {
            if (directionalLight == null || directionalLight.type != LightType.Directional)
                directionalLight = RenderSettings.sun != null && RenderSettings.sun.type == LightType.Directional
                    && RenderSettings.sun.isActiveAndEnabled ? RenderSettings.sun : null;

            if (directionalLight == null)
            {
                Light[] lights = FindObjectsOfType<Light>(true);
                for (int i = 0; i < lights.Length; i++)
                {
                    if (lights[i] != null && lights[i].isActiveAndEnabled && lights[i].type == LightType.Directional)
                    {
                        directionalLight = lights[i];
                        break;
                    }
                }
            }

            if (directionalLight == null)
            {
                GameObject sunObject = new GameObject("SIMARGL_DirectionalSun");
                sunObject.transform.SetParent(transform, false);
                directionalLight = sunObject.AddComponent<Light>();
                directionalLight.type = LightType.Directional;
            }

            directionalLight.type = LightType.Directional;
            directionalLight.shadows = LightShadows.Soft;
            directionalLight.shadowStrength = 0.8f;
            RenderSettings.sun = directionalLight;
            EnsureHdAdditionalLightData(directionalLight);
        }

        private void EnsureSkyComponents()
        {
            EnsureVolumeComponent("UnityEngine.Rendering.HighDefinition.VisualEnvironment");
            EnsureVolumeComponent("UnityEngine.Rendering.HighDefinition.PhysicallyBasedSky");
            EnsureVolumeComponent("UnityEngine.Rendering.HighDefinition.VolumetricClouds");
            EnsureVolumeComponent("UnityEngine.Rendering.HighDefinition.Fog");
            EnsureVolumeComponent("UnityEngine.Rendering.HighDefinition.Exposure");
        }

        private VolumeComponent EnsureVolumeComponent(string fullTypeName)
        {
            if (_runtimeProfile == null)
                return null;

            Type type = FindLoadedType(fullTypeName);
            if (type == null || !typeof(VolumeComponent).IsAssignableFrom(type))
                return null;

            for (int i = 0; i < _runtimeProfile.components.Count; i++)
            {
                VolumeComponent existing = _runtimeProfile.components[i];
                if (existing != null && existing.GetType() == type)
                {
                    existing.active = true;
                    return existing;
                }
            }

            MethodInfo addMethod = typeof(VolumeProfile).GetMethod("Add", BindingFlags.Instance | BindingFlags.Public, null, new[] { typeof(Type), typeof(bool) }, null);
            VolumeComponent added = null;
            if (addMethod != null)
            {
                try
                {
                    added = addMethod.Invoke(_runtimeProfile, new object[] { type, false }) as VolumeComponent;
                }
                catch (Exception exception)
                {
                    Debug.LogWarning("[SIMARGL] Не вдалося додати HDRP override " + type.Name + ": " + exception.Message, this);
                }
            }

            if (added == null)
            {
                added = ScriptableObject.CreateInstance(type) as VolumeComponent;
                if (added != null)
                    _runtimeProfile.components.Add(added);
            }

            if (added != null)
            {
                added.active = true;
                added.hideFlags = HideFlags.DontSave;
            }

            return added;
        }

        private void ConfigureSky(Season season, WeatherPreset weather, WeatherSettings settings)
        {
            VolumeComponent visualEnvironment = GetVolumeComponent("VisualEnvironment");
            if (visualEnvironment != null)
            {
                SetEnumParameter(visualEnvironment, "skyType", "PhysicallyBased");

                SetParameter(visualEnvironment, "cloudType", 0);
                SetEnumParameter(visualEnvironment, "fogType", enableVolumetricFog ? "Volumetric" : "Exponential");
            }

            VolumeComponent sky = GetVolumeComponent("PhysicallyBasedSky");
            if (sky != null)
            {
                SetParameter(sky, "groundTint", SeasonGroundTint(season));
                SetParameter(sky, "groundColor", SeasonGroundTint(season));
                SetParameter(sky, "aerosolDensity", weather == WeatherPreset.HeavyStorm ? 0.085f : weather == WeatherPreset.DenseFog ? 0.12f : 0.012f);
                SetParameter(sky, "aerosolAnisotropy", 0.35f);
                SetParameter(sky, "planetaryRadius", 6378000f);
                SetParameter(sky, "seaLevel", 0f);
                SetParameter(sky, "colorSaturation", 1f);
                SetParameter(sky, "alphaMultiplier", 1f);
                SetParameter(sky, "spaceRotation", 0f);
            }
        }

        private void ConfigureFog(WeatherSettings settings)
        {
            VolumeComponent fog = GetVolumeComponent("Fog");
            if (fog == null)
                return;

            fog.active = true;
            SetParameter(fog, "enabled", true);
            SetParameter(fog, "color", settings.fogColor);
            SetParameter(fog, "albedo", settings.fogColor);
            SetParameter(fog, "meanFreePath", Mathf.Max(30f, settings.fogDistance));
            SetParameter(fog, "baseHeight", 50f);
            SetParameter(fog, "maximumHeight", 450f);
            SetParameter(fog, "maxFogDistance", settings.fogDistance);
            SetParameter(fog, "depthExtent", Mathf.Clamp(settings.fogDistance * 0.45f, 50f, 5000f));
            SetParameter(fog, "anisotropy", 0.35f);
            SetParameter(fog, "enableVolumetricFog", enableVolumetricFog);
            SetParameter(fog, "volumetricFogDistance", Mathf.Clamp(settings.fogDistance, 50f, 5000f));
        }

        private void ConfigureExposure(WeatherSettings settings)
        {
            VolumeComponent exposure = GetVolumeComponent("Exposure");
            if (exposure == null)
                return;

            exposure.active = true;
            SetEnumParameter(exposure, "mode", "Automatic");
            SetParameter(exposure, "compensation", settings.exposure);
            SetParameter(exposure, "fixedExposure", settings.exposure);
            SetParameter(exposure, "limitMin", -8f);
            SetParameter(exposure, "limitMax", 16f);
        }

        private void ConfigureClouds(WeatherSettings settings,BiomeAtmosphereSettings atmosphere)
        {
            if(!(_runtimeProfile.TryGet<VolumetricClouds>(out var clouds)))return;
            clouds.active=true;
            clouds.enable.Override(enableVolumetricClouds && settings.cloudDensity>.01f);
            clouds.localClouds.Override(false);
            clouds.cloudControl.Override(VolumetricClouds.CloudControl.Simple);
            clouds.cloudPreset=VolumetricClouds.CloudPresets.Custom;
            SetEnumParameter(clouds,"m_CloudPreset","Custom");
            clouds.densityMultiplier.Override(Mathf.Lerp(.16f,.44f,settings.cloudDensity));
            clouds.shapeFactor.Override(Mathf.Lerp(.96f,.56f,Mathf.InverseLerp(.38f,1,settings.cloudDensity)));
            clouds.erosionFactor.Override(Mathf.Lerp(.87f,.53f,settings.cloudDensity));
            clouds.shapeScale.Override(5.85f);
            clouds.erosionScale.Override(139f);
            clouds.powderEffectIntensity.Override(.37f);
            clouds.erosionOcclusion.Override(.31f);
            clouds.multiScattering.Override(.57f);
            clouds.bottomAltitude.Override(settings.cloudBottomAltitude);
            clouds.altitudeRange.Override(settings.cloudAltitudeRange);
            float speed=cloudWindMultiplier*(atmosphere!=null?atmosphere.CloudSpeed*settings.windSpeed/3:settings.windSpeed*3.6f);
            clouds.globalWindSpeed.Override(new WindParameter.WindParamaterValue{mode=WindParameter.WindOverrideMode.Custom,customValue=speed});
            clouds.orientation.Override(new WindParameter.WindParamaterValue{mode=WindParameter.WindOverrideMode.Custom,customValue=windAngle});
            clouds.shapeSpeedMultiplier.Override(1);
            clouds.erosionSpeedMultiplier.Override(.72f);
            clouds.numPrimarySteps.Override(graphics.CloudSteps);
            clouds.numLightSteps.Override(graphics.CloudSteps>=80?8:graphics.CloudSteps<40?3:5);
            clouds.shadows.Override(graphics.CloudShadows && lighting.CloudShadow>0);
            clouds.shadowResolution.Override(VolumetricClouds.CloudShadowResolution.Medium256);
            clouds.shadowDistance.Override(1300);
            clouds.shadowOpacity.Override(lighting.CloudShadow);
            clouds.shadowPlaneHeightOffset.Override(weatherTerrain?weatherTerrain.terrainData.size.y*.25f:0);
            clouds.temporalAccumulationFactor.Override(.89f);
        }

        private void ConfigureSun(Season season, WeatherPreset weather, WeatherSettings settings)
        {
            if (directionalLight == null)
                return;

            float seasonalPitch = season == Season.Winter ? 29f : season == Season.Spring ? 39f : season == Season.Autumn ? 39f : 58f;
            float pitch = weather == WeatherPreset.GoldenHourBacklight ? 7f : weather == WeatherPreset.HeavyStorm ? 34f : weather == WeatherPreset.DenseFog ? 27f : seasonalPitch;
            float yaw = 125f;
            if(lighting.OverrideSun){pitch=lighting.ElevationAzimuth.x;yaw=lighting.ElevationAzimuth.y;}
            directionalLight.transform.rotation = Quaternion.Euler(pitch, yaw, 0f);
            directionalLight.useColorTemperature = false;
            directionalLight.color = settings.sunColor;
            directionalLight.intensity = settings.sunLux;
            directionalLight.shadows = LightShadows.Soft;
            directionalLight.shadowStrength = settings.rainRate > 0 || settings.snowRate > 0 ||
                weather == WeatherPreset.Overcast ? .32f : season == Season.Winter ? .58f : .82f;

            Component hdData = EnsureHdAdditionalLightData(directionalLight);
            if (hdData != null)
            {
                if (hdData is UnityEngine.Rendering.HighDefinition.HDAdditionalLightData light)
                {
                    light.useContactShadow.useOverride = true;
                    light.useContactShadow.@override = graphics.ContactShadows;
                    light.SetShadowResolution(graphics.ShadowResolution);
                }
                SetEnumMember(hdData, "lightUnit", "Lux");
                SetMember(hdData, "intensity", settings.sunLux);
                SetMember(hdData, "shadowDimmer", directionalLight.shadowStrength);
                SetMember(hdData, "volumetricDimmer", weather == WeatherPreset.DenseFog ? 1f : 0.65f);
                SetMember(hdData, "affectVolumetric", true);
            }
        }

        private void EnsureParticleSystems()
        {
            Transform target = weatherCamera != null ? weatherCamera.transform : transform;
            if (_particleAnchor != target)
            {
                _particleAnchor = target;
                if (rainParticles != null)
                    rainParticles.transform.SetParent(target, false);
                if (snowParticles != null)
                    snowParticles.transform.SetParent(target, false);
            }

            if (rainParticles == null)
            {
                ParticleSystem[] systems = FindObjectsOfType<ParticleSystem>(true);
                for (int i = 0; i < systems.Length; i++)
                {
                    if (systems[i] != null && systems[i].name.IndexOf("rain", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        rainParticles = systems[i];
                        break;
                    }
                }
            }
            if (snowParticles == null)
            {
                ParticleSystem[] systems = FindObjectsOfType<ParticleSystem>(true);
                for (int i = 0; i < systems.Length; i++)
                {
                    if (systems[i] != null && (systems[i].name.IndexOf("snow", StringComparison.OrdinalIgnoreCase) >= 0 || systems[i].name.IndexOf("snowfall", StringComparison.OrdinalIgnoreCase) >= 0))
                    {
                        snowParticles = systems[i];
                        break;
                    }
                }
            }
            if (rainParticles == null)
                rainParticles = CreateParticleSystem("SIMARGL_Rain", target, true);
            if (snowParticles == null)
                snowParticles = CreateParticleSystem("SIMARGL_Snowfall", target, false);
        }

        private ParticleSystem CreateParticleSystem(string systemName, Transform parent, bool rain)
        {
            GameObject particleObject = new GameObject(systemName);
            particleObject.transform.SetParent(parent, false);
            particleObject.transform.localPosition = new Vector3(0f, 15f, 0f);
            particleObject.transform.localRotation = Quaternion.identity;
            ParticleSystem particleSystem = particleObject.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = particleSystem.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = rain ? 1.6f : 7.5f;
            main.startSpeed = 0f;
            main.startSize = rain ? new ParticleSystem.MinMaxCurve(.018f,.032f) : new ParticleSystem.MinMaxCurve(.032f,.085f);
            main.startColor = rain ? new Color(0.68f, 0.78f, 0.9f, 0.55f) : new Color(0.92f, 0.96f, 1f, 0.82f);
            main.gravityModifier = rain ? 0.08f : 0.06f;
            main.maxParticles = rain ? 16000 : 6000;

            ParticleSystem.EmissionModule emission = particleSystem.emission;
            emission.enabled = false;
            emission.rateOverTime = rain ? 1400f : 520f;

            ParticleSystem.ShapeModule shape = particleSystem.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = rain ? new Vector3(33f, 5f, 33f) : new Vector3(55f, 10f, 55f);
            shape.position = Vector3.zero;

            ParticleSystemRenderer renderer = particleObject.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = rain ? ParticleSystemRenderMode.Stretch : ParticleSystemRenderMode.Billboard;
            if (!rain)
            {
                var turbulence = particleSystem.noise;
                turbulence.enabled = true;
                turbulence.strength = .49f;
                turbulence.frequency = .26f;
                turbulence.scrollSpeed = .31f;
                turbulence.quality = ParticleSystemNoiseQuality.Medium;
            }
            renderer.lengthScale = rain ? 2.8f : 1f;
            renderer.velocityScale = rain ? .009f : 0f;
            renderer.maxParticleSize = rain ? .024f : .014f;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.sharedMaterial = GetParticleMaterial(rain);
            particleObject.SetActive(true);
            return particleSystem;
        }

        private Material GetParticleMaterial(bool rain)
        {
            var cached = rain ? _rainMaterial : _snowMaterial;
            if (cached) return cached;
            var precipitation = Resources.Load<Shader>("Precipitation");
            if (precipitation && precipitation.isSupported)
            {
                var lit = new Material(precipitation) { name=rain ? "Mist rain" : "Drifting snow" };
                lit.SetFloat("_Snow",rain ? 0 : 1);
                if (rain) _rainMaterial = lit;
                else _snowMaterial = lit;
                return lit;
            }
            var shader = Shader.Find("HDRP/Unlit");
            if (!shader) return null;
            var material = new Material(shader) { name = rain ? "Fine rain" : "Soft snow" };
            var mask = new Texture2D(32,32,TextureFormat.RGBA32,true) { wrapMode=TextureWrapMode.Clamp };
            for (int y = 0; y < 32; y++)
                for (int x = 0; x < 32; x++)
                {
                    float u = (x-15.5f)/15.5f, v = (y-15.5f)/15.5f;
                    float a = Mathf.Clamp01(1-u*u-v*v);
                    mask.SetPixel(x,y,new Color(1,1,1, rain ? a*a : Mathf.Sqrt(a)));
                }
            mask.Apply(true,true);
            material.SetFloat("_SurfaceType",1);
            material.SetFloat("_BlendMode",0);
            material.SetFloat("_ZWrite",0);
            material.SetTexture("_UnlitColorMap",mask);
            material.SetColor("_UnlitColor",rain ? new Color(.64f,.76f,.88f,.44f) : new Color(.9f,.94f,1,.76f));
            UnityEngine.Rendering.HighDefinition.HDMaterial.ValidateMaterial(material);
            if (rain) _rainMaterial = material;
            else _snowMaterial = material;
            return material;
        }

        private void SetFallVelocity(ParticleSystem system, float wind, float speed)
        {
            var velocity = system.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.World;
            velocity.x = wind * .4f*Mathf.Cos(windAngle*Mathf.Deg2Rad);
            velocity.y = -speed;
            velocity.z = wind * .4f*Mathf.Sin(windAngle*Mathf.Deg2Rad);
        }

        private void LateUpdate()
        {
            if(effects!=null && (desiredWetness!=CurrentWetness || desiredSnow!=snowAmount))
            {
                float seconds=desiredWetness>CurrentWetness?effects.WetSeconds:effects.DrySeconds;
                CurrentWetness=Mathf.MoveTowards(CurrentWetness,desiredWetness,Time.deltaTime/Mathf.Max(.1f,seconds));
                snowAmount=Mathf.MoveTowards(snowAmount,desiredSnow,Time.deltaTime/Mathf.Max(.1f,meltSeconds));
                Shader.SetGlobalFloat("_SIMARGL_Wetness",CurrentWetness);
                Shader.SetGlobalFloat("_SIMARGL_Snow",snowAmount);
            }
            if (!weatherCamera) return;
            if (rainParticles && rainParticles.isPlaying)
                rainParticles.transform.SetPositionAndRotation(weatherCamera.transform.position+Vector3.up*13,Quaternion.identity);
            if (snowParticles && snowParticles.isPlaying)
                snowParticles.transform.SetPositionAndRotation(weatherCamera.transform.position+Vector3.up*10,Quaternion.identity);
        }

        private void ConfigureParticles(WeatherSettings settings)
        {
            if (rainParticles != null)
            {
                ParticleSystem.EmissionModule rainEmission = rainParticles.emission;
                bool rainEnabled = settings.rainRate > 0f;
                rainEmission.enabled = rainEnabled;
                rainEmission.rateOverTime = settings.rainRate;
                ParticleSystem.MainModule rainMain = rainParticles.main;
                rainMain.startSpeed = 0f;
                SetFallVelocity(rainParticles, settings.windSpeed, settings.windSpeed > 12f ? 27f : 20f);
                rainParticles.transform.localPosition = new Vector3(0f, 14f, 0f);
                if (rainEnabled && !rainParticles.isPlaying)
                    rainParticles.Play(true);
                else if (!rainEnabled && rainParticles.isPlaying)
                    rainParticles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }

            if (snowParticles != null)
            {
                ParticleSystem.EmissionModule snowEmission = snowParticles.emission;
                bool snowEnabled = settings.snowRate > 0f;
                snowEmission.enabled = snowEnabled;
                snowEmission.rateOverTime = settings.snowRate;
                ParticleSystem.MainModule snowMain = snowParticles.main;
                snowMain.startSpeed = 0f;
                SetFallVelocity(snowParticles, settings.windSpeed, Mathf.Clamp(1.5f + settings.windSpeed * 0.07f, 1.5f, 5f));
                snowParticles.transform.localPosition = new Vector3(0f, 10f, 0f);
                if (snowEnabled && !snowParticles.isPlaying)
                    snowParticles.Play(true);
                else if (!snowEnabled && snowParticles.isPlaying)
                    snowParticles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }
        }

        private void ApplyDroneWetness(float wetness)
        {
            if (_droneRoot == null)
                return;

            _wetRenderers.Clear();
            _droneRoot.GetComponentsInChildren(true, _wetRenderers);
            for (int i = 0; i < _wetRenderers.Count; i++)
            {
                Renderer renderer = _wetRenderers[i];
                if (renderer == null)
                    continue;

                MaterialPropertyBlock block;
                if (!_propertyBlocks.TryGetValue(renderer, out block))
                {
                    block = new MaterialPropertyBlock();
                    _propertyBlocks.Add(renderer, block);
                }
                renderer.GetPropertyBlock(block);
                block.SetFloat("_Smoothness", Mathf.Lerp(0.18f, 0.88f, wetness));
                block.SetFloat("_Wetness", wetness);
                renderer.SetPropertyBlock(block);
            }
        }

        private WeatherSettings BuildSettings(Season season, WeatherPreset weather)
        {
            WeatherSettings s = new WeatherSettings();
            s.cloudDensity = 0.18f;
            s.cloudShape = 0.55f;
            s.cloudErosion = 0.42f;
            s.cloudBottomAltitude = 1800f;
            s.cloudAltitudeRange = 2500f;
            s.fogDistance = clearVisibility;
            s.rainRate = 0f;
            s.snowRate = 0f;
            s.windSpeed = 2.5f;
            s.sunLux = 100000f;
            s.wetness = season == Season.Spring ? 0.18f : 0.05f;
            s.exposure = 0f;
            s.ambient = 1f;
            s.sunColor = season == Season.Winter ? new Color(.99f,.98f,.96f) : new Color(1,.975f,.93f);
            s.fogColor = season == Season.Winter ? new Color(.78f,.81f,.85f) : new Color(0.72f, 0.79f, 0.88f);
            s.cloudTint = Color.white;

            switch (weather)
            {
                case WeatherPreset.ClearSunny:
                    s.cloudDensity = 0.12f;
                    s.cloudShape = 0.28f;
                    s.cloudErosion = 0.72f;
                    s.fogDistance = 4200f;
                    s.sunLux = 100000f;
                    s.wetness = Mathf.Max(s.wetness, 0.1f);
                    s.exposure = 0.25f;
                    s.ambient = 1.1f;
                    break;
                case WeatherPreset.PartlyCloudy:
                    s.cloudDensity = 0.48f;
                    s.cloudShape = 0.56f;
                    s.cloudErosion = 0.52f;
                    s.fogDistance = 12500f;
                    s.sunLux = 76000f;
                    s.wetness = 0.12f;
                    s.exposure = 0.05f;
                    s.ambient = 1f;
                    break;
                case WeatherPreset.Overcast:
                    s.cloudDensity = 0.92f;
                    s.cloudShape = 0.86f;
                    s.cloudErosion = 0.25f;
                    s.fogDistance = 5200f;
                    s.sunLux = 28000f;
                    s.sunColor = new Color(0.72f, 0.79f, 0.9f);
                    s.cloudTint = new Color(0.58f, 0.63f, 0.72f);
                    s.exposure = -0.35f;
                    s.ambient = 0.82f;
                    break;
                case WeatherPreset.LightRain:
                    s.cloudDensity = 0.82f;
                    s.cloudShape = .94f;
                    s.cloudErosion = 0.3f;
                    s.fogDistance = 1170f;
                    s.rainRate = 4350f;
                    s.windSpeed = 8f;
                    s.sunLux = 24000f;
                    s.wetness = 0.66f;
                    s.cloudTint = new Color(0.48f, 0.54f, 0.64f);
                    s.fogColor = new Color(0.57f, 0.64f, 0.72f);
                    s.exposure = -.12f;
                    s.ambient = 0.7f;
                    break;
                case WeatherPreset.HeavyStorm:
                    s.cloudDensity = 1f;
                    s.cloudShape = 1f;
                    s.cloudErosion = 0.12f;
                    s.fogDistance = 640f;
                    s.rainRate = 7800f;
                    s.windSpeed = 24f;
                    s.sunLux = 10500f;
                    s.wetness = 1f;
                    s.sunColor = new Color(.69f,.74f,.79f);
                    s.cloudTint = new Color(0.28f, 0.33f, 0.42f);
                    s.fogColor = new Color(0.38f, 0.43f, 0.52f);
                    s.exposure = -1f;
                    s.ambient = 0.48f;
                    break;
                case WeatherPreset.Snowfall:
                    s.cloudDensity = 0.88f;
                    s.cloudShape = 0.78f;
                    s.cloudErosion = 0.32f;
                    s.cloudBottomAltitude = 850f;
                    s.cloudAltitudeRange = 1250f;
                    s.fogDistance = 950f;
                    s.snowRate = 1650f;
                    s.windSpeed = 7f;
                    s.sunLux = 26000f;
                    s.wetness = 0.25f;
                    s.sunColor = new Color(0.73f, 0.83f, 1f);
                    s.cloudTint = new Color(0.62f, 0.7f, 0.82f);
                    s.fogColor = new Color(0.72f, 0.79f, 0.9f);
                    s.exposure = .2f;
                    s.ambient = 0.74f;
                    break;
                case WeatherPreset.DenseFog:
                    s.cloudDensity = 0.64f;
                    s.cloudShape = 0.62f;
                    s.cloudErosion = 0.2f;
                    s.fogDistance = 75f;
                    s.windSpeed = 1.1f;
                    s.sunLux = 14500f;
                    s.wetness = 0.32f;
                    s.sunColor = new Color(0.66f, 0.72f, 0.8f);
                    s.cloudTint = new Color(0.59f, 0.65f, 0.72f);
                    s.fogColor = new Color(0.68f, 0.72f, 0.78f);
                    s.exposure = -0.5f;
                    s.ambient = 0.62f;
                    break;
                case WeatherPreset.GoldenHourBacklight:
                    s.cloudDensity = 0.2f;
                    s.cloudShape = 0.35f;
                    s.cloudErosion = 0.66f;
                    s.fogDistance = 9000f;
                    s.windSpeed = 2f;
                    s.sunLux = 58000f;
                    s.sunColor = new Color(1f, 0.63f, 0.32f);
                    s.cloudTint = new Color(1f, 0.72f, 0.48f);
                    s.fogColor = new Color(0.86f, 0.62f, 0.48f);
                    s.wetness = 0.08f;
                    s.exposure = 0.15f;
                    s.ambient = 0.9f;
                    break;
            }

            if (season == Season.Winter)
            {
                s.fogDistance = Mathf.Min(2400f,s.fogDistance);
                s.sunColor=Color.Lerp(s.sunColor,new Color(.97f,.975f,.99f),.32f);
            }
            return s;
        }

        private static Color SeasonGroundTint(Season season)
        {
            switch (season)
            {
                case Season.Spring:
                    return new Color(0.73f, 0.86f, 0.65f);
                case Season.Autumn:
                    return new Color(0.72f, 0.57f, 0.39f);
                case Season.Winter:
                    return new Color(0.72f, 0.79f, 0.9f);
                default:
                    return new Color(0.8f, 0.86f, 0.72f);
            }
        }

        private VolumeComponent GetVolumeComponent(string shortName)
        {
            if (_runtimeProfile == null)
                return null;

            for (int i = 0; i < _runtimeProfile.components.Count; i++)
            {
                VolumeComponent component = _runtimeProfile.components[i];
                if (component != null && component.GetType().Name == shortName)
                    return component;
            }
            return null;
        }

        private static Component EnsureHdAdditionalLightData(Light light)
        {
            if (light == null)
                return null;
            Type type = FindLoadedType("UnityEngine.Rendering.HighDefinition.HDAdditionalLightData");
            if (type == null || !typeof(Component).IsAssignableFrom(type))
                return null;
            Component existing = light.GetComponent(type);
            return existing != null ? existing : light.gameObject.AddComponent(type);
        }

        private static Type FindLoadedType(string fullName)
        {
            Type type = Type.GetType(fullName + ", Unity.RenderPipelines.HighDefinition.Runtime");
            if (type != null)
                return type;
            Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < assemblies.Length; i++)
            {
                type = assemblies[i].GetType(fullName, false);
                if (type != null)
                    return type;
            }
            return null;
        }

        private static void SetParameter(VolumeComponent component, string name, object value)
        {
            if (component == null)
                return;
            object parameter = GetMemberValue(component, name);
            if (parameter == null)
                return;

            Type parameterType = parameter.GetType();
            PropertyInfo overrideProperty = parameterType.GetProperty("overrideState", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (overrideProperty != null && overrideProperty.CanWrite)
                overrideProperty.SetValue(parameter, true, null);
            else
            {
                FieldInfo overrideField = parameterType.GetField("overrideState", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (overrideField != null)
                    overrideField.SetValue(parameter, true);
            }

            PropertyInfo valueProperty = parameterType.GetProperty("value", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (valueProperty != null && valueProperty.CanWrite)
            {
                object converted = ConvertValue(value, valueProperty.PropertyType);
                if (converted != null || !valueProperty.PropertyType.IsValueType)
                    valueProperty.SetValue(parameter, converted, null);
                return;
            }

            FieldInfo valueField = parameterType.GetField("value", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (valueField != null)
            {
                object converted = ConvertValue(value, valueField.FieldType);
                if (converted != null || !valueField.FieldType.IsValueType)
                    valueField.SetValue(parameter, converted);
            }
        }

        private static void SetEnumParameter(VolumeComponent component, string name, string preferredValue)
        {
            if (component == null)
                return;
            object parameter = GetMemberValue(component, name);
            if (parameter == null)
                return;
            PropertyInfo valueProperty = parameter.GetType().GetProperty("value", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (valueProperty == null || !valueProperty.CanWrite || !valueProperty.PropertyType.IsEnum)
                return;
            object enumValue = FindEnumValue(valueProperty.PropertyType, preferredValue);
            if (enumValue == null)
                return;
            SetOverrideState(parameter);
            valueProperty.SetValue(parameter, enumValue, null);
        }

        private static void SetOverrideState(object parameter)
        {
            if (parameter == null)
                return;
            Type type = parameter.GetType();
            PropertyInfo property = type.GetProperty("overrideState", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (property != null && property.CanWrite)
                property.SetValue(parameter, true, null);
        }

        private static object GetMemberValue(object target, string name)
        {
            if (target == null)
                return null;
            FieldInfo field = FindField(target.GetType(), name);
            if (field != null)
                return field.GetValue(target);
            PropertyInfo property = FindProperty(target.GetType(), name);
            return property != null && property.CanRead ? property.GetValue(target, null) : null;
        }

        private static void SetMember(object target, string name, object value)
        {
            if (target == null)
                return;
            FieldInfo field = FindField(target.GetType(), name);
            if (field != null)
            {
                object converted = ConvertValue(value, field.FieldType);
                if (converted != null || !field.FieldType.IsValueType)
                    field.SetValue(target, converted);
                return;
            }
            PropertyInfo property = FindProperty(target.GetType(), name);
            if (property != null && property.CanWrite)
            {
                object converted = ConvertValue(value, property.PropertyType);
                if (converted != null || !property.PropertyType.IsValueType)
                    property.SetValue(target, converted, null);
            }
        }

        private static void SetEnumMember(object target, string name, string preferredValue)
        {
            if (target == null)
                return;
            FieldInfo field = FindField(target.GetType(), name);
            if (field != null && field.FieldType.IsEnum)
            {
                object fieldEnum = FindEnumValue(field.FieldType, preferredValue);
                if (fieldEnum != null)
                    field.SetValue(target, fieldEnum);
                return;
            }
            PropertyInfo property = FindProperty(target.GetType(), name);
            if (property != null && property.CanWrite && property.PropertyType.IsEnum)
            {
                object propertyEnum = FindEnumValue(property.PropertyType, preferredValue);
                if (propertyEnum != null)
                    property.SetValue(target, propertyEnum, null);
            }
        }

        private static FieldInfo FindField(Type type, string name)
        {
            while (type != null)
            {
                FieldInfo field = type.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                if (field != null)
                    return field;
                type = type.BaseType;
            }
            return null;
        }

        private static PropertyInfo FindProperty(Type type, string name)
        {
            while (type != null)
            {
                PropertyInfo property = type.GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                if (property != null)
                    return property;
                type = type.BaseType;
            }
            return null;
        }

        private static object ConvertValue(object value, Type destinationType)
        {
            if (value == null)
                return null;
            if (destinationType.IsAssignableFrom(value.GetType()))
                return value;
            if (destinationType.IsEnum)
                return FindEnumValue(destinationType, value.ToString());
            try
            {
                return Convert.ChangeType(value, destinationType);
            }
            catch
            {
                return null;
            }
        }

        private static object FindEnumValue(Type enumType, string preferredValue)
        {
            if (enumType == null || !enumType.IsEnum)
                return null;
            string[] names = Enum.GetNames(enumType);
            for (int i = 0; i < names.Length; i++)
            {
                if (string.Equals(names[i], preferredValue, StringComparison.OrdinalIgnoreCase))
                    return Enum.Parse(enumType, names[i]);
            }
            for (int i = 0; i < names.Length; i++)
            {
                if (names[i].IndexOf(preferredValue, StringComparison.OrdinalIgnoreCase) >= 0)
                    return Enum.Parse(enumType, names[i]);
            }
            return null;
        }

        private void ReleaseWeatherProfile()
        {
            if (_runtimeProfile == null)
                return;

            if (_profileOwner != null && _profileOwner.HasInstantiatedProfile() && _profileOwner.profile == _runtimeProfile)
                _profileOwner.profile = _previousProfile;
            foreach (var component in _runtimeProfile.components)
            {
                if (component == null) continue;
                if (Application.isPlaying) Destroy(component);
                else DestroyImmediate(component);
            }
            _runtimeProfile.components.Clear();
            if (Application.isPlaying) Destroy(_runtimeProfile);
            else DestroyImmediate(_runtimeProfile);
            _runtimeProfile = null;
            _profileOwner = null;
            _previousProfile = null;
        }

        private void OnDestroy()
        {
            ReleaseWeatherProfile();
            foreach (var material in new[] { _rainMaterial, _snowMaterial })
            {
                if (!material) continue;
                var mask = material.HasProperty("_UnlitColorMap") ? material.GetTexture("_UnlitColorMap") : null;
                if (Application.isPlaying) { Destroy(mask); Destroy(material); }
                else { DestroyImmediate(mask); DestroyImmediate(material); }
            }
        }

    }
}
