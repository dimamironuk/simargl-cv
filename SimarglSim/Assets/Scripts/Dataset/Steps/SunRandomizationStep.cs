using System;
using UnityEngine;

namespace Simargl.Dataset
{
    public sealed class SunRandomizationStep : IRandomizationStep
    {
        [Serializable]
        public sealed class Settings
        {
            public Light sun;
            public Vector2 elevation = new Vector2(3f, 70f);
            public Vector2 intensity = new Vector2(0.3f, 1.8f);
            public Color lowSunColor = new Color(1f, 0.62f, 0.38f);
            public Color highSunColor = new Color(1f, 0.96f, 0.92f);
        }

        private readonly Settings _settings;
        private readonly IRandomSource _random;

        public SunRandomizationStep(Settings settings, IRandomSource random)
        {
            _settings = settings;
            _random = random;
        }

        public void Randomize()
        {
            var elevation = _random.Range(_settings.elevation.x, _settings.elevation.y);
            var blend = Mathf.InverseLerp(_settings.elevation.x, 30f, elevation);

            _settings.sun.transform.rotation = Quaternion.Euler(elevation, _random.Range(0f, 360f), 0f);
            _settings.sun.intensity = _random.Range(_settings.intensity.x, _settings.intensity.y);
            _settings.sun.color = Color.Lerp(_settings.lowSunColor, _settings.highSunColor, blend);
        }
    }
}
