using System;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Simargl.Dataset
{
    public sealed class SkyRandomizationStep : IRandomizationStep, ISkyState, IDisposable
    {
        [Serializable]
        public sealed class SkyPreset
        {
            public Texture2D hdri;
            public Color horizonColor = new Color(0.65f, 0.7f, 0.75f);
            public Vector2 exposure = new Vector2(0.7f, 1.3f);
        }

        [Serializable]
        public sealed class Settings
        {
            public Material panoramicMaterial;
            public SkyPreset[] presets;
        }

        private static readonly int MainTex = Shader.PropertyToID("_MainTex");
        private static readonly int Rotation = Shader.PropertyToID("_Rotation");
        private static readonly int Exposure = Shader.PropertyToID("_Exposure");

        private readonly Settings _settings;
        private readonly IRandomSource _random;
        private readonly Material _material;

        public Color HorizonColor { get; private set; }

        public SkyRandomizationStep(Settings settings, IRandomSource random)
        {
            _settings = settings;
            _random = random;
            _material = new Material(settings.panoramicMaterial);
        }

        public void Randomize()
        {
            var preset = _settings.presets[_random.Range(0, _settings.presets.Length)];
            var exposure = _random.Range(preset.exposure.x, preset.exposure.y);

            _material.SetTexture(MainTex, preset.hdri);
            _material.SetFloat(Rotation, _random.Range(0f, 360f));
            _material.SetFloat(Exposure, exposure);

            RenderSettings.skybox = _material;
            DynamicGI.UpdateEnvironment();

            HorizonColor = preset.horizonColor * exposure;
        }

        public void Dispose()
        {
            Object.Destroy(_material);
        }
    }
}
