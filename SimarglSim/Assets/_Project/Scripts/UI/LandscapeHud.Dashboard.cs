using Text = TMPro.TextMeshProUGUI;
using TMPro;
using System;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using System.Linq;
using Simargl.Flight;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;

namespace Simargl.World
{
    public sealed partial class LandscapeHud
    {
        private RectTransform widgets;
        private Text clock, datasetSize, modelCount, storageSummary;
        private Text modelSummary, modelFiles, treeSummary;
        private float nextScan;
        private string MediaRoot { get; set; }
        private bool refreshRequested;
        private bool resetPending;
        private readonly CancellationTokenSource cancellation = new CancellationTokenSource();
        private Task<Inventory> scan;
        private CancellationTokenSource storageCheck;

        private async void CheckStorage()
        {
            if (storageCheck != null || dialog.gameObject.activeSelf) return;
            string path = MediaRoot;
            using (var source = CancellationTokenSource.CreateLinkedTokenSource(cancellation.Token))
            {
                storageCheck = source;
                Ask(english ? "Checking storage" : "Перевірка сховища",
                    english ? "Reading files… Close to cancel." : "Читаю файли… Закрийте вікно, щоб зупинити перевірку.", null);
                try
                {
                    var token = source.Token;
                    bool en = english;
                    string summary = await Task.Run(() => ReadStorage(path, en, token), token);
                    if (source.IsCancellationRequested || !this) return;
                    question.text = en ? "Storage report" : "Звіт про сховище";
                    explanation.text = summary;
                }
                catch (OperationCanceledException) when (source.IsCancellationRequested) { return; }
                catch (Exception error)
                {
                    if (source.IsCancellationRequested || !this) return;
                    question.text = english ? "Storage unavailable" : "Сховище недоступне";
                    explanation.text = error is DirectoryNotFoundException || error is FileNotFoundException
                        ? (english ? "Folder missing" : "Папку не знайдено") + "\n" + path
                        : error.Message;
                }
                finally { storageCheck = null; }
            }
        }

        private static string ReadStorage(string path, bool en, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var root = new DirectoryInfo(path);
            var attributes = File.GetAttributes(root.FullName);
            if ((attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException(en ? "Linked folder skipped" : "Перевірку папки-посилання пропущено");
            var pending = new Stack<DirectoryInfo>();
            pending.Push(root);
            var buffer = new byte[65536];
            long bytes = 0;
            int files = 0, empty = 0, skipped = 0, errors = 0;
            string first = null;
            while (pending.Count > 0)
            {
                var folder = pending.Pop();
                try
                {
                    foreach (var entry in folder.EnumerateFileSystemInfos())
                    {
                        token.ThrowIfCancellationRequested();
                        try
                        {
                            if ((entry.Attributes & FileAttributes.ReparsePoint) != 0) { skipped++; continue; }
                            if (entry is DirectoryInfo child) { pending.Push(child); continue; }
                            using (var stream = File.Open(entry.FullName, FileMode.Open, FileAccess.Read, FileShare.Read))
                            {
                                long length = stream.Length;
                                while (stream.Read(buffer, 0, buffer.Length) > 0)
                                    token.ThrowIfCancellationRequested();
                                if (stream.Position != length || stream.Length != length) throw new IOException();
                                bytes += length;
                                files++;
                                if (length == 0) empty++;
                            }
                        }
                        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                        {
                            errors++;
                            first = first ?? entry.Name;
                        }
                    }
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                {
                    if (folder == root) throw;
                    errors++;
                    first = first ?? folder.Name;
                }
            }
            string free = "—";
            try { free = FormatSize(new DriveInfo(root.Root.FullName).AvailableFreeSpace); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException) { errors++; first=first??e.Message; }
            string header = files == 0 && errors == 0 && skipped == 0
                ? (en ? "Folder empty" : "Папка порожня")
                : (en ? "Files read" : "Прочитано файлів") + $"  {files:N0}  ·  {FormatSize(bytes)}";
            if (first != null && first.Length > 40) first = first.Substring(0,37) + "…";
            return header + "\n" + (en ? "Free space" : "Вільно на диску") + "  " + free +
                (en ? $"\nEmpty files  {empty}   ·   Links skipped  {skipped}\nRead errors  {errors}"
                    : $"\nПорожні файли  {empty}   ·   Пропущено посилань  {skipped}\nПомилки читання  {errors}") +
                (first == null ? "" : "\n" + first);
        }

        private sealed class Inventory
        {
            public long Bytes, PhotoBytes, VideoBytes;
            public int Photos, Videos, Boxes, Background, Missing, Invalid, Near, Middle, Far, FrameFolders;
            public bool SplitsReady, Shapes;
            public int OtherPhotos, OtherVideos;
            public int ClassCount;
            public readonly Dictionary<int,int> Classes = new Dictionary<int,int>();
            public int Models;
            public bool DatasetsReadable, RunsReadable;
            public readonly List<string> Names = new List<string>();
        }

        private static IEnumerable<FileInfo> Files(string root, CancellationToken token)
        {
            var pending = new Stack<DirectoryInfo>();
            pending.Push(new DirectoryInfo(root));
            while (pending.Count > 0)
            {
                var folder = pending.Pop();
                if ((folder.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                foreach (var entry in folder.EnumerateFileSystemInfos())
                {
                    token.ThrowIfCancellationRequested();
                    if ((entry.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                    if (entry is DirectoryInfo child) pending.Push(child);
                    else if (entry is FileInfo file) yield return file;
                }
            }
        }

        private static Inventory InspectStorage(string root, string media, CancellationToken token)
        {
            var result = new Inventory();
            try
            {
                string photos = Path.Combine(media,"Photos");
                string videos = Path.Combine(media,"Videos");
                string previousImages = Path.Combine(photos,"images");
                string previousVideos = videos;
                string oldImages = Path.Combine(photos,"Shapes","images");
                string oldVideos = Path.Combine(videos,"Shapes");
                result.Shapes = Directory.Exists(Path.Combine(photos,"Primitives")) || Directory.Exists(Path.Combine(videos,"Primitives"));
                if (result.Shapes)
                {
                    photos = Path.Combine(photos,"Primitives");
                    videos = Path.Combine(videos,"Primitives");
                }
                string images = Path.Combine(photos,"images");
                string labels = Path.Combine(photos,"labels");
                if (Directory.Exists(media))
                {
                    string classFile = Path.Combine(photos,"classes.txt");
                    if (File.Exists(classFile)) result.ClassCount = File.ReadLines(classFile).Count(line=>!string.IsNullOrWhiteSpace(line));
                    foreach (var file in new[]{Path.Combine(media,"Photos"),Path.Combine(media,"Videos")}
                        .Where(Directory.Exists).SelectMany(path=>Files(path,token)))
                    {
                        long length = file.Length;
                        result.Bytes += length;
                        string ext = file.Extension.ToLowerInvariant();
                        string parent = file.DirectoryName;

                        if ((parent == oldImages || result.Shapes && parent == previousImages) && (ext == ".jpg" || ext == ".jpeg"))
                        {
                            result.OtherPhotos++;
                            result.PhotoBytes += length;
                        }
                        else if ((parent == oldVideos || result.Shapes && parent == previousVideos) && ext == ".mp4")
                        {
                            result.OtherVideos++;
                            result.VideoBytes += length;
                        }
                        else if (parent == images && (ext == ".jpg" || ext == ".jpeg"))
                        {
                            result.Photos++;
                            result.PhotoBytes += length;
                            if (length == 0) result.Invalid++;
                            string label = Path.Combine(labels,Path.GetFileNameWithoutExtension(file.Name)+".txt");
                            if (!File.Exists(label)) result.Missing++;
                            else if (ParseLabels(label,false,result,token)==0) result.Background++;
                        }
                        else if (parent == labels && ext == ".txt")
                        {
                            string name = Path.GetFileNameWithoutExtension(file.Name);
                            if (!File.Exists(Path.Combine(images,name+".jpg")) && !File.Exists(Path.Combine(images,name+".jpeg"))) result.Missing++;
                        }
                        else if (parent == videos && ext == ".mp4")
                        {
                            result.Videos++;
                            result.VideoBytes += length;
                            if (length == 0) result.Invalid++;
                            if (!File.Exists(Path.ChangeExtension(file.FullName,".txt"))) result.Missing++;
                        }
                        else if (parent == videos && ext == ".txt" && file.Name.StartsWith("clip_",StringComparison.Ordinal)) ParseLabels(file.FullName,true,result,token);
                        else if (parent != null && parent.EndsWith("_frames",StringComparison.Ordinal) && ext == ".jpg") result.VideoBytes += length;
                    }
                    if (Directory.Exists(videos)) result.FrameFolders = Directory.GetDirectories(videos,"clip_*_frames").Length;
                    string train = Path.Combine(photos,"train.txt"), val = Path.Combine(photos,"val.txt");
                    result.SplitsReady = File.Exists(Path.Combine(photos,"dataset.yaml")) && result.ClassCount > 0 && ValidateSplits(photos,train,val,result.Photos);
                }
                result.DatasetsReadable = true;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                result.DatasetsReadable = false;
            }
            try
            {
                foreach (var file in Files(Path.Combine(root,"runs"),token))
                {
                    if (!file.Extension.Equals(".pt",StringComparison.OrdinalIgnoreCase) &&
                        !file.Extension.Equals(".onnx",StringComparison.OrdinalIgnoreCase)) continue;
                    result.Models++;
                    if (result.Names.Count < 5) result.Names.Add(file.Name);
                }
                result.RunsReadable = true;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                result.RunsReadable = false;
            }
            return result;
        }

        private static bool ValidateSplits(string photos,string train,string val,int total)
        {
            if (!File.Exists(train) || !File.Exists(val)) return false;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var file in new[] {train,val})
            {
                int count = 0;
                foreach (var line in File.ReadLines(file))
                {
                    if (string.IsNullOrWhiteSpace(line)) continue;
                    var name = line.Trim().Replace('\\','/');
                    if (!name.StartsWith("./images/",StringComparison.Ordinal) || Path.GetFileName(name) != name.Substring(9)) return false;
                    if (!File.Exists(Path.Combine(photos,"images",Path.GetFileName(name))) || !seen.Add(name)) return false;
                    count++;
                }
                if (count==0) return false;
            }
            return seen.Count==total;
        }

        private static int ParseLabels(string path,bool video,Inventory result,CancellationToken token)
        {
            int valid = 0;
            foreach (string line in File.ReadLines(path))
            {
                token.ThrowIfCancellationRequested();
                if (string.IsNullOrWhiteSpace(line)) continue;
                var parts = line.Split((char[])null,StringSplitOptions.RemoveEmptyEntries);
                int offset = video ? 2 : 0;
                if (parts.Length != offset+5 || !int.TryParse(parts[offset],out int id) || id < 0 || (!video && result.ClassCount > 0 && id >= result.ClassCount) || (video && (!int.TryParse(parts[0],out int frame) || frame < 0 || !int.TryParse(parts[1],out int track) || track < 0))) { result.Invalid++; continue; }
                var values = new float[4];
                bool ok = true;
                for (int i=0;i<4;i++) ok &= float.TryParse(parts[offset+i+1],NumberStyles.Float,CultureInfo.InvariantCulture,out values[i]) && !float.IsNaN(values[i]) && !float.IsInfinity(values[i]) && values[i]>=0 && values[i]<=1;
                if (!ok || values[2]<=0 || values[3]<=0 || values[0]-values[2]*.5f < -.00001f || values[0]+values[2]*.5f > 1.00001f || values[1]-values[3]*.5f < -.00001f || values[1]+values[3]*.5f > 1.00001f) { result.Invalid++; continue; }
                valid++; result.Boxes++;
                result.Classes.TryGetValue(id,out int count); result.Classes[id]=count+1;
                float extent = Math.Max(values[2],values[3]);
                if (extent >= .06f) result.Near++;
                else if (extent >= .02f) result.Middle++;
                else result.Far++;
            }
            return valid;
        }

        private void RefreshInventory()
        {
            if (resetPending || clearing) return;
            if (scan != null && scan.IsCompleted)
            {
                if (!refreshRequested && scan.Status == TaskStatus.RanToCompletion)
                    DisplayInventory(scan.Result);
                if (scan.IsFaulted)
                {
                    Debug.LogWarning(scan.Exception.GetBaseException().Message,this);
                    DisplayInventory(new Inventory());
                }
                scan = null;
            }
            if (scan != null || (!refreshRequested && Time.unscaledTime < nextScan)) return;
            refreshRequested = false;
            nextScan = Time.unscaledTime+6;
            string root = storageRoot;
            var token = cancellation.Token;
            string media = MediaRoot;
            scan = Task.Run(()=>InspectStorage(root,media,token),token);
        }

        private Text photoTotal, videoTotal, diskTotal, photoSize, videoSize, otherSize, scanStatus, performance, annotationSummary, classSummary;
        private RectTransform photoBar, videoBar, otherBar;
        private static readonly Color Mint = new Color32(128,224,183,255);

        private static string FormatSize(long bytes)
        {
            if (bytes == 0) return "0,00 MB";
            if (bytes < 10000) return "< 0.01 MB";
            if (bytes < 1_000_000_000) return (bytes/1e6).ToString("0.##")+" MB";
            return (bytes/1e9).ToString("0.##")+" GB";
        }

        private Text Metric(RectTransform page, string id, string title, int x, Color color)
        {
            var card = Panel(page,id,x,68,162,81,Glass,Line);
            Label(card,title,12,7,139,24,14,Muted);
            var label = Label(card,"…",12,32,139,41,16,color,face:monoMedium);
            label.enableAutoSizing = true;
            label.fontSizeMin = 13;
            label.fontSizeMax = 16;
            return label;
        }

        private RectTransform StorageBar(RectTransform page, string id, string name, int y, Color color, out Text value)
        {
            Label(page,name,24,y,140,28,14,Color.white);
            var track = Box(page,id,160,y+11,232,6,new Color32(75,93,105,162));
            value = Label(page,"…",395,y,133,28,14,Muted,TextAlignmentOptions.Right,monoMedium);
            var fill = Box(track,"Fill",0,0,0,6,color);
            fill.GetComponent<Image>().raycastTarget = false;
            return fill;
        }

        private RectTransform BuildAnalytics()
        {
            var page = Panel(menu,"AnalyticsPanel",409,-9,554,464,Ink,Line);
            pages.Add(page.gameObject);
            Icon(page,"Analytics",23,13,26,Color.white);
            Label(page,"АНАЛІТИКА",62,0,145,52,20,Color.white);
            Label(page,"\u002F\u002F   GeneratedDatasets",210,0,278,52,14,Muted);
            Action(page,"AnalyticsPanelClose","×",495,6,42,ClosePages);
            Box(page,"Rule",23,51,508,1,Line);
            photoTotal = Metric(page,"Photos","Фото (JPG)",24,Accent);
            videoTotal = Metric(page,"Clips","Відео (MP4)",196,Amber);
            diskTotal = Metric(page,"Disk","На диску",368,Color.white);
            Label(page,"РОЗПОДІЛ ОБСЯГУ",24,151,500,24,18,Color.white);
            photoBar = StorageBar(page,"PhotoShare","Фото",174,Accent,out photoSize);
            videoBar = StorageBar(page,"VideoShare","Відео",199,Amber,out videoSize);
            otherBar = StorageBar(page,"OtherShare","Інші файли",224,Muted,out otherSize);
            Box(page,"Rule",23,254,508,1,Line);
            annotationSummary = Label(page,"…",24,259,506,54,14,Color.white);
            classSummary = Label(page,"…",24,311,506,38,13,Accent);
            classSummary.enableAutoSizing = true;
            classSummary.fontSizeMin = 10;
            classSummary.fontSizeMax = 13;
            performance = Label(page,"…",24,350,502,40,13,Mint,face:monoRegular);
            scanStatus = Label(page,"…",24,396,348,50,13,Muted,face:monoRegular);
            Action(page,"RefreshMedia","Оновити",386,401,144,RequestScan);
            page.gameObject.SetActive(false);
            return page;
        }

        private void RequestScan()
        {
            refreshRequested = true;
            scanStatus.text = "Оновлення…";
            RefreshInventory();
        }

        private void OnApplicationFocus(bool focused)
        {
            if (focused && scanStatus && menu.gameObject.activeInHierarchy && !IsRecording)
                RequestScan();
        }

        private static void SetShare(RectTransform bar, Text label, long bytes, long total, bool available)
        {
            float fraction = total > 0 && available ? (float)bytes/total : 0;
            bar.sizeDelta = new Vector2(232*fraction,6);
            label.text = available ? $"{FormatSize(bytes)}  ·  {fraction*100:0.#}%" : "—";
        }

        private void DisplayInventory(Inventory result)
        {
            bool ok = result.DatasetsReadable;
            diskTotal.text = datasetSize.text = storageSummary.text = ok ? FormatSize(result.Bytes) : "—";
            photoTotal.text = ok ? (result.Photos+result.OtherPhotos).ToString("N0") : "—";
            videoTotal.text = ok ? (result.Videos+result.OtherVideos).ToString("N0") : "—";
            SetShare(photoBar,photoSize,result.PhotoBytes,result.Bytes,ok);
            SetShare(videoBar,videoSize,result.VideoBytes,result.Bytes,ok);
            SetShare(otherBar,otherSize,result.Bytes-result.PhotoBytes-result.VideoBytes,result.Bytes,ok);
            annotationSummary.text = ok ? $"Bounding Boxes: {result.Boxes:N0}   |   Фонові фото: {result.Background:N0}\nРозмір рамки (оцінка): {result.Near} / {result.Middle} / {result.Far}   (Б / С / Д)" : "—";
            var classes = new SortedSet<int>(result.Classes.Keys) {0,1};
            classSummary.text = ok ? string.Join("   |   ",classes.Select(id=>{result.Classes.TryGetValue(id,out int count); return $"Class {id}: {count:N0} ({(result.Boxes>0 ? 100f*count/result.Boxes : 0):0.#}%)";})) : "—";
            if (ok && (result.Shapes || result.Bytes == 0))
            {
                annotationSummary.text = $"Primitives   /   JPG  {result.Photos:N0}    ·    MP4  {result.Videos:N0}\nBounding Boxes   {result.Boxes:N0}";
                classSummary.text = string.Join("   |   ",(catalog ? catalog.Entries() : Array.Empty<SpawnableModelEntry>()).Select(entry =>
                    $"{entry.LabelName}  {(result.Classes.TryGetValue(entry.ClassId,out int count) ? count : 0):N0}"));
            }
            bool ready = ok && result.Photos>1 && result.Boxes>0 && result.Missing==0 && result.Invalid==0 && result.SplitsReady;
            scanStatus.color = ready ? Mint : Amber;
            if (!ok) scanStatus.text = "Сховище недоступне";
            else if (result.Bytes == 0 && result.Photos == 0 && result.Videos == 0)
            {
                scanStatus.color = Muted;
                scanStatus.text = "Сховище порожнє";
            }
            else scanStatus.text = $"{(ready ? "Структура YOLO: готова" : "Структура YOLO: перевірити")}\nВідсутні пари: {result.Missing} | Помилки: {result.Invalid} | Fallback: {result.FrameFolders}";
            modelCount.text = catalog ? catalog.Entries().Count(e=>e.Enabled).ToString() : "0";
            modelSummary.text = "runs   /   .pt + .onnx     "+(result.RunsReadable ? result.Models.ToString() : "—");
            modelFiles.text = result.RunsReadable ? string.Join("\n",result.Names) : "—";
        }

        private void OnDestroy()
        {
            cancellation.Cancel();
            cancellation.Dispose();
            batch?.Dispose();
            batch = null;
        }

        private Text Indicator(RectTransform parent, int row, string icon, string caption, string value)
        {
            int y = 40+row*35;
            Box(parent,"Separator",18,y,256,1,Line);
            Icon(parent,icon,23,y+6,23,Color.white);
            Label(parent,caption,64,y,121,35,14,Color.white);
            var number = Label(parent,value,186,y,84,35,14,Color.white,TextAlignmentOptions.Right,monoMedium);
            number.enableAutoSizing = true;
            number.fontSizeMin = 10;
            number.fontSizeMax = 14;
            return number;
        }

        private void BuildWidgets()
        {
            widgets = Box(screen,"Dashboard",-323,145,292,154);
            Right(widgets);
            var resources = Panel(widgets,"Resources",0,0,292,154,Glass,Line);
            Label(resources,"РЕСУРСИ",19,0,218,40,19,Color.white);
            datasetSize = Indicator(resources,0,"Folder","Датасети","…");
            modelCount = Indicator(resources,1,"Model","Моделі","…");
            Indicator(resources,2,"Terrain","Пресети погоди",Enum.GetValues(typeof(WeatherPreset)).Length.ToString());
            if (Application.isPlaying) RefreshInventory();
            else DisplayInventory(InspectStorage(storageRoot,MediaRoot,CancellationToken.None));
        }

        private void UpdateDashboard()
        {
            clock.text = DateTime.Now.ToString("dd.MM.yyyy HH:mm");
            performance.text = stats.text+"      /      "+Screen.width+" × "+Screen.height+"\n"+SystemInfo.graphicsDeviceName;
            if (menu.gameObject.activeSelf) RefreshInventory();
        }
    }
}
