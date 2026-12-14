using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine.Experimental.Rendering;
using UnityEngine;
using Simargl.Flight;

namespace Simargl.World
{
    internal sealed class ShapeBatch : IDisposable
    {
        private const int Fps = 30;
        private readonly SpawnableModelEntry[] active;
        private readonly System.Random random = new System.Random();
        private int changeAt, weatherAt, round;
        private Task pending;
        private readonly byte[] pixels;
        private readonly string root;
        private int next, frame, duration;
        private StreamWriter tracking;
        private DatasetVideoWriter writer;
        private string clip;
#if UNITY_EDITOR_WIN
        private UnityEditor.Media.MediaEncoder encoder;
        private string pendingVideo;
#endif
        internal ShapeStudio Studio { get; }
        internal int Total { get; }
        internal int Done { get; private set; }
        internal bool Video { get; }
        internal string Output => Video ? root : Path.Combine(root,"images");
        internal string Progress => Video && frame > 0 ? $"{Done} / {Total}   ·   {frame} / {duration}" : $"{Done} / {Total}";

        internal ShapeBatch(string media, Vector2Int resolution, SpawnableModelEntry[] entries, int selection, int count, bool video)
        {
            active = entries.Where(e => e.Enabled && (selection < 0 || e.ClassId == selection)).ToArray();
            if (active.Length == 0 || count < 1) throw new ArgumentOutOfRangeException();
            var classes = entries.Select(e => e.LabelName).ToArray();
            if (!video) pixels = new byte[resolution.x*resolution.y*3];
            Total = count;
            Video = video;
            var folder = FolderReset.PrepareMedia(media);
            root = Path.Combine(folder.FullName,video ? "Videos" : "Photos","Primitives");
            EnsureDirectory(root);
            var names = Path.Combine(root,"classes.txt");
            var old = File.Exists(names) ? File.ReadAllLines(names) : Array.Empty<string>();
            if (!old.SequenceEqual(classes.Take(old.Length)))
                throw new IOException("Інший список класів у " + names);
            if (!video)
            {
                foreach (string sub in new[] {"images","labels","annotated"}) EnsureDirectory(Path.Combine(root,sub));
                var yaml = "path: '" + root.Replace('\\','/').Replace("'","''") +
                    "'\ntrain: train.txt\nval: val.txt\nnames: [" + string.Join(", ",classes.Select(s=>"'"+s.Replace("'","''")+"'")) + "]\n";
                if (classes.Length != old.Length || !File.Exists(Path.Combine(root,"dataset.yaml"))) File.WriteAllText(Path.Combine(root,"dataset.yaml"),yaml);
            }
            if (classes.Length != old.Length) File.WriteAllLines(names,classes);
            next = 1;
            foreach (string path in Directory.EnumerateFileSystemEntries(Output, video ? "clip_*" : "frame_*.jpg"))
            {
                var parts = Path.GetFileNameWithoutExtension(path).Split('_');
                if (parts.Length > 1 && int.TryParse(parts[1],out int id)) next = Math.Max(next,id+1);
            }
            Studio = new ShapeStudio(resolution);
        }

        private static void EnsureDirectory(string path)
        {
            if ((Directory.CreateDirectory(path).Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Папка-посилання недоступна для запису. " + path);
        }

        private SpawnableModelEntry Pick()
        {
            int first = round < active.Length ? round : 0;
            double weight = 0;
            for (int i=first;i<active.Length;i++) weight += active[i].SpawnWeight;
            double draw = weight * random.NextDouble();
            int chosen = first;
            while (chosen+1<active.Length && (draw-=active[chosen].SpawnWeight)>0) chosen++;
            var result = active[chosen];
            if (round == active.Length) return result;
            active[chosen] = active[round];
            active[round++] = result;
            return result;
        }

        private void CompletePhoto()
        {
            if (pending == null) return;
            var task = pending;
            pending = null;
            task.GetAwaiter().GetResult();
            Done++;
            next++;
        }

        internal void Step()
        {
            if (pending != null)
            {
                if (!pending.IsCompleted) return;
                CompletePhoto();
                if (Done == Total) return;
            }
            if (frame == 0)
            {
                if (Video || Done >= changeAt)
                {
                    Studio.NewWorld();
                    Debug.Log($"Primitives · {(Video ? "clip" : "photo")} {Done+1}/{Total}");
                    changeAt = Done + random.Next(15,26);
                    weatherAt = Done + random.Next(10,16);
                }
                else if (Done >= weatherAt)
                {
                    Studio.ChangeWeather();
                    weatherAt = Done + random.Next(10,16);
                }
                Studio.NewPose(Pick());
                if (Video) StartClip();
            }
            Studio.Render(Video ? (float)frame / duration : 0f,(float)duration/Fps);
            Rect box = Studio.Box;
            string line = string.Format(CultureInfo.InvariantCulture, "{0} {1:F6} {2:F6} {3:F6} {4:F6}",
                Studio.Entry.ClassId,box.center.x,box.center.y,box.width,box.height);
            if (Video)
            {
#if UNITY_EDITOR_WIN
                if (encoder != null)
                {
                    if (!encoder.AddFrame(Studio.Image)) throw new IOException("Не вдалося записати MP4.");
                }
                else
#endif
                    writer.Write(Studio.Image);
                tracking.WriteLine($"{frame} 1 {line}");
                if (++frame < duration) return;
                CloseClip(true);
                frame = 0;
            }
            else
            {
                string stem = $"frame_{next:D6}";
                string clean = Path.Combine(Output,stem+".jpg");
                string check = Path.Combine(root,"annotated",stem+"_box.jpg");
                string label = Path.Combine(root,"labels",stem+".txt");
                int width = Studio.Image.width, height = Studio.Image.height;
                Studio.Image.GetRawTextureData<byte>().CopyTo(pixels);
                pending = Task.Run(() => SavePhoto(width,height,box,clean,check,label,line));
                return;
            }
            Done++;
            next++;
        }

        private void SavePhoto(int width,int height,Rect box,string clean,string check,string label,string line)
        {
            byte[] Encode() => ImageConversion.EncodeArrayToJPG(pixels,GraphicsFormat.R8G8B8_UNorm,
                (uint)width,(uint)height,(uint)width*3,95);
            byte[] jpg = Encode();
            ShapeStudio.MarkBox(pixels,width,height,box);
            byte[] annotated = Encode();
            int written = 0;
            try
            {
                Create(label,System.Text.Encoding.ASCII.GetBytes(line+"\n"));
                written++;
                Create(check,annotated);
                written++;
                Create(clean,jpg);
            }
            catch
            {
                if (written >= 2) File.Delete(check);
                if (written >= 1) File.Delete(label);
                throw;
            }
        }

        private static void Create(string path, byte[] data)
        {
            var file = new FileStream(path,FileMode.CreateNew,FileAccess.Write);
            try { using (file) file.Write(data,0,data.Length); }
            catch { File.Delete(path); throw; }
        }

        private void StartClip()
        {
            duration = (5 + (next-1)%4) * Fps;
            clip = Path.Combine(root,$"clip_{next:D4}");
            tracking = new StreamWriter(new FileStream(clip+".txt",FileMode.CreateNew,FileAccess.Write));
            int width = Studio.Image.width, height = Studio.Image.height;
#if UNITY_EDITOR_WIN

            if (Studio.Image.format != TextureFormat.RGBA32 &&
                !Studio.Image.Reinitialize(width,height,TextureFormat.RGBA32,false))
                throw new IOException("Не вдалося створити відеобуфер.");
            try
            {
                var settings = new UnityEditor.Media.VideoTrackAttributes
                {
                    frameRate = new UnityEditor.Media.MediaRational(Fps),
                    width = (uint)width, height = (uint)height, includeAlpha = false,
                    bitRateMode = UnityEditor.VideoBitrateMode.High
                };
                pendingVideo = Path.Combine(root,"recording-"+Guid.NewGuid().ToString("N")+".mp4");
                encoder = new UnityEditor.Media.MediaEncoder(pendingVideo,settings);
                return;
            }
            catch (Exception ex)
            {
                if (!Studio.Image.Reinitialize(width,height,TextureFormat.RGB24,false)) throw;
                Debug.LogWarning("MP4 encoder: " + ex.Message);
            }
#endif
            writer = new DatasetVideoWriter(clip,width,height);
        }

        private void CloseClip(bool complete = false)
        {
            if (tracking == null) return;
            try
            {
#if UNITY_EDITOR_WIN
                if (encoder != null)
                {
                    encoder.Dispose();
                    encoder = null;
                    if (complete)
                    {
                        if (new FileInfo(pendingVideo).Length == 0) throw new IOException("Файл MP4 порожній.");
                        File.Move(pendingVideo,clip+".mp4");
                    }
                }
#endif
                writer?.Dispose();
            }
            finally
            {
                tracking?.Dispose();
                tracking = null;
#if UNITY_EDITOR_WIN
                if (pendingVideo != null) File.Delete(pendingVideo);
                pendingVideo = null;
#endif
                if (writer == null && !File.Exists(clip+".mp4")) File.Delete(clip+".txt");
                writer = null;
            }
        }

        public void Dispose()
        {
            try
            {
                CompletePhoto();
                if (Video) CloseClip();
                else if (Done > 0)
                {
                    var files = Directory.GetFiles(Output,"frame_*.jpg")
                        .Select(p => "./images/"+Path.GetFileName(p)).OrderBy(p=>p,StringComparer.Ordinal).ToArray();

                    bool Validation(int i) => i%5 == (4 + i/5)%5;
                    File.WriteAllLines(Path.Combine(root,"train.txt"),files.Where((_,i)=>!Validation(i)));
                    File.WriteAllLines(Path.Combine(root,"val.txt"),files.Where((_,i)=>Validation(i)));
                }
            }
            finally { Studio.Dispose(); }
        }
    }
}
