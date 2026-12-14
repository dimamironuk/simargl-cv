using System;
using Simargl.Flight;
using UnityEngine;
using UnityEngine.Pool;
using UnityEngine.Rendering.HighDefinition;
using Object = UnityEngine.Object;

namespace Simargl.World
{
    internal sealed class ShapeMeadow : IDisposable
    {
        private readonly LandscapePreview landscape;
        private Terrain terrain;
        private readonly Camera observer;
        private readonly RenderTexture meadow;
        private Vector3 origin, extent;
        private bool[,] wooded;
        private readonly int layer;
        private readonly System.Random random;
        private Vector3 center;
        private Vector3 eyePosition;
        private Quaternion initialEyeRotation;
        private float cameraLeadDrift;
        private float distance;
        private int pose;
        private SolidMotion motion;
        private float speed;
        private DroneFlightController.SampleMotion customMotion;

        private readonly ObjectPool<Transform>[] pools = new ObjectPool<Transform>[3];
        private int activeIndex;
        private bool custom;
        private readonly LandscapeLibrary library;
        private Vector3 proportions;
        internal Transform Solid { get; private set; }
        internal RenderTexture Background => meadow;
        internal float VerticalSpan => 2f * Mathf.Tan(observer.fieldOfView * Mathf.Deg2Rad * .5f);
        internal float Distance => Vector3.Distance(Solid.position, observer.transform.position);
        internal Quaternion ViewRotation => observer.transform.rotation;

        internal ShapeMeadow(Vector2Int resolution, System.Random random)
        {
            this.random = random;
            landscape = Object.FindObjectOfType<LandscapePreview>();
            terrain = landscape ? landscape.CurrentTerrain : null;
            library = landscape ? landscape.GetComponent<ForestTerrainGenerator>().Library : null;
            if (!terrain || !terrain.terrainData)
                throw new InvalidOperationException("Створіть ландшафт у меню середовища.");
            int occupied = 0;
            foreach (var go in Object.FindObjectsOfType<GameObject>(true)) occupied |= 1 << go.layer;
            for (layer = 30; layer >= 8; layer--)
                if ((occupied & (1 << layer)) == 0 && LayerMask.LayerToName(layer) == "") break;
            if (layer < 8) throw new InvalidOperationException("Немає вільного шару для ландшафту.");

            try
            {
                meadow = new RenderTexture(resolution.x, resolution.y, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB)
                {
                    name = "Meadow light",
                    hideFlags = HideFlags.HideAndDontSave
                };
                if (!meadow.Create()) throw new InvalidOperationException("Не вдалося створити буфер ландшафту.");
                var eye = new GameObject("CaptureCamera") { hideFlags = HideFlags.DontSave };
                observer = eye.AddComponent<Camera>();
                observer.enabled = false;
                observer.targetTexture = meadow;
                observer.cullingMask = 1 << layer;
                observer.fieldOfView = 54;
                observer.nearClipPlane = .08f;
                observer.farClipPlane = 2050f;
                observer.useOcclusionCulling = false;
                var hd = eye.GetComponent<HDAdditionalCameraData>();
                if (!hd) hd = eye.AddComponent<HDAdditionalCameraData>();
                hd.clearColorMode = HDAdditionalCameraData.ClearColorMode.Sky;
                hd.antialiasing = HDAdditionalCameraData.AntialiasingMode.SubpixelMorphologicalAntiAliasing;
                hd.volumeLayerMask = 1;
            }
            catch { Dispose(); throw; }
        }

        private float Range(float a, float b) => Mathf.Lerp(a, b, (float)random.NextDouble());
        private float Ground(Vector3 p) => origin.y + terrain.SampleHeight(p);

        internal void ChangeWeather() => landscape.ChangeMeadowWeather();

        internal void Rebuild()
        {
            landscape.NewMeadow(random);
            terrain = landscape.CurrentTerrain;
            var data = terrain.terrainData;
            origin = terrain.GetPosition();
            extent = data.size;
            int w = Mathf.CeilToInt(extent.x), h = Mathf.CeilToInt(extent.z);
            if (wooded == null || wooded.GetLength(0) != w || wooded.GetLength(1) != h) wooded = new bool[w, h];
            else Array.Clear(wooded, 0, wooded.Length);
            foreach (var tree in data.treeInstances)
            {
                int x = (int)(tree.position.x * extent.x), z = (int)(tree.position.z * extent.z);
                int radius = Mathf.CeilToInt(4f * tree.widthScale);
                for (int dz = -radius; dz <= radius; dz++)
                for (int dx = -radius; dx <= radius; dx++)
                    if (dx * dx + dz * dz <= radius * radius && x + dx >= 0 && x + dx < w && z + dz >= 0 && z + dz < h)
                        wooded[x + dx, z + dz] = true;
            }
        }

        private void ShowPrimitive(SpawnableModelEntry entry)
        {
            ReleaseSolid();
            custom = entry.Shape == MeadowPrimitive.Custom;
            if (custom)
            {
                if (!entry.Prefab) throw new InvalidOperationException("Missing model prefab.");
                var root = new GameObject("Meadow model") { hideFlags = HideFlags.DontSave, layer = layer };
                Solid = root.transform;
                var model = Object.Instantiate(entry.Prefab, Solid, false);
                foreach (var t in model.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
                foreach (var collider in model.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
                var renderers = model.GetComponentsInChildren<Renderer>();
                if (renderers.Length == 0) throw new InvalidOperationException("Model has no renderers.");
                var bounds = renderers[0].bounds;
                foreach (var renderer in renderers) bounds.Encapsulate(renderer.bounds);
                model.transform.localPosition -= bounds.center - Solid.position;
                proportions = Vector3.one / Mathf.Max(.01f, Mathf.Max(bounds.size.x, Mathf.Max(bounds.size.y, bounds.size.z)));
                return;
            }
            activeIndex = (int)entry.Shape;
            if (pools[activeIndex] == null)
            {
                var shape = entry.Shape;
                var type = shape == MeadowPrimitive.Cube ? PrimitiveType.Cube :
                    shape == MeadowPrimitive.Sphere ? PrimitiveType.Sphere : PrimitiveType.Capsule;
                pools[activeIndex] = new ObjectPool<Transform>(() =>
                {
                    var item = GameObject.CreatePrimitive(type);
                    item.hideFlags = HideFlags.DontSave;
                    item.name = "Meadow · " + shape;
                    item.GetComponent<Collider>().enabled = false;
                    item.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    return item.transform;
                }, null, t => t.gameObject.SetActive(false), t => Object.Destroy(t.gameObject), true, 1, 1);
            }
            Solid = pools[activeIndex].Get();
            var prefab = !library ? entry.Prefab : entry.Shape == MeadowPrimitive.Cube ? library.cube :
                entry.Shape == MeadowPrimitive.Sphere ? library.sphere : library.capsule;
            if (prefab && prefab.TryGetComponent<Renderer>(out var source))
                Solid.GetComponent<Renderer>().sharedMaterial = source.sharedMaterial;
            proportions = entry.Shape == MeadowPrimitive.Capsule ? new Vector3(.78f, .755f, .78f) :
                Vector3.one * (entry.Shape == MeadowPrimitive.Cube ? .98f : 1.2f);
            Solid.gameObject.SetActive(true);
        }

        private void ReleaseSolid()
        {
            if (!Solid) return;
            if (custom) { Solid.gameObject.SetActive(false); Object.Destroy(Solid.gameObject); }
            else pools[activeIndex].Release(Solid);
            Solid = null;
        }

        internal bool RenderModel(out Rect box)
        {
            RenderMeadow();
            if (!ViewportBounds.TryGet(observer, Solid.gameObject, out var bounds)) { box = default; return false; }
            box = Rect.MinMaxRect(bounds.xMin, 1 - bounds.yMax, bounds.xMax, 1 - bounds.yMin);
            return true;
        }

        private FlightPattern MapPattern(SpawnableModelEntry entry, FlightProfileData profile)
        {
            if (entry.FlightProfile) return profile.PickPattern(random);
            switch (entry.FlightBehavior)
            {
                case SolidMotion.WaveFlapping: return FlightPattern.Weaving;
                case SolidMotion.CircleSoar: return FlightPattern.OrbitLoiter;
                case SolidMotion.ErraticDart: return profile.Archetype == FlightArchetype.MultirotorUav ? FlightPattern.HoverDart : FlightPattern.Weaving;
                default: return profile.PickPattern(random);
            }
        }

        internal void Place(SpawnableModelEntry entry)
        {
            if (!terrain || terrain != landscape.CurrentTerrain) throw new InvalidOperationException("Ландшафт змінився.");
            FlightProfileData profile = FlightProfileData.Resolve(entry.FlightProfile, entry.Archetype);
            bool isCustom = entry.Shape == MeadowPrimitive.Custom;
            Vector2 speedRange = entry.FlightProfile ? profile.SpeedRangeMs : entry.SpeedRangeMs;
            Vector2 altRange = entry.FlightProfile ? profile.AltitudeRangeMeters : entry.AltitudeRangeMeters;
            float maximum = isCustom
                ? Mathf.Min(profile.Archetype == FlightArchetype.CruiseMissile ? 260f : 160f, Mathf.Min(extent.x, extent.z) * .42f)
                : Mathf.Min(90f, Mathf.Min(extent.x, extent.z) * .35f);
            float baseMin = isCustom && profile.Archetype == FlightArchetype.CruiseMissile ? 55f : 15f;
            float minForAlt = isCustom ? Mathf.Max(baseMin, (altRange.x - 1.75f) / 2.2f) : baseMin;
            float minimum = Mathf.Min(maximum * 0.7f, minForAlt);
            motion = entry.FlightBehavior;
            speed = Range(speedRange.x, speedRange.y);
            distance = Mathf.Lerp(minimum, maximum, ((pose++ % 3) + Range(.02f, .98f)) / 3f);

            for (int attempt = 0; attempt < 240; attempt++)
            {
                float heading = Range(0, 360);
                var forward = Quaternion.Euler(0, heading, 0) * Vector3.forward;
                float margin = Mathf.Min(80, Mathf.Min(extent.x, extent.z) * .2f);
                var start = origin + new Vector3(Range(margin, extent.x - margin), 0, Range(margin, extent.z - margin));
                var generator = landscape.GetComponent<ForestTerrainGenerator>();
                var clearings = generator.ClearingCenters;
                if (attempt < 160 && clearings.Count > 0)
                {
                    var c = clearings[random.Next(clearings.Count)];
                    var jitter = new Vector2(Range(-4, 4), Range(-4, 4));
                    start = origin + new Vector3(c.x + jitter.x, 0, c.y + jitter.y);
                }
                start.y = Ground(start);

                if (!OpenMeadow(start, forward, attempt < 60 ? 16 : 3)) continue;
                var eye = start + Vector3.up * 1.75f;
                if (Physics.CheckSphere(eye, 1.2f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
                center = start + forward * distance;
                if (center.x < origin.x || center.z < origin.z || center.x >= origin.x + extent.x || center.z >= origin.z + extent.z) continue;
                float terrainY = Ground(center);
                float maxSlope = isCustom ? 2.5f : 1.18f;
                float lo = Mathf.Max(terrainY + altRange.x, eye.y + distance * .2f);
                float hi = Mathf.Min(terrainY + altRange.y, eye.y + distance * maxSlope);
                if (lo > hi) continue;
                center.y = Range(lo, random.Next(5) == 0 ? hi : Mathf.Min(hi, Mathf.Max(lo, eye.y + distance * (isCustom ? .75f : .49f))));

                var look = Quaternion.LookRotation(center - eye, Vector3.up);
                eyePosition = eye;
                initialEyeRotation = look * Quaternion.Euler(Mathf.Min(Range(3, 7), Vector3.Angle(forward, center - eye) - 10.15f), Range(-7, 7), 0);
                cameraLeadDrift = Range(-0.14f, 0.14f);
                observer.transform.SetPositionAndRotation(eyePosition, initialEyeRotation);
                landscape.ObserveMeadow(observer.transform);
                ShowPrimitive(entry);

                if (isCustom)
                {
                    FlightPattern chosenPattern = MapPattern(entry, profile);
                    customMotion = DroneFlightController.CreateSampleMotion(entry.FlightProfile, entry.Archetype, random, chosenPattern, terrain, center, FlightProfileData.CurrentGlobalWind());
                    customMotion.Speed = speed;
                    customMotion.Altitude = Mathf.Max(profile.MinAglMeters, center.y - terrainY);
                    customMotion.BaseGroundY = terrainY;
                    customMotion.Center = center;
                    customMotion.Apply(Solid, 0f);
                }
                else
                {
                    customMotion = null;
                    Solid.position = center;
                }

                RenderMeadow();
                return;
            }
            throw new InvalidOperationException("Не знайдено відкритої галявини. Спробуйте іншу локацію.");
        }

        private bool OpenMeadow(Vector3 start, Vector3 forward, int extra)
        {
            var side = Vector3.Cross(Vector3.up, forward);
            for (int i = -2; i <= Mathf.Min(Mathf.CeilToInt(distance), 15) + extra; i++)
            {
                Vector3 p = start + forward * i;
                for (int j = -2; j <= 2; j++)
                {
                    var local = p + side * j - origin;
                    if (local.x < 1 || local.z < 1 || local.x >= extent.x - 1 || local.z >= extent.z - 1 ||
                        wooded[(int)local.x, (int)local.z]) return false;
                }
                if (Mathf.Abs(Ground(p) - start.y) > .6f + Mathf.Abs(i) * .15f) return false;
            }
            return true;
        }

        private void RenderMeadow()
        {
            var saved = RenderTexture.active;
            int original = terrain.gameObject.layer;
            var hills = terrain.GetComponent<Horizon>();
            int rimLayer = hills && hills.Rim ? hills.Rim.layer : 0;
            var weather = landscape.GetComponent<EnvironmentWeatherController>();
            var rain = weather ? weather.rainParticles : null;
            var snow = weather ? weather.snowParticles : null;
            int rainLayer = rain ? rain.gameObject.layer : 0, snowLayer = snow ? snow.gameObject.layer : 0;
            try
            {
                terrain.gameObject.layer = layer;
                if (hills && hills.Rim) hills.Rim.layer = layer;
                if (rain) rain.gameObject.layer = layer;
                if (snow) snow.gameObject.layer = layer;
                landscape.DrawMeadowTrees(observer);
                observer.Render();
            }
            finally
            {
                terrain.gameObject.layer = original;
                if (hills && hills.Rim) hills.Rim.layer = rimLayer;
                if (rain) rain.gameObject.layer = rainLayer;
                if (snow) snow.gameObject.layer = snowLayer;
                RenderTexture.active = saved;
            }
        }

        internal Vector3 Move(float phase, float duration, Quaternion rotation, float size)
        {
            var eye = observer.transform;
            if (custom && customMotion != null)
            {
                float simTime = duration > 0f ? (phase - 0.5f) * duration : 0f;
                customMotion.Apply(Solid, simTime);
                Solid.localScale = proportions * size;
                if (duration > 0f)
                {
                    Vector3 toTarget = Solid.position - eyePosition;
                    if (toTarget.sqrMagnitude > 0.1f)
                    {
                        Quaternion trackRot = Quaternion.LookRotation(toTarget.normalized, Vector3.up) * Quaternion.Euler(0f, cameraLeadDrift * observer.fieldOfView, 0f);
                        observer.transform.SetPositionAndRotation(eyePosition, trackRot);
                    }
                }
                else
                {
                    Vector3 toTarget = Solid.position - eyePosition;
                    if (toTarget.sqrMagnitude > 0.1f)
                        observer.transform.SetPositionAndRotation(eyePosition, Quaternion.LookRotation(toTarget.normalized, Vector3.up) * Quaternion.Euler(Range(-4f, 4f), Range(-7f, 7f), 0f));
                }
                return eye.InverseTransformPoint(Solid.position) / size;
            }

            float radius = Mathf.Min(distance * .10f, 3f);
            float t = phase * duration * speed / radius;
            Vector3 offset = Vector3.zero;
            if (duration > 0)
            {
                float drift = (phase - .5f) * Mathf.Min(radius * 2, speed * duration);
                switch (motion)
                {
                    case SolidMotion.StraightGlide: offset = eye.right * drift; break;
                    case SolidMotion.WaveFlapping: offset = eye.right * drift + eye.up * (.35f * Mathf.Sin(t * 4)); break;
                    case SolidMotion.CircleSoar: offset = radius * (eye.right * Mathf.Sin(t) + eye.up * Mathf.Cos(t)); break;
                    case SolidMotion.ErraticDart: offset = radius * (eye.right * Mathf.Sin(t * 2.1f) + .35f * eye.up * Mathf.Sin(t * 4.3f)); break;
                }
            }
            Solid.SetPositionAndRotation(center + offset, eye.rotation * rotation);
            Solid.localScale = proportions * size;
            return eye.InverseTransformPoint(Solid.position) / size;
        }

        public void Dispose()
        {
            if (landscape && Application.isPlaying) landscape.CloseMeadow();
            ReleaseSolid();
            foreach (var pool in pools) pool?.Dispose();
            if (observer) { observer.targetTexture = null; Object.Destroy(observer.gameObject); }
            if (meadow) { meadow.Release(); Object.Destroy(meadow); }
        }
    }
}
