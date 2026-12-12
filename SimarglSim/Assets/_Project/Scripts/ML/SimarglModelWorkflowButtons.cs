using System;
using System.Diagnostics;
using System.IO;
using UnityEngine;
using Simargl.Flight;

namespace Simargl.ML
{
    public sealed class SimarglModelWorkflowButtons : MonoBehaviour
    {
        [Header("Scene")]
        [SerializeField] private SequenceRunner sequenceRunner;

        [Header("Training Folder")]
        [SerializeField] private string trainingFolderRelativeToProject = "training";
        [SerializeField] private string pythonRelativePath = "venv/Scripts/python.exe";
        [SerializeField] private string workflowScriptName = "simargl_ml.py";
        [SerializeField] private string baseWeightsName = "yolo26n.pt";
        [SerializeField] private string datasetsFolderName = "datasets";
        [SerializeField] private string practiceVideosFolderName = "practice_videos";

        [Header("Training Settings")]
        [Min(1)] [SerializeField] private int epochs = 50;
        [Min(128)] [SerializeField] private int imageSize = 640;
        [Min(1)] [SerializeField] private int batchSize = 4;
        [Min(2)] [SerializeField] private int maximumSources = 8;

        private Process activeProcess;
        private string trainingRoot;

        private void Awake()
        {
            ResolveReferences();
        }

        private void Update()
        {
            if (activeProcess == null)
                return;

            try
            {
                if (!activeProcess.HasExited)
                    return;

                int exitCode = activeProcess.ExitCode;
                activeProcess.Dispose();
                activeProcess = null;

                if (exitCode == 0)
                    UnityEngine.Debug.Log("[SIMARGL ML] Операцію завершено успішно.");
                else
                    UnityEngine.Debug.LogError("[SIMARGL ML] Python завершився з кодом " + exitCode + ". Перевірте чорне консольне вікно.");
            }
            catch (Exception exception)
            {
                UnityEngine.Debug.LogError("[SIMARGL ML] Не вдалося перевірити Python-процес: " + exception.Message);
                ReleaseProcess();
            }
        }

        public void OnTrainingButtonClicked()
        {
            if (sequenceRunner != null && sequenceRunner.IsRunning)
            {
                UnityEngine.Debug.LogWarning("[SIMARGL ML] Спочатку дочекайтеся завершення запису Perception. Навчання не можна запускати, поки Unity ще записує датасет.");
                return;
            }

            if (!PreparePaths())
                return;

            string datasetsPath = Path.Combine(trainingRoot, datasetsFolderName);
            string weightsPath = Path.Combine(trainingRoot, baseWeightsName);

            if (!Directory.Exists(datasetsPath))
            {
                UnityEngine.Debug.LogError("[SIMARGL ML] Не знайдено папку датасетів: " + datasetsPath);
                return;
            }

            string converterPath = Path.Combine(trainingRoot, "convert_perception_to_yolo.py");
            if (!File.Exists(converterPath))
            {
                UnityEngine.Debug.LogError("[SIMARGL ML] Не знайдено SOLO → YOLO конвертер: " + converterPath);
                return;
            }

            if (!File.Exists(weightsPath))
            {
                UnityEngine.Debug.LogError("[SIMARGL ML] Не знайдено стартову вагу YOLO: " + weightsPath);
                return;
            }

            string arguments =
                Quote(Path.Combine(trainingRoot, workflowScriptName)) +
                " train" +
                " --datasets " + Quote(datasetsPath) +
                " --weights " + Quote(weightsPath) +
                " --epochs " + Mathf.Max(1, epochs) +
                " --imgsz " + Mathf.Max(128, imageSize) +
                " --batch " + Mathf.Max(1, batchSize) +
                " --sources " + Mathf.Max(2, maximumSources);

            StartPython(arguments, "Навчання YOLO на кількох джерелах датасету");
        }

        public void OnPracticeButtonClicked()
        {
            if (!PreparePaths())
                return;

            string videosPath = Path.Combine(trainingRoot, practiceVideosFolderName);
            string weightsPath = Path.Combine(trainingRoot, baseWeightsName);

            Directory.CreateDirectory(videosPath);

            if (!File.Exists(weightsPath))
            {
                UnityEngine.Debug.LogError("[SIMARGL ML] Не знайдено стартову вагу YOLO: " + weightsPath);
                return;
            }

            string arguments =
                Quote(Path.Combine(trainingRoot, workflowScriptName)) +
                " test" +
                " --practice " + Quote(videosPath) +
                " --weights " + Quote(weightsPath) +
                " --conf 0.25";

            StartPython(arguments, "Перевірка YOLO на випадковому практичному відео");
        }

        private void ResolveReferences()
        {
            if (sequenceRunner == null)
                sequenceRunner = FindObjectOfType<SequenceRunner>(true);
        }

        private bool PreparePaths()
        {
            if (activeProcess != null)
            {
                try
                {
                    if (!activeProcess.HasExited)
                    {
                        UnityEngine.Debug.LogWarning("[SIMARGL ML] Інша ML-операція ще виконується. Дочекайтеся її завершення.");
                        return false;
                    }
                    ReleaseProcess();
                }
                catch
                {
                    ReleaseProcess();
                }
            }

            string projectRoot = Directory.GetParent(Application.dataPath).FullName;
            trainingRoot = Path.IsPathRooted(trainingFolderRelativeToProject)
                ? Path.GetFullPath(trainingFolderRelativeToProject)
                : Path.GetFullPath(Path.Combine(projectRoot, trainingFolderRelativeToProject));

            if (!Directory.Exists(trainingRoot))
            {
                UnityEngine.Debug.LogError("[SIMARGL ML] Не знайдено training folder: " + trainingRoot + ". Вкажіть правильний шлях у Inspector.");
                return false;
            }

            string scriptPath = Path.Combine(trainingRoot, workflowScriptName);
            if (!File.Exists(scriptPath))
            {
                UnityEngine.Debug.LogError("[SIMARGL ML] Не знайдено " + scriptPath + ". Скопіюйте simargl_ml.py у training folder.");
                return false;
            }

            return true;
        }

        private void StartPython(string arguments, string operationName)
        {
            string pythonPath = Path.Combine(trainingRoot, pythonRelativePath);
            if (!File.Exists(pythonPath))
            {
                UnityEngine.Debug.LogError("[SIMARGL ML] Не знайдено Python із virtual environment: " + pythonPath + ". Перевірте папку venv або шлях pythonRelativePath у Inspector.");
                return;
            }

            try
            {
                string temporaryRoot = Path.Combine(trainingRoot, "pip-temp");
                string cacheRoot = Path.Combine(trainingRoot, "pip-cache");
                string configRoot = Path.Combine(trainingRoot, ".ultralytics");
                string matplotlibRoot = Path.Combine(trainingRoot, ".matplotlib");
                string torchCacheRoot = Path.Combine(trainingRoot, ".torch");
                Directory.CreateDirectory(temporaryRoot);
                Directory.CreateDirectory(cacheRoot);
                Directory.CreateDirectory(configRoot);
                Directory.CreateDirectory(matplotlibRoot);
                Directory.CreateDirectory(torchCacheRoot);

                ProcessStartInfo startInfo = new ProcessStartInfo
                {
                    FileName = pythonPath,
                    Arguments = "-u " + arguments,
                    WorkingDirectory = trainingRoot,
                    UseShellExecute = false,
                    CreateNoWindow = false,
                    WindowStyle = ProcessWindowStyle.Normal
                };
                startInfo.EnvironmentVariables["TMP"] = temporaryRoot;
                startInfo.EnvironmentVariables["TEMP"] = temporaryRoot;
                startInfo.EnvironmentVariables["TMPDIR"] = temporaryRoot;
                startInfo.EnvironmentVariables["PIP_CACHE_DIR"] = cacheRoot;
                startInfo.EnvironmentVariables["YOLO_CONFIG_DIR"] = configRoot;
                startInfo.EnvironmentVariables["MPLCONFIGDIR"] = matplotlibRoot;
                startInfo.EnvironmentVariables["TORCH_HOME"] = torchCacheRoot;
                startInfo.EnvironmentVariables["PYTHONUTF8"] = "1";

                activeProcess = Process.Start(startInfo);
                if (activeProcess == null)
                {
                    UnityEngine.Debug.LogError("[SIMARGL ML] Windows не зміг запустити Python.");
                    return;
                }

                UnityEngine.Debug.Log("[SIMARGL ML] Запущено: " + operationName + ". Детальний прогрес буде в окремому Python-консольному вікні.");
            }
            catch (Exception exception)
            {
                UnityEngine.Debug.LogError("[SIMARGL ML] Помилка запуску Python: " + exception.Message);
                ReleaseProcess();
            }
        }

        private static string Quote(string value)
        {
            return "\"" + value.Replace("\"", "\\\"") + "\"";
        }

        private void ReleaseProcess()
        {
            if (activeProcess == null)
                return;

            activeProcess.Dispose();
            activeProcess = null;
        }

        private void OnDestroy()
        {
            ReleaseProcess();
        }
    }
}
