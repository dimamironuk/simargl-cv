using System;
using System.Diagnostics;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Simargl.Editor
{
    public sealed class MediaInventoryWindow : EditorWindow
    {
        private Process process;
        private string status = "Готово";
        private string report;
        private string directory;

        [MenuItem("SIMARGL/Media Inventory")]
        private static void ShowWindow() => GetWindow<MediaInventoryWindow>("Медіатека");

        private void OnEnable()
        {
            directory = Path.GetFullPath(Path.Combine(Application.dataPath, "../../training"));
        }

        private void OnGUI()
        {
            EditorGUILayout.LabelField("Локальна перевірка медіафайлів", EditorStyles.boldLabel);
            EditorGUILayout.LabelField("training/storage/inbox");
            EditorGUILayout.HelpBox(status, MessageType.Info);
            using (new EditorGUI.DisabledScope(process != null))
                if (GUILayout.Button("Перевірити файли")) StartScan();
            if (process != null && GUILayout.Button("Скасувати")) StopScan();
            if (File.Exists(report) && GUILayout.Button("Відкрити звіт"))
                Application.OpenURL(new Uri(report).AbsoluteUri);
            var log = Path.Combine(directory, "reports/media/media.log");
            if (File.Exists(log) && GUILayout.Button("Показати журнал"))
                EditorUtility.RevealInFinder(log);
        }

        private void StartScan()
        {
            report = null;
            var python = Path.Combine(directory, ".media-env/Scripts/python.exe");
            if (!File.Exists(python))
            {
                status = "Середовище .media-env відсутнє. Див. README.md.";
                return;
            }
            var info = new ProcessStartInfo(python, "-B -m media_tools scan")
            {
                WorkingDirectory = directory, UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = System.Text.Encoding.UTF8,
                StandardErrorEncoding = System.Text.Encoding.UTF8
            };
            info.EnvironmentVariables["PYTHONUTF8"] = "1";
            try
            {
                process = Process.Start(info);
                stdout = process.StandardOutput.ReadToEndAsync();
                stderr = process.StandardError.ReadToEndAsync();
                status = "Триває перевірка…";
            }
            catch (Exception error)
            {
                StopScan();
                status = error.Message;
            }
        }

        private System.Threading.Tasks.Task<string> stdout, stderr;

        private void Update()
        {
            if (process == null || !process.HasExited || !stdout.IsCompleted || !stderr.IsCompleted) return;
            try
            {
                if (process.ExitCode == 0 || process.ExitCode == 1)
                {
                    var path = stdout.GetAwaiter().GetResult().Trim();
                    if (File.Exists(path) && Path.GetFileName(path) == "index.html")
                        report = path;
                }
                status = report == null ? "Перевірка не вдалася. " + stderr.GetAwaiter().GetResult()
                    : process.ExitCode == 0 ? "Перевірку завершено." : "Є помилки файлів. Відкрийте звіт.";
            }
            catch (Exception error) { status = error.Message; }
            finally { StopScan(); Repaint(); }
        }

        private void OnDisable() => StopScan();

        private void StopScan()
        {
            if (process == null) return;
            try
            {
                if (!process.HasExited)
                {
                    process.Kill();
                    status = "Перевірку скасовано.";
                }
            }
            catch (Exception error) { status = error.Message; }
            finally { process.Dispose(); process = null; }
        }
    }
}
