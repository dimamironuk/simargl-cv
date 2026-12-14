using System;
using System.IO;
using System.Collections;
using System.Linq;
using System.Reflection;
using System.Globalization;
using Simargl.World;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEditor;
using UnityEditor.SceneManagement;
using Object=UnityEngine.Object;

namespace Simargl.Editor
{
    [InitializeOnLoad]
    public static class ArtBenchmark
    {
        const string Key="Simargl.ArtCheck";
        static readonly string Folder=Path.GetFullPath("../ArtReview/");
        static ArtBenchmark()
        {
            EditorApplication.playModeStateChanged+=state=>
            {
                if(SessionState.GetString(Key,"")=="")return;
                if(state==PlayModeStateChange.EnteredPlayMode)EditorApplication.delayCall+=Start;
                if(state==PlayModeStateChange.EnteredEditMode)Restore();
            };
        }
        static EditorWindow Window()=>EditorWindow.GetWindow(typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView"));
        static PropertyInfo Size(EditorWindow w)=>w.GetType().GetProperty("selectedSizeIndex",BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance);
        public static void Run(string list,int size)
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode||EditorApplication.isCompiling||EditorApplication.isUpdating)throw new InvalidOperationException("Editor busy");
            var scene=AssetDatabase.LoadAssetAtPath<SceneAsset>("Assets/_Project/Scenes/Environment_ArtValidation.unity");
            if(!scene)throw new InvalidOperationException("Create Art Validation Scene first");
            var w=Window();
            SessionState.SetInt(Key+".size",(int)Size(w).GetValue(w));
            SessionState.SetString(Key+".scene",AssetDatabase.GetAssetPath(EditorSceneManager.playModeStartScene)??"");
            SessionState.SetString(Key,list);
            EditorSceneManager.playModeStartScene=scene;
            Size(w).SetValue(w,size);w.Focus();EditorApplication.EnterPlaymode();
        }
        static void Restore()
        {
            var path=SessionState.GetString(Key+".scene","");
            EditorSceneManager.playModeStartScene=string.IsNullOrEmpty(path)?null:AssetDatabase.LoadAssetAtPath<SceneAsset>(path);
            var w=Window();Size(w).SetValue(w,SessionState.GetInt(Key+".size",8));
            SessionState.EraseString(Key);
        }
        static void Start()
        {
            Window().Focus();
            var stage=Object.FindObjectOfType<EnvironmentArtValidation>();
            if(!stage){Debug.LogError("Art validation scene not loaded");EditorApplication.ExitPlaymode();return;}
            stage.StartCoroutine(Guard(stage));
        }
        static IEnumerator Guard(EnvironmentArtValidation stage)
        {
            var run=Measure(stage);
            while(true)
            {
                try{if(!run.MoveNext())break;}
                catch(Exception ex)
                {
                    Debug.LogException(ex);File.AppendAllText(Folder+"Failures.log",ex+"\n");break;
                }
                yield return run.Current;
            }
            EditorApplication.ExitPlaymode();
        }
        static int Count<T>() where T:Object=>Resources.FindObjectsOfTypeAll<T>().Count(o=>!EditorUtility.IsPersistent(o));

        static IEnumerator Measure(EnvironmentArtValidation stage)
        {
            Directory.CreateDirectory(Folder);
            var wait=new WaitForEndOfFrame();
            for(int i=0;i<10;i++)yield return wait;
            var timings=new FrameTiming[1];
            foreach(var row in SessionState.GetString(Key,"").Split(';'))
            {
                var a=row.Split(',');
                var name=a[0];
                if(name=="Camera")
                {
                    var c=stage.Viewer;
                    stage.Viewer=null;stage.Render();
                    var result=stage.Failure+" busy="+stage.Busy;
                    stage.Viewer=c;c.enabled=false;stage.Render();
                    result+="\n"+stage.Failure+" busy="+stage.Busy;
                    c.enabled=true;stage.Render();
                    File.WriteAllText(Folder+"Camera.txt",result+"\nrestored="+(stage.Failure==null&&!stage.Busy&&stage.Terrain));
                    continue;
                }
                stage.Index=Array.FindIndex(stage.Profiles,p=>p.name=="Biome_"+a[1]);
                stage.Weather=(WeatherPreset)int.Parse(a[2]);
                stage.Panorama=a[3]=="pan";
                stage.Sample=a[3].StartsWith("#")?Array.FindIndex(stage.Samples,p=>p.name==a[3].Substring(1)):-1;
                if(a[3].StartsWith("#")&&stage.Sample<0)throw new InvalidOperationException(a[3]);
                stage.Distance=a.Length>5?float.Parse(a[5],CultureInfo.InvariantCulture):3f;
                stage.Quality=(LandscapeQuality)(a.Length>10?int.Parse(a[10]):0);
                stage.Render();
                if(stage.Failure!=null)throw new InvalidOperationException(stage.Failure);
                if(a[3]=="pose")
                {
                    var v=a.Skip(5).Select(x=>float.Parse(x,CultureInfo.InvariantCulture)).ToArray();
                    stage.Pose(v[0],v[1],v[2],v[3],v[4]);
                }
                bool stress=a[3]=="stress";
                for(int j=0;j<(stress?5:40);j++)yield return wait;
                if(stress&&name.EndsWith("0"))
                {
                    yield return Resources.UnloadUnusedAssets();GC.Collect();yield return wait;
                }
                var times=new double[int.Parse(a[4])];double cpu=0,gpu=0;int samples=0;
                double prev=Time.realtimeSinceStartupAsDouble;
                for(int i=0;i<times.Length;i++)
                {
                    FrameTimingManager.CaptureFrameTimings();yield return wait;
                    double now=Time.realtimeSinceStartupAsDouble;
                    times[i]=(now-prev)*1000;prev=now;
                    if(FrameTimingManager.GetLatestTimings(1,timings)>0)
                    {
                        cpu+=timings[0].cpuFrameTime;gpu+=timings[0].gpuFrameTime;samples++;
                    }
                }
                Array.Sort(times);
                var stats=FormattableString.Invariant($"{stage.Profiles[stage.Index].name}\t{stage.GetComponent<EnvironmentWeatherController>().CurrentWeather}\t{Screen.width}x{Screen.height}\t{stage.Quality}\t{times.Length}\t{1000/times.Average():F2}\t{1000/times.Skip((int)(times.Length*.99)).Average():F2}\t{cpu/Math.Max(1,samples):F3}\t{gpu/Math.Max(1,samples):F3}\t{UnityStats.drawCalls}\t{UnityStats.setPassCalls}\t{UnityStats.triangles}\t{Profiler.GetTotalAllocatedMemoryLong()}\t{Profiler.GetMonoUsedSizeLong()}\t{Profiler.GetAllocatedMemoryForGraphicsDriver()}\t{Count<Material>()}\t{Count<Mesh>()}\t{Count<Texture2D>()}\t{Count<TerrainData>()}\t{Count<RenderTexture>()}\t{stage.BuildTime:F2}\t{stage.Terrain.terrainData.treeInstanceCount}\t{stage.Viewer.transform.position}\t{SystemInfo.graphicsDeviceName}");
                if(!stress)
                {
                    var tex=ScreenCapture.CaptureScreenshotAsTexture();
                    try{File.WriteAllBytes(Folder+name+".png",tex.EncodeToPNG());}
                    finally{Object.Destroy(tex);}
                }
                File.WriteAllText(Folder+name+".tsv",stats+"\n");
            }
        }
    }
}
