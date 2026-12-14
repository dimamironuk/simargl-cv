using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Simargl.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.Profiling;
using Object=UnityEngine.Object;

namespace Simargl.Editor
{
    public static class ArtDiagnostics
    {
        const string ScenePath="Assets/_Project/Scenes/Environment_ArtValidation.unity";
        [MenuItem("SIMARGL/Environment/Create Art Validation Scene")]
        public static void Create()
        {
            if(File.Exists(ScenePath))return;
            var prev=SceneManager.GetActiveScene();
            var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Additive);
            try
            {
                SceneManager.SetActiveScene(scene);
                var root=new GameObject("Environment Art");
                var stage=root.AddComponent<EnvironmentArtValidation>();
                var world=root.GetComponent<ForestTerrainGenerator>();
                world.MaxBiomeProps=10000;world.size=new Vector3(1000,80,1000);
                world.detailRes=512;world.heightmapRes=513;
                stage.Library=AssetDatabase.LoadAssetAtPath<LandscapeLibrary>("Assets/_Project/Configs/SeasonalLandscape.asset");
                stage.Profiles=FindProfiles();
                stage.Samples=AssetDatabase.FindAssets("t:Prefab",new[]{TreePackBuilder.Prefabs.TrimEnd('/')}).Select(g=>AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(g))).OrderBy(p=>p.name).ToArray();
                var go=new GameObject("Art Camera");go.tag="MainCamera";
                stage.Viewer=go.AddComponent<Camera>();stage.Viewer.farClipPlane=4800;stage.Viewer.nearClipPlane=.08f;
                var hd=go.GetComponent<HDAdditionalCameraData>()??go.AddComponent<HDAdditionalCameraData>();
                hd.antialiasing=HDAdditionalCameraData.AntialiasingMode.TemporalAntialiasing;
                hd.taaSharpenStrength=.28f;hd.taaAntiHistoryRinging=true;
                if(!EditorSceneManager.SaveScene(scene,ScenePath))throw new IOException(ScenePath);
            }
            finally{SceneManager.SetActiveScene(prev);EditorSceneManager.CloseScene(scene,true);}
        }

        private static BiomeProfile[] FindProfiles()
        {
            return AssetDatabase.FindAssets("t:BiomeProfile",new[]{"Assets/_Project"})
                .Select(g=>AssetDatabase.LoadAssetAtPath<BiomeProfile>(AssetDatabase.GUIDToAssetPath(g)))
                .Where(p=>p)
                .OrderByDescending(p=>p.name=="Biome_SummerForest")
                .ThenBy(p=>p.name)
                .ThenBy(p=>AssetDatabase.GetAssetPath(p))
                .ToArray();
        }

        [MenuItem("SIMARGL/Environment/Refresh Selected Art Validation Profiles")]
        private static void RefreshProfiles()
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode)return;
            var go=Selection.activeGameObject;
            var stage=go?go.GetComponent<EnvironmentArtValidation>():null;
            if(!stage||EditorUtility.IsPersistent(stage)||!stage.gameObject.scene.IsValid()||stage.gameObject.scene.path!=ScenePath)
            {
                Debug.LogWarning("Select the Environment Art object in Environment_ArtValidation.unity.");
                return;
            }
            var selected=stage.Profiles!=null&&stage.Index>=0&&stage.Index<stage.Profiles.Length?stage.Profiles[stage.Index]:null;
            Undo.RecordObject(stage,"Refresh art validation profiles");
            stage.Profiles=FindProfiles();
            stage.Index=Mathf.Max(0,Array.IndexOf(stage.Profiles,selected));
            EditorUtility.SetDirty(stage);
            EditorSceneManager.MarkSceneDirty(stage.gameObject.scene);
            Debug.Log("Art profiles found: "+stage.Profiles.Length,stage);
        }

        [MenuItem("SIMARGL/Diagnostics/Audit Runtime Resources")]
        [MenuItem("SIMARGL/Diagnostics/Validate Camera References")]
        [MenuItem("SIMARGL/Diagnostics/Generate Stability Report")]
        public static void Stability()
        {
            var rows=new List<string>{"Play="+Application.isPlaying+" scene="+SceneManager.GetActiveScene().path,
                "pipeline="+GraphicsSettings.currentRenderPipeline+" color="+QualitySettings.activeColorSpace+" batcher="+GraphicsSettings.useScriptableRenderPipelineBatching,
                "managed="+Profiler.GetMonoUsedSizeLong()+" allocated="+Profiler.GetTotalAllocatedMemoryLong()+" graphics="+Profiler.GetAllocatedMemoryForGraphicsDriver()};
            foreach(var c in Object.FindObjectsOfType<Camera>(true))
                rows.Add($"Camera {c.name} active={c.isActiveAndEnabled} target={c.targetTexture} HDRP={c.TryGetComponent<HDAdditionalCameraData>(out _)} display={c.targetDisplay} mask={c.cullingMask}");
            foreach(var t in new[]{typeof(Material),typeof(Texture2D),typeof(RenderTexture),typeof(TerrainData),typeof(Mesh),typeof(VolumeProfile)})
            {
                var runtime=Resources.FindObjectsOfTypeAll(t).Where(o=>!EditorUtility.IsPersistent(o)).ToArray();
                rows.Add(t.Name+" nonpersistent="+runtime.Length+" bytes="+runtime.Sum(Profiler.GetRuntimeMemorySizeLong));
            }
            foreach(var s in SceneManager.GetActiveScene().GetRootGameObjects())
            foreach(var t in s.GetComponentsInChildren<Transform>(true))
                if(GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject)>0)rows.Add("Missing script "+t.name);
            EnvironmentInventory.Save("Stability",rows);
        }

        [MenuItem("SIMARGL/Graphics/Audit HDRP")]
        [MenuItem("SIMARGL/Graphics/Validate Materials")]
        public static void Check()
        {
            LandscapeGraphicsTools.Audit();
            var rows=new List<string>();
            foreach(var id in AssetDatabase.FindAssets("t:Prefab",new[]{"Assets/_Project"}))
            {
                var path=AssetDatabase.GUIDToAssetPath(id);var p=AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if(!p){rows.Add("Missing "+path);continue;}
                foreach(var node in p.GetComponentsInChildren<Transform>(true))
                {
                    var go=node.gameObject;
                    if(GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(go)>0||PrefabUtility.GetPrefabInstanceStatus(go)==PrefabInstanceStatus.MissingAsset)rows.Add("Broken "+path);
                    if(go.TryGetComponent<MeshFilter>(out var f)&&!f.sharedMesh)rows.Add("Missing mesh "+path);
                    if(go.TryGetComponent<MeshRenderer>(out var r)&&r.sharedMaterials.Any(m=>!m||!m.shader||!m.shader.isSupported||m.shader.name.Contains("ErrorShader")))rows.Add("Material "+path);
                }
                if(path.StartsWith(TreePackBuilder.Prefabs))rows.Add(path+" "+PlantGeometry.Measure(p).size);
            }
            foreach(var s in new[]{Resources.Load<Shader>("Vegetation"),Resources.Load<Shader>("LandscapeTerrain"),Shader.Find("HDRP/Lit")})
            {
                if(!s){rows.Add("Missing shader");continue;}
                rows.Add(s.name+" supported="+s.isSupported);
                foreach(var msg in ShaderUtil.GetShaderMessages(s))rows.Add(msg.severity+" "+msg.message);
            }
            EnvironmentInventory.Save("References",rows);
        }
    }
}
