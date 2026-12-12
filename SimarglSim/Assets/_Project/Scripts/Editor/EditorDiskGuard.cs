using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Simargl.Editor
{
    [InitializeOnLoad]
    internal static class EditorDiskGuard
    {
        private const long MiB = 1024L * 1024;
        private const long StartReserve = 1024 * MiB;
        private const long StopReserve = 512 * MiB;
        private static double nextCheck;
        private static bool stopping;
        private static bool warned;

        static EditorDiskGuard()
        {
            EditorApplication.playModeStateChanged += OnState;
            EditorApplication.update += MonitorSpace;
        }

        [MenuItem("SIMARGL/Check Disk Space")]
        private static void CheckNow()
        {
            string reason = Check(StartReserve, true);
            if (reason != null) Debug.LogWarning(reason);
        }

        private static string Check(long reserve, bool showAll)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string reason = null;
            foreach (var path in new[] { Application.persistentDataPath, Path.GetTempPath(), Application.dataPath })
            {
                if (string.IsNullOrEmpty(path)) continue;
                var root = Path.GetPathRoot(path.Replace(Path.AltDirectorySeparatorChar, Path.DirectorySeparatorChar));
                if (string.IsNullOrEmpty(root) || !seen.Add(root)) continue;
                try
                {
                    var drive = new DriveInfo(root);
                    if (drive.DriveType != DriveType.Fixed) continue;
                    long free = drive.AvailableFreeSpace;
                    string info = $"[SIMARGL] {root} — вільно {free / MiB} МіБ.";
                    if (showAll) Debug.Log(info);
                    if (free < reserve && reason == null)
                        reason = info + $" Резерв для Play Mode — {reserve / MiB} МіБ. Звільніть місце на цьому диску.";
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                {
                    if (!warned || showAll) Debug.LogWarning($"[SIMARGL] {root} — {ex.Message}");
                    warned = true;
                }
            }
            return reason;
        }

        private static void OnState(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredEditMode)
            {
                stopping = false;
                warned = false;
            }
            if (state == PlayModeStateChange.ExitingEditMode) StopIfLow(StartReserve);
        }

        private static void MonitorSpace()
        {
            if (stopping || !EditorApplication.isPlaying || EditorApplication.timeSinceStartup < nextCheck) return;
            nextCheck = EditorApplication.timeSinceStartup + 1.0;
            StopIfLow(StopReserve);
        }

        private static void StopIfLow(long reserve)
        {
            string reason = Check(reserve, false);
            if (reason == null) return;
            stopping = true;
            Debug.LogWarning(reason + " Запит на зупинку Play Mode.");
            EditorApplication.isPlaying = false;
        }
    }
}
