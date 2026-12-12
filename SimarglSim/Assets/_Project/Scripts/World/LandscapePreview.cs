using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace Simargl.World
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(ForestTerrainGenerator), typeof(EnvironmentWeatherController))]
    public sealed class LandscapePreview : MonoBehaviour
    {
        [SerializeField] private Camera view;
        [SerializeField] private Behaviour recorder;
        [SerializeField] private Behaviour scenario;
        [SerializeField] private Season season = Season.Summer;
        [SerializeField] private WeatherPreset weather = WeatherPreset.ClearSunny;
        [SerializeField] private int seed = 17;

        private LandscapeHud hud;
        private PreviewForest forest;
        private void LateUpdate() => forest?.Draw();
        private void OnDestroy() => forest?.Dispose();
        private ForestTerrainGenerator generator;
        private bool busy;
        private int viewpoint, quality;
        private WeatherPreset beforeWinter;
        private static readonly string[] Seasons = { "Весна", "Літо", "Осінь", "Зима" };
        private static readonly string[] Skies = { "Ясно", "Хмарно", "Похмуро", "Дощ", "Гроза", "Сніг", "Туман", "Захід" };
        private static readonly string[] Views = { "Панорама", "Трава", "Каштан" };

        private void Start()
        {
            if (!view) view = Camera.main;
            if (!view) { Debug.LogError("Landscape camera missing.",this); return; }
            if (recorder && !(recorder is Simargl.Flight.SequenceRunner)) recorder.enabled = false;
            if (scenario && !(scenario is Simargl.Flight.SequenceRunner)) scenario.enabled = false;

            generator = GetComponent<ForestTerrainGenerator>();
            hud = FindObjectOfType<LandscapeHud>();
            if (!hud) { Debug.LogError("Landscape Canvas missing.",this); return; }
            hud.Build(() => { if (!busy) { seed = unchecked(seed + 1); Rebuild(); } }, NextSeason, NextWeather, NextView, SetQuality, view);
            Rebuild();
        }

        internal void SuspendForCapture()
        {
            forest?.Dispose();
            forest = null;
        }

        internal void ResumeAfterCapture()
        {
            if (!generator || !generator.ActiveTerrain || !view || !SystemInfo.supportsInstancing) return;
            try
            {
                forest = new PreviewForest(generator.ActiveTerrain,view,season == Season.Winter);
                forest.SetQuality(quality);
            }
            catch (Exception error) { Debug.LogWarning(error.Message,this); }
        }

        private void SetQuality(int value)
        {
            quality = value;
            forest?.SetQuality(value);
        }

        private void NextSeason()
        {
            if (busy) return;
            if (season == Season.Winter && weather == WeatherPreset.Snowfall) weather = beforeWinter;
            season = (Season)(((int)season + 1) % Seasons.Length);
            if (season == Season.Winter) { beforeWinter = weather; weather = WeatherPreset.Snowfall; }
            Rebuild();
        }

        private void NextWeather()
        {
            if (busy || !generator.ActiveTerrain) return;
            weather = (WeatherPreset)(((int)weather + 1) % Skies.Length);
            ApplyWeather();
            RefreshStatus();
        }

        private void NextView()
        {
            if (busy || !generator.ActiveTerrain) return;
            viewpoint = (viewpoint + 1) % Views.Length;
            PositionView();
            RefreshStatus();
        }

        private void Rebuild()
        {
            if (!busy) StartCoroutine(BuildWorld());
        }

        private IEnumerator BuildWorld()
        {
            busy = true;
            hud.SetBusy(true);
            yield return null;
            try
            {
                forest?.Dispose();
                forest = null;
                var terrain = generator.Generate(seed, season);
                PositionView();
                ApplyWeather();
                if (SystemInfo.supportsInstancing)
                {
                    try
                    {
                        forest = new PreviewForest(terrain, view, season == Season.Winter);
                        forest.SetQuality(quality);
                    }
                    catch (Exception ex) { Debug.LogWarning("Terrain fallback: " + ex.Message, this); }
                }
                hud.SetForestAvailable(forest != null);
                RefreshStatus();
            }
            catch (Exception ex)
            {
                hud.SetError(ex.Message);
                Debug.LogException(ex, this);
            }
            finally { busy = false; hud.SetBusy(false); }
        }

        private void RefreshStatus() => hud.ShowWorld(Seasons[(int)season], Skies[(int)weather],
            Views[viewpoint], generator.ActiveTerrain.terrainData);

        private void ApplyWeather() =>
            GetComponent<EnvironmentWeatherController>().Apply(season, weather, view, null, generator);

        private void PositionView()
        {
            var terrain = generator.ActiveTerrain;
            var data = terrain.terrainData;
            var size = data.size;
            var eye = terrain.GetPosition() + new Vector3(size.x * .5f,
                data.GetInterpolatedHeight(.5f, .16f) + 48f, size.z * .16f);
            view.transform.SetPositionAndRotation(eye, Quaternion.Euler(12f, 0f, 0f));
            if (viewpoint == 1 && data.detailPrototypes.Length > 0)
            {
                var map = data.GetDetailLayer(0, 0, data.detailWidth, data.detailHeight, 0);
                int best = -1, bx = 0, bz = 0;
                for (int z = 2; z < data.detailHeight - 2; z++)
                    for (int x = 2; x < data.detailWidth - 2; x++)
                        if (map[z,x] > best) { best = map[z,x]; bx = x; bz = z; }
                float u = (bx + .5f) / data.detailWidth, v = (bz + .5f) / data.detailHeight;
                var point = terrain.GetPosition() + new Vector3(size.x*u, data.GetInterpolatedHeight(u,v), size.z*v);
                view.transform.SetPositionAndRotation(point + new Vector3(0, .82f, -1.25f), Quaternion.Euler(20,0,0));
            }
            if (viewpoint != 2) return;
            var prototypes = data.treePrototypes;
            int target = Array.FindIndex(prototypes, p => p.prefab && p.prefab.name == "Chestnut_1");
            var trees = data.treeInstances;
            int checkedTrees = 0;
            float bestClearance = -1;
            for (int i = 0; i < trees.Length && checkedTrees < 64; i++)
            {
                var tree = trees[i];
                if (tree.prototypeIndex != target) continue;
                checkedTrees++;
                var center = terrain.GetPosition() + Vector3.Scale(tree.position, size);
                center.y += 3.5f * tree.heightScale;
                var position = center + Vector3.back * (4f * tree.widthScale);

                float clearance = float.PositiveInfinity;
                for (int j = 0; j < trees.Length; j++)
                {
                    if (j == i) continue;
                    var other = terrain.GetPosition() + Vector3.Scale(trees[j].position, size);
                    float dx = other.x - position.x;
                    float dz = other.z - Mathf.Clamp(other.z, position.z, center.z);
                    clearance = Mathf.Min(clearance, (dx*dx + dz*dz) / Mathf.Max(.01f, trees[j].widthScale * trees[j].widthScale));
                    if (clearance <= bestClearance) break;
                }
                if (clearance <= bestClearance) continue;
                bestClearance = clearance;
                view.transform.SetPositionAndRotation(position, Quaternion.identity);
            }
            if (bestClearance < 0) viewpoint = 0;
        }
    }
}
