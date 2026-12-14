using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using UnityEngine.Rendering.HighDefinition;
using static Simargl.Editor.EnvironmentInventory;
using Object=UnityEngine.Object;

namespace Simargl.Editor
{
    internal static class TreePackBuilder
    {
        static readonly string[] Sets={"ROCKS","Tree_Branches_1","Tree_Branches_2","Tree_Trunk_01","Tree_Trunk_02","Background_Tree_Atlas"};
        static bool Alpha(string key)=>key.Contains("Branches")||key.Contains("Atlas");
        static string Map(string key,string role)
        {
            if(key=="ROCKS")return role=="Normal"?"ROCKS_NORMALtest":"ROCKS_"+role.ToUpperInvariant();
            if(key.Contains("Branches")&&(role=="Normal"||role=="Roughness"))return "Tree_Branches_"+role;
            return key+"_"+role;
        }
        internal static IEnumerable<string> SourceNames=>Sets.SelectMany(k=>new[]{"Diffuse","Normal","Roughness"}.Concat(Alpha(k)?new[]{"Opacity"}:k=="ROCKS"?new[]{"AO"}:Array.Empty<string>()).Select(r=>Map(k,r))).Distinct();
        internal static string Prefabs=>Art+"Prefabs/Environment/";
        static string Group(string key)=>key=="ROCKS"?"Rocks/":"Vegetation/";
        static string MatPath(string key)=>Art+"Materials/"+Group(key)+key+".mat";
        static Dictionary<string,string> Sources()=>Files().Where(p=>p.EndsWith(".png",StringComparison.OrdinalIgnoreCase)&&SourceNames.Contains(Path.GetFileNameWithoutExtension(p),StringComparer.OrdinalIgnoreCase)).ToDictionary(Path.GetFileNameWithoutExtension,p=>p,StringComparer.OrdinalIgnoreCase);

        static void Import(string path,bool normal,bool color,bool opacity)
        {
            var t=(TextureImporter)AssetImporter.GetAtPath(path);
            if(t.userData.Length!=0||t.isReadable||t.spriteImportMode!=SpriteImportMode.None||t.textureType!=TextureImporterType.Default)return;
            t.textureType=normal?TextureImporterType.NormalMap:TextureImporterType.Default;
            t.sRGBTexture=color;
            t.mipmapEnabled=true;t.streamingMipmaps=true;t.anisoLevel=4;
            t.filterMode=FilterMode.Trilinear;
            if(opacity){t.alphaIsTransparency=true;t.mipMapsPreserveCoverage=true;t.alphaTestReferenceValue=.43f;}
            t.userData="SIMARGL.TreePack.1";
            t.SaveAndReimport();
        }

        static Color32[] Read(string path,out int width,out int height)
        {
            var raw=new Texture2D(2,2,TextureFormat.RGBA32,false,true);
            try
            {
                if(!raw.LoadImage(File.ReadAllBytes(path)))throw new IOException(path);
                width=raw.width;height=raw.height;return raw.GetPixels32();
            }
            finally{Object.DestroyImmediate(raw);}
        }

        static Texture2D PackMap(string key,string main,string other,bool mask)
        {
            string folder=Art+"Textures/"+Group(key);
            Folder(folder);
            string path=folder+key+(mask?"_Mask":"_Cutout")+".png";
            if(!File.Exists(path))
            {
                var a=Read(main,out int w,out int h);
                int x=0,y=0;
                var b=other==null?null:Read(other,out x,out y);
                for(int i=0;i<a.Length;i++)
                {
                    byte c=b==null?(byte)255:b[i/w*y/h*x+(i%w)*x/w].r;
                    if(mask)a[i]=new Color32(0,c,255,(byte)(255-a[i].r));
                    else a[i].a=c;
                }
                var tex=new Texture2D(w,h,TextureFormat.RGBA32,false,true);
                try{tex.SetPixels32(a);tex.Apply();File.WriteAllBytes(path,tex.EncodeToPNG());}
                finally{Object.DestroyImmediate(tex);}
                AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);
                Import(path,false,!mask,!mask);
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        [MenuItem(EnvironmentInventory.Menu+"Build HDRP Materials")]
        public static void Materials()
        {
            var paths=Sources();
            var log=new List<string>{"material\tbase\tnormal\troughness\topacity\tAO"};
            var library=AssetDatabase.FindAssets("t:LandscapeLibrary").Select(g=>AssetDatabase.LoadAssetAtPath<World.LandscapeLibrary>(AssetDatabase.GUIDToAssetPath(g))).FirstOrDefault();
            foreach(string key in Sets)
            {
                string Src(string role)=>paths[Map(key,role)];
                var dif=Src("Diffuse");var normal=Src("Normal");var rough=Src("Roughness");
                var alpha=Alpha(key)?Src("Opacity"):null;var ao=key=="ROCKS"?Src("AO"):null;
                var path=MatPath(key);
                log.Add(string.Join("\t",path,dif,normal,rough,alpha,ao));
                if(File.Exists(path))continue;
                Import(dif,false,true,false);Import(normal,true,false,false);Import(rough,false,false,false);
                if(ao!=null)Import(ao,false,false,false);
                if(alpha!=null)Import(alpha,false,false,false);
                var color=alpha==null?AssetDatabase.LoadAssetAtPath<Texture2D>(dif):PackMap(key,dif,alpha,false);
                var mask=PackMap(key,rough,ao,true);
                var mat=new Material(Shader.Find("HDRP/Lit")){name=key,enableInstancing=true};
                mat.SetTexture("_BaseColorMap",color);
                mat.SetTexture("_NormalMap",AssetDatabase.LoadAssetAtPath<Texture2D>(normal));
                mat.SetTexture("_MaskMap",mask);
                mat.SetFloat("_Metallic",0);mat.SetFloat("_MetallicRemapMax",0);
                mat.SetFloat("_SmoothnessRemapMin",.045f);mat.SetFloat("_SmoothnessRemapMax",alpha!=null?.48f:.39f);
                mat.SetFloat("_NormalScale",alpha!=null?.64f:.92f);
                if(alpha!=null)
                {
                    mat.SetFloat("_AlphaCutoffEnable",1);mat.SetFloat("_AlphaCutoff",.43f);mat.SetFloat("_AlphaCutoffShadow",.43f);
                    mat.SetFloat("_DoubleSidedEnable",1);mat.SetFloat("_DoubleSidedNormalMode",1);
                    if(library && library.foliage)
                    {
                        mat.SetFloat("_MaterialID",0);mat.SetFloat("_TransmissionEnable",1);mat.SetFloat("_Thickness",.31f);
                        mat.SetFloat("_TransmissionMask",.48f);mat.SetFloat("_SubsurfaceMask",.2f);
                        using(var profile=new SerializedObject(library.foliage))
                            mat.SetFloat("_DiffusionProfileHash",Unity.Mathematics.math.asfloat(profile.FindProperty("profile.hash").intValue));
                    }
                }
                HDMaterial.ValidateMaterial(mat);
                Folder(Art+"Materials/"+Group(key));AssetDatabase.CreateAsset(mat,path);
            }
            Save("Bindings",log);
        }

        static void Prefab(string id,MeshRenderer source,string key,MeshRenderer crown=null)
        {
            string path=Prefabs+id+".prefab";
            if(File.Exists(path))return;
            Folder(path.Substring(0,path.LastIndexOf('/')));
            var go=new GameObject(Path.GetFileName(id));
            try
            {
                var center=source.bounds.center;center.y=source.bounds.min.y;
                void Part(GameObject child,MeshRenderer part,string set)
                {
                    var mesh=part.GetComponent<MeshFilter>().sharedMesh;
                    if(!mesh||mesh.subMeshCount!=1||!mesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.TexCoord0))throw new InvalidDataException(part.name);
                    var parent=Art+"Environment/TreePackMeshes/";
                    Folder(parent);
                    var p=parent+part.name+".asset";
                    if(!File.Exists(p))
                    {
                        var copy=Object.Instantiate(mesh);copy.name=part.name;
                        var vertices=copy.vertices;
                        for(int i=0;i<vertices.Length;i++)vertices[i]=part.transform.TransformPoint(vertices[i])-center;
                        copy.vertices=vertices;
                        var normals=copy.normals;
                        if(normals.Length==vertices.Length)
                        {
                            var rotation=part.worldToLocalMatrix.transpose;
                            for(int i=0;i<normals.Length;i++)normals[i]=rotation.MultiplyVector(normals[i]).normalized;
                            copy.normals=normals;
                        }
                        else copy.RecalculateNormals();
                        copy.RecalculateTangents();copy.RecalculateBounds();
                        AssetDatabase.CreateAsset(copy,p);
                    }
                    child.AddComponent<MeshFilter>().sharedMesh=AssetDatabase.LoadAssetAtPath<Mesh>(p);
                    var renderer=child.AddComponent<MeshRenderer>();
                    renderer.sharedMaterial=AssetDatabase.LoadAssetAtPath<Material>(MatPath(set));
                    if(!renderer.sharedMaterial)throw new InvalidOperationException(set);
                }
                Part(go,source,key);
                if(crown)
                {
                    var leaves=new GameObject("Needles");leaves.transform.SetParent(go.transform,false);
                    Part(leaves,crown,"Tree_Branches_1");
                    var group=go.AddComponent<LODGroup>();
                    group.fadeMode=LODFadeMode.CrossFade;
                    group.SetLODs(new[]{new LOD(.012f,go.GetComponentsInChildren<Renderer>()){fadeTransitionWidth=.13f}});
                    group.RecalculateBounds();
                }
                if(!PrefabUtility.SaveAsPrefabAsset(go,path))throw new IOException(path);
            }
            finally{Object.DestroyImmediate(go);}
        }

        [MenuItem(EnvironmentInventory.Menu+"Build Environment Prefabs")]
        public static void Build()
        {
            Materials();
            var file=Files().Single(p=>p.EndsWith("/Tree_Pack.fbx"));
            var root=AssetDatabase.LoadAssetAtPath<GameObject>(file);
            var parts=root.GetComponentsInChildren<MeshRenderer>(true).ToDictionary(m=>m.name);
            foreach(var part in parts.Values)
            {
                if(part.name.StartsWith("Rocks"))Prefab("Rocks/"+part.name,part,"ROCKS");
                if(!part.name.StartsWith("Tree_Trunk_01"))continue;
                float Separation(MeshRenderer a)=>Vector3.ProjectOnPlane(part.bounds.center-a.bounds.center,Vector3.up).magnitude;
                var crown=parts.Values.Where(r=>r.name.StartsWith("Tree_Branches_01")).OrderBy(Separation).First();
                if(Separation(crown)>1)throw new InvalidDataException("Crown "+part.name);
                Prefab("Trees/Conifer_"+Mathf.RoundToInt(part.bounds.size.y),part,"Tree_Trunk_01",crown);
            }
            foreach(var key in new[]{"008","009","010","011","012"})
            {
                var name=key=="008"?"Grass/DryTuft":key=="009"?"Trees/Sapling":key=="011"?"GroundCover/LowGrowth":"Shrubs/Shrub"+key;
                Prefab(name,parts["Background_Tree_Atlas."+key],"Background_Tree_Atlas");
            }
        }
    }
}
