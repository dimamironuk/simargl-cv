using System;
using System.Diagnostics;
using System.IO;
using UnityEngine;

namespace Simargl.Flight
{
    internal sealed class DatasetVideoWriter : IDisposable
    {
        private readonly string frames, batch, mp4;
        private Process process;
        private int count;
        private bool completed;

        internal DatasetVideoWriter(string stem, int width, int height)
        {
            frames = stem + "_frames";
            batch = stem + "_encode.bat";
            mp4 = stem + ".mp4";
            Directory.CreateDirectory(frames);
            string name = Path.GetFileName(stem);
            File.WriteAllText(batch, "@echo off\r\ncd /d \"%~dp0\"\r\nffmpeg -n -framerate 30 -start_number 0 -i \"" + name + "_frames/frame_%%06d.jpg\" -c:v libx264 -pix_fmt yuv420p \"" + name + ".mp4\"\r\n");
            foreach (var executable in Candidates())
            {
                try
                {
                    var info = new ProcessStartInfo(executable, $"-n -hide_banner -loglevel error -f rawvideo -pixel_format rgb24 -video_size {width}x{height} -framerate 30 -i - -vf vflip -an -c:v libx264 -preset ultrafast -pix_fmt yuv420p \"{mp4}\"")
                    { UseShellExecute = false, RedirectStandardInput = true, RedirectStandardError = true, CreateNoWindow = true };
                    process = Process.Start(info);
                    if (process == null) continue;
                    process.ErrorDataReceived += (_, e) => { };
                    process.BeginErrorReadLine();
                    break;
                }
                catch { process?.Dispose(); process = null; }
            }
        }

        private static string[] Candidates()
        {
            string root = Path.GetDirectoryName(Application.dataPath);
            string exe = Application.platform == RuntimePlatform.WindowsEditor || Application.platform == RuntimePlatform.WindowsPlayer ? "ffmpeg.exe" : "ffmpeg";
            return new[] { Path.Combine(root, exe), Path.Combine(root, "ffmpeg", "bin", exe), Path.Combine(root, "Tools", exe), exe };
        }

        internal void Write(Texture2D texture)
        {
            string path = Path.Combine(frames, $"frame_{count:D6}.jpg");
            File.WriteAllBytes(path, texture.EncodeToJPG(92));
            count++;
            if (process == null) return;
            try
            {
                var bytes = texture.GetRawTextureData();
                process.StandardInput.BaseStream.Write(bytes, 0, bytes.Length);
            }
            catch { CloseProcess(false); }
        }

        internal void Complete()
        {
            if (completed) return;
            completed = true;
            bool success = CloseProcess(true) && count > 0 && File.Exists(mp4) && new FileInfo(mp4).Length > 0;
            if (success)
            {
                Directory.Delete(frames, true);
                File.Delete(batch);
            }
            else if (File.Exists(mp4)) File.Delete(mp4);
            if (count == 0) { Directory.Delete(frames,true); File.Delete(batch); }
        }

        private bool CloseProcess(bool finish)
        {
            if (process == null) return false;
            try
            {
                if (finish) process.StandardInput.Close();
                if (!finish || !process.WaitForExit(15000)) { if (!process.HasExited) process.Kill(); return false; }
                return process.ExitCode == 0;
            }
            catch { try { if (!process.HasExited) process.Kill(); } catch { } return false; }
            finally { process.Dispose(); process = null; }
        }

        public void Dispose() => Complete();
    }
}
