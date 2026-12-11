using System;
using UnityEngine;

namespace Simargl.Dataset
{
    public sealed class FogRandomizationStep : IRandomizationStep
    {
        [Serializable]
        public sealed class Settings
        {
            [Range(0f, 1f)] public float probability = 0.35f;
            public Vector2 density = new Vector2(0.001f, 0.007f);
        }

        private readonly Settings _settings;
        private readonly ISkyState _skyState;
        private readonly IRandomSource _random;

        public FogRandomizationStep(Settings settings, ISkyState skyState, IRandomSource random)
        {
            _settings = settings;
            _skyState = skyState;
            _random = random;
        }

        public void Randomize()
        {
            RenderSettings.fog = _random.Chance(_settings.probability);
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = _skyState.HorizonColor;
            RenderSettings.fogDensity = _random.Range(_settings.density.x, _settings.density.y);
        }
    }
}
