using System;
using System.IO;
using System.Linq;
using Simargl.Flight;
using Simargl.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Simargl.Editor
{
    public sealed class DronePrefabBuilder : EditorWindow
    {
        private const string PrefabFolder = "Assets/Prefabs/AirborneAssets";
        private enum NoseAxis { PositiveZ, NegativeZ, PositiveX, NegativeX, PositiveY, NegativeY }
        private GameObject first, second;
        private NoseAxis firstAxis, secondAxis;
        private bool removeSceneInstances = true;

        [MenuItem("SIMARGL/Build Airborne Prefabs")]
        private static void Open()
        {
            var window = GetWindow<DronePrefabBuilder>("Airborne Prefabs");
            window.FindCandidates();
        }

        [MenuItem("SIMARGL/Build Shahed Prefab From Selected Model")]
        private static void Build()
        {
            var window = GetWindow<DronePrefabBuilder>("Airborne Prefabs");
            window.first = Selection.activeObject as GameObject;
        }

        private void FindCandidates()
        {
            var selected = Selection.gameObjects.Where(HasVisual).ToArray();
            if (selected.Length > 0) first = selected[0];
            if (selected.Length > 1) second = selected[1];
            var objects = UnityEngine.Object.FindObjectsOfType<GameObject>(true).Where(o => o.scene.IsValid() && HasVisual(o)).ToArray();
            if (!first) first = objects.FirstOrDefault(o => Matches(o.name,"model01","model 01","shahed","delta","class0","class 0"));
            if (!second) second = objects.FirstOrDefault(o => o != first && Matches(o.name,"model02","model 02","cruise","class1","class 1","aircraft 02"));
            if (!first) first = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabFolder + "/Model01.prefab");
            if (!second) second = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabFolder + "/Model02.prefab");
        }

        private static bool Matches(string name, params string[] keys) => keys.Any(key => name.IndexOf(key,StringComparison.OrdinalIgnoreCase)>=0);
        private static bool HasVisual(GameObject obj) => obj && obj.GetComponentInChildren<Renderer>(true) && !obj.GetComponentInChildren<Camera>(true) && !obj.GetComponentInChildren<Terrain>(true) && !obj.GetComponentInChildren<Canvas>(true);

        private void OnGUI()
        {
            EditorGUILayout.HelpBox("Choose both visual models. Confirm the nose axis in each source model's local coordinates. Prefab roots will face +Z.",MessageType.Info);
            first = (GameObject)EditorGUILayout.ObjectField("Model 01 / Class 0",first,typeof(GameObject),true);
            firstAxis = (NoseAxis)EditorGUILayout.EnumPopup("Source nose",firstAxis);
            second = (GameObject)EditorGUILayout.ObjectField("Model 02 / Class 1",second,typeof(GameObject),true);
            secondAxis = (NoseAxis)EditorGUILayout.EnumPopup("Source nose",secondAxis);
            removeSceneInstances = EditorGUILayout.Toggle("Remove source instances",removeSceneInstances);
            if (GUILayout.Button("Find scene candidates")) FindCandidates();
            using (new EditorGUI.DisabledScope(!HasVisual(first) || !HasVisual(second) || first == second || EditorApplication.isPlaying))
            {
                if (GUILayout.Button("Build and connect pool"))
                {
                    try { BuildBoth(); }
                    catch (Exception error) { Debug.LogException(error); EditorUtility.DisplayDialog("SIMARGL",error.Message,"OK"); }
                }
            }
        }

        private void BuildBoth()
        {
            if (first.transform.IsChildOf(second.transform) || second.transform.IsChildOf(first.transform)) throw new InvalidOperationException("Choose separate model roots.");
            Directory.CreateDirectory(PrefabFolder);
            AssetDatabase.Refresh();
            var a = SaveModel(first,firstAxis,"Model01");
            var b = SaveModel(second,secondAxis,"Model02");
            if (!a || !b) throw new InvalidOperationException("Prefab creation failed.");
            var generator = UnityEngine.Object.FindObjectOfType<ForestTerrainGenerator>(true);
            if (!generator) throw new InvalidOperationException("ForestTerrainGenerator is missing.");
            var pool = UnityEngine.Object.FindObjectOfType<AirborneObjectPool>(true);
            if (!pool) pool = Undo.AddComponent<AirborneObjectPool>(generator.gameObject);
            Undo.RecordObject(pool,"Configure airborne pool");
            SetEntry(pool,0,a);
            SetEntry(pool,1,b);
            var runner = UnityEngine.Object.FindObjectOfType<SequenceRunner>(true);
            if (!runner) runner = Undo.AddComponent<SequenceRunner>(generator.gameObject);
            Undo.RecordObject(runner,"Connect airborne pool");
            runner.pool = pool;
            runner.terrain = generator;
            if (!runner.environment) runner.environment = UnityEngine.Object.FindObjectOfType<EnvironmentWeatherController>(true);
            if (!runner.cam) runner.cam = Camera.main;
            EditorUtility.SetDirty(pool);
            EditorUtility.SetDirty(runner);
            if (removeSceneInstances)
            {
                RemoveSource(first,runner,pool);
                RemoveSource(second,runner,pool);
            }
            EditorSceneManager.MarkSceneDirty(generator.gameObject.scene);
            AssetDatabase.SaveAssets();
            Selection.activeGameObject = pool.gameObject;
            first = a; second = b;
            Debug.Log("Airborne prefabs and pool configured. Save the scene.");
        }

        private static void SetEntry(AirborneObjectPool pool,int id,GameObject prefab)
        {
            var entry = pool.entries.FirstOrDefault(e => e != null && e.classId == id);
            if (entry == null) { entry = new AirborneObjectPool.Entry { classId = id }; pool.entries.Add(entry); }
            entry.prefab = prefab;
            entry.className = "model_"+(id+1).ToString("D2");
            entry.capacity = Mathf.Max(1,entry.capacity);
        }

        private static void RemoveSource(GameObject source,SequenceRunner runner,AirborneObjectPool pool)
        {
            if (!source || EditorUtility.IsPersistent(source)) return;
            if (runner.transform.IsChildOf(source.transform) || pool.transform.IsChildOf(source.transform) || source.GetComponentInChildren<LandscapePreview>(true))
                throw new InvalidOperationException("Selected model contains scene systems; choose only the visual root.");
            if (runner.flight && runner.flight.transform.IsChildOf(source.transform)) runner.flight = null;
            if (runner.telemetry && runner.telemetry.transform.IsChildOf(source.transform)) runner.telemetry = null;
            Undo.DestroyObjectImmediate(source);
        }

        private static GameObject SaveModel(GameObject source,NoseAxis axis,string name)
        {
            string path = PrefabFolder + "/" + name + ".prefab";
            if (AssetDatabase.GetAssetPath(source) == path && axis == NoseAxis.PositiveZ) return source;
            var root = new GameObject(name);
            try
            {
                var visual = UnityEngine.Object.Instantiate(source,root.transform);
                visual.name = "Visual";
                visual.SetActive(true);
                visual.transform.localPosition = Vector3.zero;
                Vector3 nose = AxisVector(axis);
                Vector3 up = Mathf.Abs(Vector3.Dot(nose,Vector3.up)) > .9f ? Vector3.forward : Vector3.up;
                visual.transform.localRotation = Quaternion.Inverse(Quaternion.LookRotation(nose,up));
                visual.transform.localScale = EditorUtility.IsPersistent(source) ? source.transform.localScale : source.transform.lossyScale;
                foreach (var controller in visual.GetComponentsInChildren<DroneFlightController>(true)) UnityEngine.Object.DestroyImmediate(controller);
                foreach (var metadata in visual.GetComponentsInChildren<DroneMotionMetadata>(true)) UnityEngine.Object.DestroyImmediate(metadata);
                var renderers = visual.GetComponentsInChildren<Renderer>(true);
                if (renderers.Length == 0) throw new InvalidOperationException("Model has no renderers.");
                var bounds = renderers[0].bounds;
                foreach (var renderer in renderers) bounds.Encapsulate(renderer.bounds);
                visual.transform.position -= bounds.center;
                var box = root.AddComponent<BoxCollider>();
                box.size = bounds.size;
                box.enabled = false;
                foreach (var collider in visual.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
                foreach (var body in visual.GetComponentsInChildren<Rigidbody>(true)) { body.isKinematic = true; body.useGravity = false; }
                return PrefabUtility.SaveAsPrefabAsset(root,path);
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        private static Vector3 AxisVector(NoseAxis axis)
        {
            switch (axis)
            {
                case NoseAxis.NegativeZ: return Vector3.back;
                case NoseAxis.PositiveX: return Vector3.right;
                case NoseAxis.NegativeX: return Vector3.left;
                case NoseAxis.PositiveY: return Vector3.up;
                case NoseAxis.NegativeY: return Vector3.down;
                default: return Vector3.forward;
            }
        }
    }
}
