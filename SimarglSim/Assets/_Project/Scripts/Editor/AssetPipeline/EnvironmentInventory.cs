using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Simargl.World;

namespace Simargl.Editor
{
    internal static class EnvironmentInventory
    {
        internal const string Art="Assets/_Project/Art/";
        internal const string Pack=Art+"Environment/TreePack/";
        internal const string Menu="SIMARGL/Art Pipeline/";
        internal const string Output="Logs/Art/";
        internal static string[] Files()=>new[]{"Assets/SOURCE","Assets/TEXTURES",Pack.TrimEnd('/')}.Where(Directory.Exists)
            .SelectMany(d=>Directory.GetFiles(d,"*",SearchOption.AllDirectories)).Where(f=>!f.EndsWith(".meta")).Select(f=>f.Replace('\\','/')).OrderBy(f=>f).ToArray();
        internal static void Save(string name,IEnumerable<string> report)
        {
            Directory.CreateDirectory(Output);
            File.WriteAllLines(Output+name+".tsv",report,System.Text.Encoding.UTF8);
            Debug.Log("SIMARGL "+Output+name+".tsv");
        }
        internal static void Folder(string path)
        {
            path=path.TrimEnd('/');
            if(AssetDatabase.IsValidFolder(path))return;
            var parent=path.Substring(0,path.LastIndexOf('/'));
            Folder(parent);
            if(string.IsNullOrEmpty(AssetDatabase.CreateFolder(parent,Path.GetFileName(path))))throw new IOException(path);
        }
        static string Category(string key)
        {
            if(key.StartsWith("Rocks"))return "Rock";
            if(key.StartsWith("Tree_Trunk_01")||key.StartsWith("Tree_Branches_01"))return "EvergreenConifer";
            if(key=="Background_Tree_Atlas.008")return "Grass";
            if(key=="Background_Tree_Atlas.010"||key=="Background_Tree_Atlas.012")return "Shrub";
            if(key=="Background_Tree_Atlas.009")return "EvergreenConifer";
            return "NeedsReview";
        }

        [MenuItem(Menu+"Scan New Assets")]
        [MenuItem(Menu+"Validate Texture Imports")]
        public static void Scan()
        {
            var log=new List<string>{"file\ttype\tnode\tkind\ttriangles\tbounds m\tpivot\timport scale\tscale\tnormal\ttangent\tuv0\tsubmeshes\tslots\tLOD\tdependencies\tshader / recommendation"};
            var imports=new List<string>{"file\twidth\theight\tsRGB\ttype\talpha\tmips\tstream\taniso\tformat\tcheck"};
            foreach(var path in Files().Concat((AssetDatabase.IsValidFolder(Art+"Textures")?AssetDatabase.FindAssets("t:Texture2D",new[]{Art+"Textures"}):Array.Empty<string>()).Select(AssetDatabase.GUIDToAssetPath)).Distinct())
            {
                var asset=AssetDatabase.LoadMainAssetAtPath(path);
                var importer=AssetImporter.GetAtPath(path);
                if(asset is Texture2D tex && importer is TextureImporter t)
                {
                    string k=path.ToLowerInvariant();
                    bool normal=k.Contains("normal"),linear=normal||k.Contains("roughness")||k.Contains("opacity")||k.Contains("_ao")||k.Contains("_mask");
                    bool warn=linear==t.sRGBTexture || !t.mipmapEnabled || normal && t.textureType!=TextureImporterType.NormalMap;
                    imports.Add($"{path}\t{tex.width}\t{tex.height}\t{t.sRGBTexture}\t{t.textureType}\t{t.DoesSourceTextureHaveAlpha()}\t{tex.mipmapCount}\t{t.streamingMipmaps}\t{tex.anisoLevel}\t{tex.format}\t{(warn?"Review":"OK")}");
                    continue;
                }
                if(!(asset is GameObject root)){log.Add(path+"\t"+Path.GetExtension(path)+"\t"+(asset?asset.GetType().Name:"not imported")+"\tReview source");continue;}
                foreach(var r in root.GetComponentsInChildren<MeshRenderer>(true))
                {
                    var mesh=r.GetComponent<MeshFilter>()?.sharedMesh;
                    if(!mesh){log.Add(path+"\tMissingMesh\t"+r.name);continue;}
                    var slots=r.sharedMaterials;
                    var maps=slots.Where(m=>m).SelectMany(m=>m.GetTexturePropertyNames().Select(p=>m.GetTexture(p))).Where(x=>x).Select(AssetDatabase.GetAssetPath).Distinct();
                    var shaders=string.Join(",",slots.Select(m=>m&&m.shader?m.shader.name:"missing"));
                    int triangles=0;
                    for(int i=0;i<mesh.subMeshCount;i++)if(mesh.GetTopology(i)==MeshTopology.Triangles)triangles+=(int)mesh.GetIndexCount(i)/3;
                    var kind=Category(r.name);
                    string use=kind=="NeedsReview"?"Review":path.EndsWith(".fbx")?"Build HDRP prefab":"Check duplicate";
                    if(r.name=="Background_Tree_Atlas"||r.name=="Background_Tree_Atlas.006")use="Discarded polygon in importer log";
                    log.Add(string.Join("\t",path,Path.GetExtension(path),r.name,kind,triangles,r.bounds.size.ToString("F3"),(r.transform.position-r.bounds.center).ToString("F3"),(importer as ModelImporter)?.globalScale,r.transform.lossyScale.ToString("F4"),mesh.HasVertexAttribute(VertexAttribute.Normal),mesh.HasVertexAttribute(VertexAttribute.Tangent),mesh.HasVertexAttribute(VertexAttribute.TexCoord0),mesh.subMeshCount,string.Join(",",slots.Select(m=>m?m.name:"missing")),r.GetComponentInParent<LODGroup>()?.lodCount??0,string.Join(",",maps),shaders+" "+use));
                }
            }
            Save("Models",log);Save("Textures",imports);
        }

        [MenuItem(Menu+"Audit Asset Dependencies")]
        public static void Dependencies()
        {
            var files=new HashSet<string>(Files());
            var rows=new List<string>{"asset\tdepends on"};
            foreach(string p in AssetDatabase.GetAllAssetPaths().Where(p=>p.StartsWith("Assets/")&&!AssetDatabase.IsValidFolder(p)))
            foreach(string dep in AssetDatabase.GetDependencies(p,false))
                if(files.Contains(p)||files.Contains(dep))rows.Add(p+"\t"+dep);
            Save("Dependencies",rows);
        }

        static string[] Plan()
        {
            var plan=new List<string>();
            foreach(string p in Files().Where(p=>!p.StartsWith(Pack)))
            {
                var id=AssetDatabase.AssetPathToGUID(p);
                var dst=Pack+p.Substring(7);
                bool known=p.StartsWith("Assets/SOURCE/Tree_Pack.")||p.StartsWith("Assets/TEXTURES/")&&TreePackBuilder.SourceNames.Contains(Path.GetFileNameWithoutExtension(p),StringComparer.OrdinalIgnoreCase);
                bool blocked=!known||string.IsNullOrEmpty(id)||p.Contains("/Resources/")||File.Exists(dst)||!AssetDatabase.LoadMainAssetAtPath(p)||AssetDatabase.GetLabels(AssetDatabase.LoadMainAssetAtPath(p)).Length>0;
                plan.Add((blocked?"Hold":"Move")+"\t"+id+"\t"+p+"\t"+dst);
            }
            return plan.ToArray();
        }

        [MenuItem(Menu+"Organize Assets - Dry Run")]
        public static void DryRun()=>Save("Plan",Plan());

        [MenuItem(Menu+"Organize Assets")]
        public static void Organize()
        {
            var plan=Plan();
            if(plan.Length==0)return;
            if(!File.Exists(Output+"Plan.tsv")||!plan.SequenceEqual(File.ReadAllLines(Output+"Plan.tsv")))throw new InvalidOperationException("Run and review Organize Assets - Dry Run first.");
            if(plan.Any(p=>p.StartsWith("Hold")))throw new InvalidOperationException("Review blocked files in Plan.tsv");
            foreach(var scene in Enumerable.Range(0,UnityEngine.SceneManagement.SceneManager.sceneCount).Select(UnityEngine.SceneManagement.SceneManager.GetSceneAt))
                if(scene.isDirty)throw new InvalidOperationException("Unsaved scene "+scene.name);
            var moved=new Stack<string[]>();
            try
            {
                foreach(var row in plan)
                {
                    var a=row.Split('\t');
                    Folder(a[3].Substring(0,a[3].LastIndexOf('/')));
                    var err=AssetDatabase.MoveAsset(a[2],a[3]);
                    if(err.Length>0)throw new IOException(err);
                    moved.Push(a);
                    if(AssetDatabase.AssetPathToGUID(a[3])!=a[1])throw new IOException("GUID "+a[3]);
                }
            }
            catch
            {
                foreach(var a in moved)
                {
                    var err=AssetDatabase.MoveAsset(a[3],a[2]);
                    if(err.Length>0)Debug.LogError(err);
                }
                throw;
            }
            Save("Moved",plan);
        }
    }
}
