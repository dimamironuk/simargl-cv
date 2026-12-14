using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using Simargl.World;

namespace Simargl.Flight
{
    [DisallowMultipleComponent]
    public sealed class SequenceRunner : MonoBehaviour
    {
        public ForestTerrainGenerator terrain;
        public DroneFlightController flight;
        public DroneMotionMetadata telemetry;
        public Camera cam;
        public EnvironmentWeatherController environment;
        public AirborneObjectPool pool;
        [Min(1)] public int sequences = 50;
        public int baseSeed;
        [Min(1f)] public float camDistance = 75f;
        [Min(0f)] public float cameraHeight = 16f;
        [Min(0f)] public float cameraSideOffset = 10f;
        [Min(10f)] public float flightRadius = 350f;
        [Min(15f)] public float maxSequenceDuration = 240f;
        public bool avoidImmediateSeasonRepeat = true;
        public bool avoidImmediateWeatherRepeat = true;
        public bool stopEditorPlayModeWhenComplete;
        [Min(2)] public int captureWidth = 1280;
        [Min(2)] public int captureHeight = 720;
        public bool IsRunning { get; private set; }
        public int Completed { get; private set; }
        public string LastError { get; private set; }
        public static string DatasetRoot => DatasetPaths.RootPath;
        public event Action Finished;

        private Coroutine routine;
        private bool cancel;
        private GameObject instance, overlay;
        private RawImage preview;
        private RectTransform box, imageRect;
        private Text progress;
        private RenderTexture target, oldTarget;
        private Texture2D pixels;
        private Vector3 oldPosition;
        private Quaternion oldRotation;
        private float oldAspect, oldFar;
        private bool oldCameraEnabled, cameraSaved;
        private Season oldSeason;
        private WeatherPreset oldWeather;
        private int oldSeed;
        private BiomeProfile oldBiome;
        private Camera displayCamera;
        private PreviewForest captureForest;
        private bool worldSaved;
        private readonly List<Canvas> hiddenCanvases = new List<Canvas>();
        private LandscapePreview landscape;
        private DatasetVideoWriter videoWriter;
        private StreamWriter tracking;
        private string photoFolder;
        private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

        public int[] AvailableClasses()
        {
            Resolve();
            return pool ? pool.ClassIds() : Array.Empty<int>();
        }

        private void Resolve()
        {
            if (!terrain) terrain = FindObjectOfType<ForestTerrainGenerator>(true);
            if (!environment) environment = FindObjectOfType<EnvironmentWeatherController>(true);
            if (!pool) pool = FindObjectOfType<AirborneObjectPool>(true);
            if (!cam) cam = Camera.main;
            if (!cam) cam = FindObjectOfType<Camera>(true);
            if (!landscape) landscape = FindObjectOfType<LandscapePreview>(true);
        }

        public bool StartGeneration(bool video, int count, int classId, Camera source = null)
        {
            if (IsRunning) return false;
            LastError = null;
            try
            {
                if (source) cam = source;
                Resolve();
                if (!cam || !terrain || !environment || !pool) throw new InvalidOperationException("Немає камери, Terrain, погоди або AirborneObjectPool.");
                var ids = pool.ClassIds();
                if (ids.Length == 0 || (classId >= 0 && !ids.Contains(classId))) throw new InvalidOperationException("Налаштуйте префаби в AirborneObjectPool.");
                if (count < 1) throw new ArgumentOutOfRangeException(nameof(count));
                if (!gameObject.activeInHierarchy) throw new InvalidOperationException("SequenceRunner is inactive.");
                enabled = true;
                pool.Initialize();
                cancel = false;
                Completed = 0;
                IsRunning = true;
                routine = StartCoroutine(Guard(Run(video, count, classId, ids)));
                return true;
            }
            catch (Exception error)
            {
                LastError = error.Message;
                Debug.LogException(error, this);
                Cleanup();
                return false;
            }
        }

        public void StopGeneration() => cancel = true;

        private void Update()
        {
            if (IsRunning && Input.GetKeyDown(KeyCode.Escape)) cancel = true;
        }

        private IEnumerator Guard(IEnumerator work)
        {
            yield return null;
            while (!cancel)
            {
                object current = null;
                bool next = false;
                try
                {
                    next = work.MoveNext();
                    if (next) current = work.Current;
                }
                catch (Exception error)
                {
                    LastError = error.Message;
                    Debug.LogException(error, this);
                }
                if (!next) break;
                yield return current;
            }
            try { (work as IDisposable)?.Dispose(); }
            finally { Cleanup(); }
        }

        private IEnumerator Run(bool video, int count, int classId, int[] ids)
        {
            Prepare();
            var rng = new System.Random(baseSeed == 0 ? Environment.TickCount : baseSeed);
            string folder = Path.Combine(DatasetRoot, video ? "Videos" : "Photos");
            Directory.CreateDirectory(folder);
            if (!video)
            {
                foreach (string name in new[] {"images", "labels", "annotated"}) Directory.CreateDirectory(Path.Combine(folder, name));
                WriteClasses(folder, ids);
                photoFolder = folder;
            }
            int index = NextIndex(video ? folder : Path.Combine(folder, "images"), video ? "clip_" : "frame_");
            for (int sample = 0; sample < count && !cancel; sample++, index++)
            {
                int id = classId < 0 ? ids[rng.Next(ids.Length)] : classId;
                instance = pool.Get(id);
                var season = (Season)rng.Next(4);
                captureForest?.Dispose();captureForest=null;
                terrain.Generate(ForestTerrainGenerator.FreshSeed(),season);
                season=terrain.LastSeason;var weather=terrain.RandomWeather(rng);
                if(terrain.ActiveBiome && SystemInfo.supportsInstancing)
                {
                    try{captureForest=new PreviewForest(terrain.ActiveTerrain,cam,season,terrain.Library,terrain.ActivePropRules,terrain.ActiveBiome.Atmosphere);}
                    catch(Exception ex){Debug.LogWarning(ex.Message,this);}
                }
                var ground = terrain.ActiveTerrain;
                if (!ground) throw new InvalidOperationException("Terrain generation failed.");
                var center = ground.GetPosition() + Vector3.Scale(ground.terrainData.size, new Vector3(.5f,0,.5f));
                environment.Apply(season, weather, cam, instance.transform, terrain);
                var profileAsset = pool.GetProfile(id, out var fallbackArchetype);
                var profileData = FlightProfileData.Resolve(profileAsset, fallbackArchetype);
                var pattern = profileData.PickPattern(rng);
                var motion = DroneFlightController.CreateSampleMotion(profileAsset, fallbackArchetype, rng, pattern, ground, center, FlightProfileData.CurrentGlobalWind());
                float distance = SampleDistance(rng);
                float azimuth = Range(rng, 0, 360), elevation = Range(rng, -55, 70);
                Vector3 offset = Quaternion.Euler(-elevation, azimuth, 0) * Vector3.forward * distance;
                motion.Apply(instance.transform, 0);
                Vector3 eye = instance.transform.position + offset;
                eye.y = Mathf.Max(eye.y, GroundHeight(ground, eye) + 2f);
                Vector3 focus = instance.transform.position;
                bool negative = rng.NextDouble() < .06;
                float drift = Range(rng, -.28f, .28f);
                cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(focus - eye));
                if (negative) cam.transform.Rotate(0, cam.fieldOfView * 1.6f, 0, Space.Self);
                environment.SetWeatherAnchor(cam, instance.transform);
                environment.ApplyCaptureTime(rng.Next(5), cam, rng);
                int frameCount = video ? rng.Next(150, 241) : 1;
                if (video)
                {
                    string stem = Path.Combine(folder, $"clip_{index:D4}");
                    videoWriter = new DatasetVideoWriter(stem, target.width, target.height);
                    tracking = new StreamWriter(stem + ".txt", false);
                }
                for (int frame = 0; frame < frameCount && !cancel; frame++)
                {
                    if (video)
                    {
                        motion.Apply(instance.transform, frame / 30f);
                        Vector3 targetPoint = instance.transform.position;
                        Vector3 lookPoint = Vector3.Lerp(focus, targetPoint, .75f);
                        cam.transform.rotation = Quaternion.LookRotation(lookPoint - eye);
                        cam.transform.Rotate(0, negative ? cam.fieldOfView * 1.6f : drift * cam.fieldOfView, 0, Space.Self);
                    }
                    captureForest?.Draw(cam);terrain.DrawBiomeDetails(cam);
                    progress.text = $"Прогрес {sample + 1} / {count}  |  [ESC] Зупинити";
                    yield return null;
                    if (cancel) break;
                    bool visible = ViewportBounds.TryGet(cam, instance, out Rect bounds);
                    UpdateBox(visible, bounds);
                    yield return new WaitForEndOfFrame();
                    if (cancel) break;
                    ReadFrame();
                    string label = visible ? Label(id, bounds) : string.Empty;
                    if (video)
                    {
                        videoWriter.Write(pixels);
                        if (visible) tracking.WriteLine(frame.ToString(Invariant) + " 1 " + label);
                    }
                    else WritePhoto(folder, index, label, visible, bounds);
                }
                CloseClip();
                pool.Return(instance);
                instance = null;
                if (!cancel) Completed++;
            }
        }

        private void Prepare()
        {
            displayCamera=cam;
            var captureObject=new GameObject("CaptureCamera"){hideFlags=HideFlags.DontSave};
            cam=captureObject.AddComponent<Camera>();cam.CopyFrom(displayCamera);cam.transform.SetPositionAndRotation(displayCamera.transform.position,displayCamera.transform.rotation);
            var hd=cam.GetComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalCameraData>();
            if(!hd)hd=captureObject.AddComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalCameraData>();
            if(displayCamera.TryGetComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalCameraData>(out var sourceHd))sourceHd.CopyTo(hd);
            if(displayCamera.targetTexture==null){displayCamera.enabled=true;displayCamera.targetDisplay=0;}
            oldPosition = cam.transform.position;
            oldRotation = cam.transform.rotation;
            oldTarget = cam.targetTexture;
            oldAspect = cam.aspect;
            oldFar = cam.farClipPlane;
            oldCameraEnabled = cam.enabled;
            cameraSaved = true;
            oldSeason = terrain.ActiveTerrain ? terrain.LastSeason : Season.Summer;
            oldWeather = environment.CurrentWeather;
            oldSeed = terrain.ActiveTerrain ? terrain.LastSeed : 17;
            oldBiome=terrain.ActiveBiome;
            worldSaved = true;
            if (landscape) landscape.SuspendForCapture();
            int width = Mathf.Max(2, captureWidth / 2 * 2), height = Mathf.Max(2, captureHeight / 2 * 2);
            target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            target.Create();
            pixels = new Texture2D(width, height, TextureFormat.RGB24, false);
            cam.enabled = true;
            cam.targetTexture = target;
            cam.aspect = (float)width / height;
            cam.farClipPlane = Mathf.Max(5000, oldFar);
            foreach (var canvas in FindObjectsOfType<Canvas>())
                if (canvas.enabled) { hiddenCanvases.Add(canvas); canvas.enabled = false; }
            BuildOverlay();
        }

        private void BuildOverlay()
        {
            overlay = new GameObject("Dataset Recording Overlay", typeof(RectTransform), typeof(Canvas));
            var canvas = overlay.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 32767;
            var image = new GameObject("Capture", typeof(RectTransform), typeof(RawImage), typeof(AspectRatioFitter));
            image.transform.SetParent(overlay.transform, false);
            imageRect = image.GetComponent<RectTransform>();
            imageRect.anchorMin = Vector2.zero; imageRect.anchorMax = Vector2.one; imageRect.offsetMin = imageRect.offsetMax = Vector2.zero;
            image.GetComponent<AspectRatioFitter>().aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            image.GetComponent<AspectRatioFitter>().aspectRatio = (float)target.width / target.height;
            preview = image.GetComponent<RawImage>();
            preview.texture = target;
            preview.raycastTarget = false;
            box = new GameObject("Bounding Box", typeof(RectTransform)).GetComponent<RectTransform>();
            box.SetParent(imageRect, false);
            for (int i = 0; i < 4; i++)
            {
                var line = new GameObject("Edge", typeof(RectTransform), typeof(Image)).GetComponent<RectTransform>();
                line.SetParent(box, false);
                bool horizontal = i < 2;
                line.anchorMin = horizontal ? new Vector2(0,i) : new Vector2(i-2,0);
                line.anchorMax = horizontal ? new Vector2(1,i) : new Vector2(i-2,1);
                line.sizeDelta = horizontal ? new Vector2(0,2) : new Vector2(2,0);
                line.anchoredPosition = Vector2.zero;
                line.GetComponent<Image>().color = Color.green;
                line.GetComponent<Image>().raycastTarget = false;
            }
            box.gameObject.SetActive(false);
            var badge = new GameObject("Progress", typeof(RectTransform), typeof(Image)).GetComponent<RectTransform>();
            badge.SetParent(overlay.transform, false);
            badge.anchorMin = badge.anchorMax = badge.pivot = new Vector2(0,1);
            badge.anchoredPosition = new Vector2(16,-16);
            badge.sizeDelta = new Vector2(365,38);
            badge.GetComponent<Image>().color = new Color(0,0,0,.65f);
            badge.GetComponent<Image>().raycastTarget = false;
            progress = new GameObject("Text", typeof(RectTransform), typeof(Text)).GetComponent<Text>();
            progress.transform.SetParent(badge, false);
            progress.rectTransform.anchorMin = Vector2.zero; progress.rectTransform.anchorMax = Vector2.one;
            progress.rectTransform.offsetMin = progress.rectTransform.offsetMax = Vector2.zero;
            progress.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            progress.fontSize = 17; progress.color = Color.white; progress.alignment = TextAnchor.MiddleCenter;
            progress.raycastTarget = false;
        }

        private void UpdateBox(bool visible, Rect bounds)
        {
            box.gameObject.SetActive(visible);
            if (!visible) return;
            box.anchorMin = bounds.min; box.anchorMax = bounds.max;
            box.offsetMin = box.offsetMax = Vector2.zero;
        }

        private void ReadFrame()
        {
            var previous = RenderTexture.active;
            try
            {
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0,0,target.width,target.height),0,0,false);
                pixels.Apply(false);
            }
            finally { RenderTexture.active = previous; }
        }

        private void WritePhoto(string folder, int index, string label, bool visible, Rect bounds)
        {
            string name = $"frame_{index:D6}";
            string image = Path.Combine(folder,"images",name + ".jpg");
            string annotation = Path.Combine(folder,"labels",name + ".txt");
            string marked = Path.Combine(folder,"annotated",name + "_box.jpg");
            try
            {
                var clean = pixels.EncodeToJPG(92);
                File.WriteAllBytes(image, clean);
                File.WriteAllText(annotation, label.Length == 0 ? string.Empty : label + "\n");
                if (visible)
                {
                    DrawBox(bounds);
                    File.WriteAllBytes(marked, pixels.EncodeToJPG(92));
                }
                else File.WriteAllBytes(marked, clean);
            }
            catch
            {
                foreach (var path in new[] { image, annotation, marked }) if (File.Exists(path)) File.Delete(path);
                throw;
            }
        }

        private void DrawBox(Rect r)
        {
            int x0 = Mathf.Clamp(Mathf.FloorToInt(r.xMin*pixels.width),0,pixels.width-1);
            int x1 = Mathf.Clamp(Mathf.CeilToInt(r.xMax*pixels.width)-1,0,pixels.width-1);
            int y0 = Mathf.Clamp(Mathf.FloorToInt(r.yMin*pixels.height),0,pixels.height-1);
            int y1 = Mathf.Clamp(Mathf.CeilToInt(r.yMax*pixels.height)-1,0,pixels.height-1);
            for (int x = x0; x <= x1; x++) { pixels.SetPixel(x,y0,Color.green); pixels.SetPixel(x,y1,Color.green); }
            for (int y = y0; y <= y1; y++) { pixels.SetPixel(x0,y,Color.green); pixels.SetPixel(x1,y,Color.green); }
            pixels.Apply(false);
        }

        private static string Label(int id, Rect r) => string.Format(Invariant,"{0} {1:F8} {2:F8} {3:F8} {4:F8}",id,r.center.x,1f-r.center.y,r.width,r.height);
        private static float Range(System.Random rng, float min, float max) => Mathf.Lerp(min,max,(float)rng.NextDouble());
        private static float SampleDistance(System.Random rng)
        {
            int band = rng.Next(3);
            return band == 0 ? Range(rng,50,200) : band == 1 ? Range(rng,200,600) : Range(rng,600,1500);
        }
        internal static float GroundHeight(Terrain ground, Vector3 p) => ground ? ground.SampleHeight(p) + ground.GetPosition().y : 0;

        private static int NextIndex(string folder, string prefix)
        {
            int max = 0;
            foreach (var path in Directory.EnumerateFileSystemEntries(folder,prefix + "*"))
            {
                string name = Path.GetFileNameWithoutExtension(path);
                string suffix = name.Substring(prefix.Length).Split('_')[0];
                if (int.TryParse(suffix,out int value)) max = Math.Max(max,value);
            }
            return checked(max+1);
        }

        private void WriteClasses(string folder, int[] ids)
        {
            var names = ids.Select(id => pool.entries.First(e => e != null && e.prefab && e.classId == id).className).Select((name,id) => string.IsNullOrWhiteSpace(name) ? "class_"+id : name.Trim().Replace('\n',' ').Replace('\r',' ')).ToArray();
            string path = Path.Combine(folder,"classes.txt");
            if (File.Exists(path) && !File.ReadAllLines(path).SequenceEqual(names) && Directory.EnumerateFiles(Path.Combine(folder,"images"),"*.jpg").Any())
                throw new InvalidOperationException("Existing dataset has a different class mapping. Archive it first.");
            File.WriteAllLines(path,names);
            string yaml = "path: '" + folder.Replace('\\','/').Replace("'","''") + "'\ntrain: train.txt\nval: val.txt\nnames:\n";
            for (int i = 0; i < names.Length; i++) yaml += "  " + i + ": '" + names[i].Replace("'","''") + "'\n";
            File.WriteAllText(Path.Combine(folder,"dataset.yaml"),yaml);
        }

        private static void WriteSplits(string folder)
        {
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(Path.Combine(folder,"images"))) return;
            var files = Directory.GetFiles(Path.Combine(folder,"images"),"*.jpg").OrderBy(p=>p,StringComparer.Ordinal).Where(p=>File.Exists(Path.Combine(folder,"labels",Path.GetFileNameWithoutExtension(p)+".txt"))).Select(p=>"./images/"+Path.GetFileName(p)).ToArray();
            File.WriteAllLines(Path.Combine(folder,"train.txt"),files.Where((_,i)=>i%5!=0));
            File.WriteAllLines(Path.Combine(folder,"val.txt"),files.Where((_,i)=>i%5==0));
        }

        private void CloseClip()
        {
            try { tracking?.Dispose(); }
            finally { tracking = null; try { videoWriter?.Dispose(); } finally { videoWriter = null; } }
        }

        private void Cleanup()
        {
            if (!IsRunning) return;
            try { CloseClip(); WriteSplits(photoFolder); }
            catch (Exception error) { LastError = error.Message; Debug.LogException(error,this); }
            photoFolder = null;
            if (instance && pool) pool.Return(instance);
            instance = null;
            if (cameraSaved && cam)
            {
                cam.targetTexture = oldTarget;
                cam.aspect = oldAspect;
                cam.farClipPlane = oldFar;
                cam.transform.SetPositionAndRotation(oldPosition,oldRotation);
                cam.enabled = oldCameraEnabled;
            }
            cameraSaved = false;
            captureForest?.Dispose();captureForest=null;
            if(displayCamera)
            {
                if(cam && cam!=displayCamera){cam.targetTexture=null;cam.enabled=false;Destroy(cam.gameObject);}
                cam=displayCamera;displayCamera=null;
            }
            if (overlay) { overlay.SetActive(false); Destroy(overlay); }
            if (target) { target.Release(); Destroy(target); }
            if (pixels) Destroy(pixels);
            overlay = null; target = null; pixels = null;
            foreach (var canvas in hiddenCanvases) if (canvas) canvas.enabled = true;
            hiddenCanvases.Clear();
            try
            {
                if (worldSaved && terrain && environment)
                {
                    if (landscape) landscape.ResumeAfterCapture();
                    else if (!terrain.ActiveTerrain || terrain.LastSeed!=oldSeed) terrain.Generate(oldSeed,oldSeason,oldBiome);
                    environment.Apply(terrain.LastSeason,oldWeather,cam,null,terrain);
                }
            }
            catch (Exception error) { LastError = error.Message; Debug.LogException(error,this); }
            worldSaved = false;
            IsRunning = false;
            routine = null;
            if (Finished != null) Finished.Invoke();
        }

        private void OnDisable()
        {
            if (routine != null) StopCoroutine(routine);
            Cleanup();
        }
    }
}
