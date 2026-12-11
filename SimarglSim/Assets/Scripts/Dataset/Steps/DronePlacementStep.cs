using System;
using UnityEngine;

namespace Simargl.Dataset
{
    public sealed class DronePlacementStep : IRandomizationStep
    {
        [Serializable]
        public sealed class Settings
        {
            public Camera camera;
            public GameObject[] drones;
            [Range(0f, 1f)] public float emptyFrameProbability = 0.1f;
            public Vector2 distance = new Vector2(15f, 150f);
            [Range(0f, 0.45f)] public float viewportMargin = 0.07f;
            public Vector2 pitch = new Vector2(-20f, 20f);
            public Vector2 roll = new Vector2(-35f, 35f);
            public Color[] bodyColors =
            {
                Color.white,
                new Color(0.75f, 0.76f, 0.78f),
                new Color(0.45f, 0.46f, 0.45f),
                new Color(0.15f, 0.15f, 0.16f)
            };
            public Vector2 dirtAmount = new Vector2(0f, 0.6f);
        }

        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly int DirtAmount = Shader.PropertyToID("_DirtAmount");
        private static readonly int DirtOffset = Shader.PropertyToID("_DirtOffset");

        private readonly Settings _settings;
        private readonly IRandomSource _random;
        private readonly MaterialPropertyBlock _propertyBlock = new MaterialPropertyBlock();

        public DronePlacementStep(Settings settings, IRandomSource random)
        {
            _settings = settings;
            _random = random;
        }

        public void Randomize()
        {
            foreach (var drone in _settings.drones)
            {
                drone.SetActive(false);
            }

            if (_random.Chance(_settings.emptyFrameProbability))
            {
                return;
            }

            var selected = _settings.drones[_random.Range(0, _settings.drones.Length)];
            Place(selected.transform);
            Paint(selected);
            selected.SetActive(true);
        }

        private void Place(Transform drone)
        {
            var margin = _settings.viewportMargin;
            var viewportPoint = new Vector3(
                _random.Range(margin, 1f - margin),
                _random.Range(margin, 1f - margin));

            var logDistance = _random.Range(Mathf.Log(_settings.distance.x), Mathf.Log(_settings.distance.y));
            var ray = _settings.camera.ViewportPointToRay(viewportPoint);

            drone.position = ray.GetPoint(Mathf.Exp(logDistance));
            drone.rotation = Quaternion.Euler(
                _random.Range(_settings.pitch.x, _settings.pitch.y),
                _random.Range(0f, 360f),
                _random.Range(_settings.roll.x, _settings.roll.y));
        }

        private void Paint(GameObject drone)
        {
            var color = _settings.bodyColors[_random.Range(0, _settings.bodyColors.Length)];
            var dirt = _random.Range(_settings.dirtAmount.x, _settings.dirtAmount.y);
            var offset = new Vector4(_random.Range(0f, 50f), _random.Range(0f, 50f), _random.Range(0f, 50f));

            foreach (var renderer in drone.GetComponentsInChildren<Renderer>(true))
            {
                renderer.GetPropertyBlock(_propertyBlock);
                _propertyBlock.SetColor(BaseColor, color);
                _propertyBlock.SetFloat(DirtAmount, dirt);
                _propertyBlock.SetVector(DirtOffset, offset);
                renderer.SetPropertyBlock(_propertyBlock);
            }
        }
    }
}