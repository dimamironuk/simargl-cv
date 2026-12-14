using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace Simargl.World
{
    internal static class LandscapeLighting
    {
        internal static void Apply(VolumeProfile profile,float lux,float visibility,float cloud,GraphicsQualityProfile quality,BiomeProfile biome,bool enableFog)
        {
            T Get<T>() where T : VolumeComponent
            {
                if (!profile.TryGet(out T component)) component = profile.Add<T>(false);
                component.active = true;
                return component;
            }

            bool winter=biome && biome.VisualSeason==Season.Winter;
            var lighting=biome?biome.Lighting:new LandscapeLightSettings();
            var water=Get<WaterRendering>();
            bool liquid=biome && biome.Water.Profile && !biome.Water.Frozen;
            water.enable.Override(liquid);
            water.numLevelOfDetails.Override(quality.Reflections?3:2);
            water.maxTessellationFactor.Override(quality.Reflections?8:3);
            var reflection=Get<ScreenSpaceReflection>();
            reflection.enabled.Override(quality.Reflections && (liquid || (biome && biome.Water.Frozen && biome.Water.Profile)));
            reflection.enabledTransparent.Override(false);
            var color=Get<ColorAdjustments>();
            color.saturation.Override(-10);
            color.contrast.Override(3);
            Shader.SetGlobalFloat("_SIMARGL_Skylight",6200f*Mathf.Pow(Mathf.Max(1,lux)/100000f,.74f));
            var env = Get<VisualEnvironment>();
            env.skyType.Override((int)SkyType.PhysicallyBased);
            env.skyAmbientMode.Override(SkyAmbientMode.Dynamic);
            var exposure = Get<Exposure>();
            exposure.mode.Override(ExposureMode.Fixed);
            exposure.fixedExposure.Override(13.97f - (winter?.86f:0) - Mathf.InverseLerp(.65f,1,cloud)*.64f + lighting.ExposureOffset + .94f*Mathf.Log(Mathf.Max(1,lux)/100000f,2));
            exposure.compensation.Override(0);
            Get<Tonemapping>().mode.Override(TonemappingMode.ACES);
            var indirect = Get<IndirectLightingController>();
            indirect.indirectDiffuseLightingMultiplier.Override(lighting.Ambient+.31f*cloud+(winter?.36f:0));
            var fog = Get<Fog>();
            fog.enableVolumetricFog.Override(enableFog && quality.VolumetricFog);
            fog.meanFreePath.Override(Mathf.Clamp(visibility*.32f*lighting.Visibility,95,1840));
            fog.baseHeight.Override(16);
            fog.maximumHeight.Override(265);
            fog.maxFogDistance.Override(2200);
            fog.depthExtent.Override(112);
            fog.anisotropy.Override(.12f);
            var ao = Get<ScreenSpaceAmbientOcclusion>();
            ao.intensity.Override(.48f);
            ao.radius.Override(.63f);
            ao.directLightingStrength.Override(.06f);
            var contact = Get<ContactShadows>();
            contact.enable.Override(quality.ContactShadows);
            contact.opacity.Override(.42f);
            contact.length.Override(.11f);
            contact.maxDistance.Override(32);
            var bloom = Get<Bloom>();
            bloom.intensity.Override(.046f);
            bloom.threshold.Override(1.12f);
            var shadows = Get<HDShadowSettings>();
            shadows.maxShadowDistance.Override(quality.ShadowDistance);
            shadows.cascadeShadowSplitCount.Override(quality.Cascades);
            shadows.cascadeShadowSplit1.Override(.43f);
            shadows.cascadeShadowSplit0.Override(quality.Cascades==2?.28f:.13f);
            shadows.cascadeShadowSplit2.Override(.73f);
        }
    }
}
