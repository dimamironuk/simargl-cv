using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace Simargl.Dataset
{
    public sealed class PostProcessingRandomizationStep : IRandomizationStep
    {
        [Serializable]
        public sealed class Settings
        {
            public Volume volume;
            public Vector2 exposure = new Vector2(-0.8f, 0.6f);
            public Vector2 contrast = new Vector2(-20f, 15f);
            public Vector2 saturation = new Vector2(-30f, 10f);
            public Vector2 temperature = new Vector2(-20f, 20f);
            public Vector2 tint = new Vector2(-8f, 8f);
            public Vector2 grain = new Vector2(0f, 0.6f);
        }

        private readonly Settings _settings;
        private readonly IRandomSource _random;
        private readonly ColorAdjustments _color;
        private readonly WhiteBalance _whiteBalance;
        private readonly FilmGrain _filmGrain;

        public PostProcessingRandomizationStep(Settings settings, IRandomSource random)
        {
            _settings = settings;
            _random = random;

            var profile = settings.volume.profile;
            _color = GetOrAdd<ColorAdjustments>(profile);
            _whiteBalance = GetOrAdd<WhiteBalance>(profile);
            _filmGrain = GetOrAdd<FilmGrain>(profile);
        }

        public void Randomize()
        {
            _color.postExposure.Override(Sample(_settings.exposure));
            _color.contrast.Override(Sample(_settings.contrast));
            _color.saturation.Override(Sample(_settings.saturation));
            _whiteBalance.temperature.Override(Sample(_settings.temperature));
            _whiteBalance.tint.Override(Sample(_settings.tint));
            _filmGrain.type.Override(FilmGrainLookup.Medium1);
            _filmGrain.intensity.Override(Sample(_settings.grain));
        }

        private float Sample(Vector2 range) => _random.Range(range.x, range.y);

        private static T GetOrAdd<T>(VolumeProfile profile) where T : VolumeComponent
        {
            return profile.TryGet(out T component) ? component : profile.Add<T>();
        }
    }
}
