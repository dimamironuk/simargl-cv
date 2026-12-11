using System;
using UnityEngine;

namespace Simargl.Dataset
{
    public sealed class CameraRandomizationStep : IRandomizationStep
    {
        [Serializable]
        public sealed class Settings
        {
            public Camera camera;
            public Vector2 pitch = new Vector2(-5f, 40f);
            public Vector2 roll = new Vector2(-8f, 8f);
            public Vector2 verticalFieldOfView = new Vector2(30f, 55f);
        }

        private readonly Settings _settings;
        private readonly IRandomSource _random;

        public CameraRandomizationStep(Settings settings, IRandomSource random)
        {
            _settings = settings;
            _random = random;
        }

        public void Randomize()
        {
            var pitch = _random.Range(_settings.pitch.x, _settings.pitch.y);
            var yaw = _random.Range(0f, 360f);
            var roll = _random.Range(_settings.roll.x, _settings.roll.y);

            _settings.camera.transform.rotation = Quaternion.Euler(-pitch, yaw, roll);
            _settings.camera.fieldOfView = _random.Range(_settings.verticalFieldOfView.x, _settings.verticalFieldOfView.y);
        }
    }
}
