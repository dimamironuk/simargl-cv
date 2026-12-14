using System;
using System.IO;
using System.Text;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace Simargl.Editor
{
    [InitializeOnLoad]
    internal static class LocalEditorDiagnostics
    {
        private static string Folder => Path.Combine(Path.GetDirectoryName(Application.dataPath), "Library", "SimarglLocalDiagnostics");
        private static string Journal => Path.Combine(Folder, "PlayModeTransitions.log");
        private const long MiB = 1024L * 1024;
        private const int TailBytes = 1024 * 1024;

        static LocalEditorDiagnostics()
        {
            EditorApplication.playModeStateChanged += RecordState;
        }

        private static void RecordState(PlayModeStateChange state)
        {
            try
            {
                Directory.CreateDirectory(Folder);
                if (File.Exists(Journal) && new FileInfo(Journal).Length > MiB)
                {
                    var backup = Journal + ".previous";
                    if (File.Exists(backup)) File.Delete(backup);
                    File.Move(Journal, backup);
                }
                var lines = new List<string> { DateTimeOffset.Now.ToString("o") + " " + state, "Scene=" + SceneManager.GetActiveScene().path };
                AppendDiskSpace(lines);
                File.AppendAllLines(Journal, lines);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("SIMARGL local diagnostics: " + ex.Message);
            }
        }

        [MenuItem("SIMARGL/Diagnostics/Export Local Editor Report")]
        private static void Export()
        {
            try
            {
                Directory.CreateDirectory(Folder);
                var rows = new List<string>
                {
                    "Timestamp=" + DateTimeOffset.Now.ToString("o"),
                    "Unity=" + Application.unityVersion,
                    "OS=" + SystemInfo.operatingSystem,
                    "Graphics=" + SystemInfo.graphicsDeviceName,
                    "GraphicsMemoryMiB=" + SystemInfo.graphicsMemorySize,
                    "SystemMemoryMiB=" + SystemInfo.systemMemorySize,
                    "Pipeline=" + GraphicsSettings.currentRenderPipeline,
                    "PlayMode=" + EditorApplication.isPlaying,
                    "Scene=" + SceneManager.GetActiveScene().path,
                    "ManagedUsedMiB=" + Profiler.GetMonoUsedSizeLong()/MiB,
                    "AllocatedMiB=" + Profiler.GetTotalAllocatedMemoryLong()/MiB
                };
                AppendDiskSpace(rows);
                rows.Add("\nPlay Mode transitions:");
                rows.Add(ReadTail(Journal));
                var log = Application.consoleLogPath;
                rows.Add("\nUnity log path: " + log);
                rows.Add("Last 1 MiB of Unity log:");
                rows.Add(ReadTail(log));
                var path = Path.Combine(Folder, "EditorReport_" + DateTime.Now.ToString("yyyyMMdd_HHmmss_fff") + ".txt");
                File.WriteAllLines(path, rows, Encoding.UTF8);
                Debug.Log("SIMARGL local report: " + path);
                EditorUtility.RevealInFinder(path);
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
            }
        }

        private static void AppendDiskSpace(List<string> rows)
        {
            var roots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var path in new[] { Application.dataPath, Application.persistentDataPath, Path.GetTempPath() })
            {
                try
                {
                    if (string.IsNullOrEmpty(path)) continue;
                    var root = Path.GetPathRoot(Path.GetFullPath(path));
                    if (string.IsNullOrEmpty(root) || !roots.Add(root)) continue;
                    var drive = new DriveInfo(root);
                    if (!drive.IsReady) continue;
                    rows.Add("Disk " + root + " freeMiB=" + drive.AvailableFreeSpace/MiB);
                }
                catch (Exception ex)
                {
                    rows.Add("Disk check unavailable: " + ex.Message);
                }
            }
        }

        private static string ReadTail(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return "File unavailable";
            try
            {
                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    long start = Math.Max(0, stream.Length - TailBytes);
                    stream.Seek(start, SeekOrigin.Begin);
                    var buffer = new byte[TailBytes];
                    int total = 0;
                    while (total < buffer.Length)
                    {
                        int count = stream.Read(buffer, total, buffer.Length - total);
                        if (count == 0) break;
                        total += count;
                    }
                    int offset = 0;
                    if (start > 0)
                    {
                        int newline = Array.IndexOf(buffer, (byte)10, 0, total);
                        if (newline >= 0) offset = newline + 1;
                    }
                    return Encoding.UTF8.GetString(buffer, offset, total - offset);
                }
            }
            catch (Exception ex)
            {
                return "Log read failed: " + ex.Message;
            }
        }
    }
}
