using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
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

        [SerializeField] private SpawnableCatalog catalog;
        public SpawnableCatalog Catalog => catalog;
        private bool inMeadow;
        private LandscapeHud hud;
        private PreviewForest forest;
        private AsyncOperationHandle<LandscapeLibrary> library;
        internal Terrain CurrentTerrain => generator ? generator.ActiveTerrain : null;
        internal void DrawMeadowTrees(Camera observer) { forest?.Draw(observer); if(generator)generator.DrawBiomeDetails(observer); }
        private void LateUpdate()
        {
            if (!suspended && hud && !hud.UsesSceneCamera && view)
                EnsureDisplay();
            if (!inMeadow && !busy && !suspended && view && view.isActiveAndEnabled) { forest?.Draw(); if(generator && view)generator.DrawBiomeDetails(view); }
        }
        private void OnDestroy()
        {
            if (hud) hud.PreviewClosed -= ReturnToPanorama;
            if (hud) hud.DaylightRequested -= ShowDaylight;
            forest?.Dispose();
            if (library.IsValid()) Addressables.Release(library);
        }
        private bool suspended;
        private float panoramaFov;
        private int panoramaMask;
        private ForestTerrainGenerator generator;
        private bool busy;
        private BiomeProfile requestedBiome;
        private int viewpoint, quality;
        private WeatherPreset beforeWinter;
        private static readonly string[] Seasons = { "Весна", "Літо", "Осінь", "Зима" };
        private static readonly string[] Skies = { "Ясно", "Хмарно", "Похмуро", "Дощ", "Гроза", "Сніг", "Туман", "Захід" };
        private static readonly string[] Views = { "Панорама", "Трава", "Земля" };

        private void Start()
        {
            if (!view) view = Camera.main;
            if (!view)
            {
                var tagged = GameObject.FindWithTag("MainCamera");
                if (tagged) view = tagged.GetComponent<Camera>();
            }
            
            if (recorder && !(recorder is Simargl.Flight.SequenceRunner)) recorder.enabled = false;
            if (scenario && !(scenario is Simargl.Flight.SequenceRunner)) scenario.enabled = false;

            generator = GetComponent<ForestTerrainGenerator>();
            hud = FindObjectOfType<LandscapeHud>();
            if (!hud) { Debug.LogError("Landscape Canvas missing.",this); return; }
            if(!view)
            {
                hud.Build(Rebuild,NextSeason,NextWeather,NextView,SetQuality,null);
                hud.SetError(ArtCamera.Error(null));
                return;
            }
            view.useOcclusionCulling=true;
            if(view.TryGetComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalCameraData>(out var hd))
            {
                hd.antialiasing=UnityEngine.Rendering.HighDefinition.HDAdditionalCameraData.AntialiasingMode.TemporalAntialiasing;
                hd.taaSharpenStrength=.32f;
                hd.taaAntiHistoryRinging=true;
            }
            panoramaFov = view.fieldOfView;
            panoramaMask = view.cullingMask != 0 ? view.cullingMask : ~0;
            EnsureDisplay();
            seed = ForestTerrainGenerator.FreshSeed();
            hud.Build(() => { if (!busy) { seed = ForestTerrainGenerator.FreshSeed(); Rebuild(); } }, NextSeason, NextWeather, NextView, SetQuality, view);
            hud.PreviewClosed += ReturnToPanorama;
            hud.DaylightRequested += ShowDaylight;
            Rebuild();
        }

        internal void NewMeadow(System.Random random)
        {
            inMeadow = true;
            forest?.Dispose();
            forest = null;
            seed = ForestTerrainGenerator.FreshSeed();
            season = (Season)(((int)season + random.Next(1,4)) % 4);
            weather = (WeatherPreset)random.Next(0,2);
            var terrain = generator.Generate(seed,season);
            season=generator.LastSeason; weather=generator.RandomWeather(random);
            ApplyWeather();
            ShowForest(terrain);
            RefreshStatus();
            Debug.Log($"[Meadow] seed={seed} season={season} trees={terrain.terrainData.treeInstanceCount}");
        }

        internal void ChangeMeadowWeather()
        {
            CycleWeather();
            ApplyWeather();
        }

        internal void ObserveMeadow(Transform eye)
        {
            view.transform.SetPositionAndRotation(eye.position,eye.rotation);
            view.fieldOfView = 54;
            EnsureDisplay();
        }

        internal void CloseMeadow()
        {
            if (!inMeadow) return;
            inMeadow = false;
            if (generator && hud && view && generator.ActiveTerrain) ReturnToPanorama();
        }

        internal void SuspendForCapture()
        {
            if (suspended) return;
            suspended = true;
            forest?.Dispose();
            forest = null;
            if (generator) generator.RememberLandscape();
        }

        internal void ResumeAfterCapture()
        {
            if (!suspended) return;
            suspended = false;
            if (!generator || !hud || !view) return;
            generator.RestoreLandscape();
            season=generator.LastSeason;
            ReturnToPanorama();
            if (!generator.ActiveTerrain) return;
            ApplyWeather();
            ShowForest(generator.ActiveTerrain);
        }

        private void ShowDaylight()
        {
            if (suspended || busy || !view || !generator || !hud) return;
            ReturnToPanorama();
            if (!generator.ActiveTerrain || !generator.ActiveTerrain.terrainData) return;
            weather = WeatherPreset.ClearSunny;
            ApplyWeather();
            RefreshStatus();
        }

        private bool CanPreview()
        {
            if(!hud||busy||suspended||hud.UsesSceneCamera||inMeadow)return false;
            if(!view && Camera.main)
            {
                view=Camera.main;
                hud.BindPreviewCamera(view);
                panoramaFov=view.fieldOfView;
                panoramaMask=view.cullingMask!=0?view.cullingMask:~0;
            }
            var error=ArtCamera.Error(view);
            if(error==null && generator && GetComponent<EnvironmentWeatherController>())return true;
            hud.SetError(error??"Відсутній генератор ландшафту або контролер погоди.");
            return false;
        }

        private void EnsureDisplay()
        {
            if(!view)return;
            if (!view.gameObject.activeSelf) view.gameObject.SetActive(true);
            if (view.targetTexture) view.targetTexture = null;
            if (view.targetDisplay != 0) view.targetDisplay = 0;
            if (view.cullingMask == 0) view.cullingMask = panoramaMask;
            if (!view.enabled) view.enabled = true;
        }

        private void RestoreDisplay()
        {
            EnsureDisplay();
            view.rect = new Rect(0, 0, 1, 1);
            view.cullingMask = panoramaMask;
            view.fieldOfView = panoramaFov;
            view.ResetAspect();
            view.ResetProjectionMatrix();
            view.ResetWorldToCameraMatrix();
        }

        private void ReturnToPanorama()
        {
            if (suspended || busy || !view || !generator || !hud) return;
            RestoreDisplay();
            if (!generator.ActiveTerrain || !generator.ActiveTerrain.terrainData)
            {
                hud.SetError("Ландшафт відсутній. Створіть світ у меню середовища.");
                return;
            }
            viewpoint = 0;
            PositionView();
            RefreshStatus();
        }

        private void ShowForest(Terrain terrain)
        {
            if (SystemInfo.supportsInstancing && terrain.terrainData.treeInstanceCount>0)
            {
                try
                {
                    forest = new PreviewForest(terrain, view, season, generator.Library,generator.ActivePropRules,generator.ActiveBiome ? generator.ActiveBiome.Atmosphere : null,generator.ActiveBiome ? generator.ActiveBiome.Vegetation.DistanceScale : 1,generator.ActiveBiome?generator.ActiveBiome.Seasonal:null,generator.ActiveBiome?generator.ActiveBiome.Composition:null);
                    forest.SetQuality(quality);
                }
                catch (Exception ex) { Debug.LogWarning("Terrain fallback: " + ex.Message, this); }
            }
            hud.SetForestAvailable(forest != null);
        }

        private void SetQuality(int value)
        {
            quality = value;
            forest?.SetQuality(value);
            generator.SetGraphics(GraphicsQualityProfile.Load(value));
            if(generator.ActiveTerrain && CanPreview())ApplyWeather();
        }

        private void NextSeason()
        {
            if (!CanPreview()) return;
            var profiles=generator.AvailableBiomes();
            if (profiles.Count>0)
            {
                requestedBiome=profiles[(profiles.IndexOf(generator.ActiveBiome)+1)%profiles.Count];
                seed=ForestTerrainGenerator.FreshSeed();Rebuild();return;
            }
            if (season == Season.Winter && weather == WeatherPreset.Snowfall) weather = beforeWinter;
            season = (Season)(((int)season + 1) % Seasons.Length);
            if (season == Season.Winter) { beforeWinter = weather; weather = WeatherPreset.Snowfall; }
            Rebuild();
        }

        private void NextWeather()
        {
            if (!CanPreview() || !generator.ActiveTerrain || !generator.ActiveTerrain.terrainData) return;
            CycleWeather();
            ApplyWeather();
            RefreshStatus();
        }

        private void CycleWeather()
        {
            var allowed=generator.ActiveBiome ? generator.ActiveBiome.Atmosphere?.AllowedWeather : null;
            weather=allowed!=null && allowed.Count>0 ? allowed[(allowed.IndexOf(weather)+1)%allowed.Count] : (WeatherPreset)(((int)weather+1)%Skies.Length);
        }

        private void NextView()
        {
            if (!CanPreview() || !generator.ActiveTerrain || !generator.ActiveTerrain.terrainData) return;
            viewpoint = (viewpoint + 1) % Views.Length;
            PositionView();
            RefreshStatus();
        }

        private void Rebuild()
        {
            if (CanPreview()) StartCoroutine(BuildWorld());
        }

        private IEnumerator BuildWorld()
        {
            busy = true;
            var operation=LoadLandscape();
            try
            {
                while(true)
                {
                    bool more;
                    try{more=operation.MoveNext();}
                    catch(Exception ex)
                    {
                        if(hud)hud.SetError(ex.Message);
                        Debug.LogException(ex,this);
                        break;
                    }
                    if(!more)break;
                    yield return operation.Current;
                }
            }
            finally
            {
                busy=false;
                if(hud)hud.SetBusy(false);
            }
        }

        private IEnumerator LoadLandscape()
        {
            hud.SetBusy(true);
            yield return null;
            if(!library.IsValid())
            {
                library=Addressables.LoadAssetAsync<LandscapeLibrary>(LandscapeLibrary.Key);
                yield return library;
                if(library.IsValid() && library.Status==AsyncOperationStatus.Succeeded)
                    generator.Library=library.Result;
                else
                {
                    if(library.IsValid())Addressables.Release(library);
                    library=default;
                    Debug.LogWarning("Season library unavailable. Using scene fallback.",this);
                }
            }
            if(!hud || suspended || hud.UsesSceneCamera || inMeadow)yield break;
            var error=ArtCamera.Error(view);
            if(error!=null){hud.SetError(error);yield break;}
            forest?.Dispose();
            forest=null;
            var requested=requestedBiome;requestedBiome=null;
            var terrain=generator.Generate(seed,season,requested);
            season=generator.LastSeason;
            PositionView();
            ApplyWeather();
            ShowForest(terrain);
            RefreshStatus();
        }

        private void RefreshStatus() => hud.ShowWorld(generator.ActiveBiome ? (string.IsNullOrWhiteSpace(generator.ActiveBiome.DisplayName) ? generator.ActiveBiome.name : generator.ActiveBiome.DisplayName) : Seasons[(int)season], Skies[(int)weather],
            Views[viewpoint], generator.ActiveTerrain.terrainData);

        private void ApplyWeather()
        {
            season=generator.LastSeason;weather=generator.ResolveWeather(weather);
            GetComponent<EnvironmentWeatherController>().Apply(season,weather,view,null,generator);
        }

        private void PositionView()
        {
            if(!view || !generator || !generator.ActiveTerrain || !generator.ActiveTerrain.terrainData)return;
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
            if(generator.ActiveBiome && generator.ClearingCenters.Count>0)
            {
                var c=generator.ClearingCenters[0];var point=terrain.GetPosition()+new Vector3(c.x,0,c.y);
                point.y=terrain.GetPosition().y+terrain.SampleHeight(point)+1.75f;
                view.transform.SetPositionAndRotation(point,Quaternion.identity);return;
            }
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

