using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Simargl.World;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace Simargl.Editor
{
    public static class LandscapeGraphicsTools
    {
        private const string Menu="SIMARGL/Graphics/";
        private static string Root => Path.GetDirectoryName(AssetDatabase.GUIDToAssetPath(AssetDatabase.FindAssets("LandscapeGraphicsTools t:MonoScript").First())).Replace('\\','/').Replace("/Scripts/Editor","");
        private static string Configs=>Root+"/Configs/Graphics";
        private static string QualityPath=>Configs+"/Resources/SIMARGL/Quality";
        private static string[] Find(string filter)=>AssetDatabase.FindAssets(filter,new[]{"Assets"}).Select(AssetDatabase.GUIDToAssetPath).Distinct().OrderBy(x=>x).ToArray();

        private static void Folder(string path)
        {
            if(AssetDatabase.IsValidFolder(path))return;
            var parent=Path.GetDirectoryName(path).Replace('\\','/');
            Folder(parent);
            AssetDatabase.CreateFolder(parent,Path.GetFileName(path));
        }

        [MenuItem(Menu+"Build Graphics Quality Profiles")]
        [MenuItem(Menu+"Build Quality Profiles")]
        public static void Profiles()
        {
            Folder(QualityPath);
            Folder(Configs+"/Water");
            foreach(LandscapeQuality mode in Enum.GetValues(typeof(LandscapeQuality)))
            {
                var path=QualityPath+"/"+mode+".asset";
                if(File.Exists(path))continue;
                var asset=ScriptableObject.CreateInstance<GraphicsQualityProfile>();
                asset.Preset(mode);
                AssetDatabase.CreateAsset(asset,path);
            }
            var icePath=Configs+"/Water/Ice.mat";
            var ice=AssetDatabase.LoadAssetAtPath<Material>(icePath);
            if(!ice)
            {
                ice=new Material(Shader.Find("HDRP/Lit"));
                ice.SetColor("_BaseColor",new Color(.42f,.59f,.66f));
                ice.SetFloat("_Smoothness",.88f);
                ice.SetFloat("_CoatMask",.55f);
                var layer=Find("snow_floor t:TerrainLayer").Select(AssetDatabase.LoadAssetAtPath<TerrainLayer>).FirstOrDefault();
                if(layer){ice.SetTexture("_NormalMap",layer.normalMapTexture);ice.SetFloat("_NormalScale",.09f);}
                HDMaterial.ValidateMaterial(ice);
                AssetDatabase.CreateAsset(ice,icePath);
            }
            foreach(WaterKind kind in Enum.GetValues(typeof(WaterKind)))
            {
                string path=Configs+"/Water/"+kind+".asset";
                if(File.Exists(path))continue;
                var p=ScriptableObject.CreateInstance<WaterProfile>();
                p.Kind=kind;p.Ice=ice;
                switch(kind)
                {
                    case WaterKind.Coast:p.WaveStrength=1;p.Transparency=9;p.Foam=.72f;break;
                    case WaterKind.River:p.CurrentKmh=5;p.WaveStrength=.55f;p.Foam=.55f;break;
                    case WaterKind.Pond:p.WaveStrength=.14f;p.Transparency=2;p.Foam=0;break;
                    case WaterKind.Marsh:p.Scattering=new Color(.22f,.24f,.09f);p.Turbidity=.92f;p.Caustics=false;p.WaveStrength=.09f;p.Foam=0;break;
                    case WaterKind.Puddle:p.WaveStrength=.02f;p.Foam=0;p.Caustics=false;p.Transparency=.5f;break;
                }
                AssetDatabase.CreateAsset(p,path);
            }
            AssetDatabase.SaveAssets();
        }

        [MenuItem(Menu+"Build PBR Materials")]
        public static void Materials()
        {
            Folder(Configs+"/Surfaces");
            foreach(var path in Find("t:TerrainLayer"))
            {
                var l=AssetDatabase.LoadAssetAtPath<TerrainLayer>(path);
                if(!l || !l.name.StartsWith("SIMARGL_") || !l.diffuseTexture || !l.normalMapTexture || !l.maskMapTexture)continue;
                string output=Configs+"/Surfaces/"+l.name+".mat";
                if(File.Exists(output))continue;
                var mat=new Material(Shader.Find("HDRP/Lit")){enableInstancing=true};
                mat.SetTexture("_BaseColorMap",l.diffuseTexture);
                mat.SetTexture("_NormalMap",l.normalMapTexture);
                mat.SetTexture("_MaskMap",l.maskMapTexture);
                mat.SetFloat("_Metallic",0);
                mat.SetFloat("_SmoothnessRemapMax",.8f);
                HDMaterial.ValidateMaterial(mat);
                AssetDatabase.CreateAsset(mat,output);
            }
            AssetDatabase.SaveAssets();
        }

        [MenuItem(Menu+"Optimize Texture Imports")]
        public static void Imports()
        {
            foreach(string path in Find("t:TerrainLayer"))
            {
                var l=AssetDatabase.LoadAssetAtPath<TerrainLayer>(path);
                if(!l || !l.name.StartsWith("SIMARGL_") || !l.normalMapTexture)continue;
                foreach(var t in new[]{l.diffuseTexture,l.maskMapTexture,l.normalMapTexture})
                {
                    if(!t || !(AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(t)) is TextureImporter importer))continue;
                    bool normal=t==l.normalMapTexture;
                    bool srgb=t==l.diffuseTexture;
                    if(Valid(importer,normal,srgb))continue;
                    importer.textureType=normal?TextureImporterType.NormalMap:TextureImporterType.Default;
                    importer.sRGBTexture=srgb;
                    importer.mipmapEnabled=importer.streamingMipmaps=true;
                    importer.textureCompression=TextureImporterCompression.CompressedHQ;
                    importer.anisoLevel=8;
                    importer.SaveAndReimport();
                }
            }
        }

        private static bool Valid(TextureImporter i,bool normal,bool srgb)=>i.mipmapEnabled && i.streamingMipmaps && i.anisoLevel>=4 &&
            i.sRGBTexture==srgb && (i.textureType==TextureImporterType.NormalMap)==normal && i.textureCompression!=TextureImporterCompression.Uncompressed;

        private static void CheckRefs(UnityEngine.Object asset,StringBuilder log)
        {
            using(var obj=new SerializedObject(asset))
            {
                var it=obj.GetIterator();
                while(it.Next(true))
                    if(it.propertyType==SerializedPropertyType.ObjectReference && !it.objectReferenceValue && it.objectReferenceInstanceIDValue!=0)
                        log.AppendLine("Missing reference "+AssetDatabase.GetAssetPath(asset)+" "+it.propertyPath);
            }
        }

        [MenuItem(Menu+"Validate Biome Profiles")]
        [MenuItem(Menu+"Validate Vegetation LODs")]
        [MenuItem(Menu+"Validate HDRP Settings")]
        [MenuItem(Menu+"Audit Project Graphics")]
        [MenuItem(Menu+"Generate Graphics Report")]
        public static void Audit()
        {
            var log=new StringBuilder();
            var pipeline=GraphicsSettings.currentRenderPipeline as HDRenderPipelineAsset;
            if(!pipeline)log.AppendLine("Missing HDRP asset");
            else
            {
                var h=pipeline.currentPlatformRenderPipelineSettings;
                log.AppendLine($"{pipeline.name} Water {h.supportWater} SSR {h.supportSSR} SSS {h.supportSubsurfaceScattering} Clouds {h.supportVolumetricClouds} SRP Batcher {GraphicsSettings.useScriptableRenderPipelineBatching}");
            }
            log.AppendLine("Quality "+QualitySettings.names[QualitySettings.GetQualityLevel()]+" Streaming "+QualitySettings.streamingMipmapsActive);
            foreach(var path in Find("t:VolumeProfile"))
            {
                var v=AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
                if(v)log.AppendLine(path+" "+string.Join(", ",v.components.Select(c=>c?c.name:"Missing component")));
            }
            foreach(var path in Find("t:BiomeProfile"))
            {
                var b=AssetDatabase.LoadAssetAtPath<BiomeProfile>(path);
                if(!b)continue;
                CheckRefs(b,log);
                int layers=b.TerrainLayers.Count(r=>r!=null && r.Enabled && r.Layer);
                log.AppendLine($"{path} layers {layers} props {b.Props.Count} details {b.Details.Count}");
                if(layers<1 || layers>8 || b.TerrainLayers.Any(r=>r==null || r.Enabled && (!r.Layer || !r.Layer.diffuseTexture)))log.AppendLine("Invalid TerrainLayer configuration");
                if(b.Atmosphere.AllowedWeather.Count==0)log.AppendLine("Empty weather list");
                if(b.Props.Any(r=>r==null || !r.Prefab || !ForestTerrainGenerator.IsValidTerrainTree(r.Prefab)))log.AppendLine("Invalid terrain prototype");
                if(b.Details.Any(r=>r==null || !r.Prefab || r.DetailDistance>100))log.AppendLine("Missing detail or excessive draw distance");
                if(b.Water.Frozen && (!b.Water.Profile || !b.Water.Profile.Ice))log.AppendLine("Missing ice");
            }
            foreach(var path in Find("t:TerrainLayer"))
            {
                var l=AssetDatabase.LoadAssetAtPath<TerrainLayer>(path);
                if(!l)continue;
                log.AppendLine(path+" "+(l.maskMapTexture?l.maskMapTexture.name:"No mask"));
                if(!l.diffuseTexture || !l.normalMapTexture)log.AppendLine("Incomplete layer "+path);
                foreach(var t in new[]{l.diffuseTexture,l.normalMapTexture,l.maskMapTexture})
                    if(t && AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(t)) is TextureImporter imp && !Valid(imp,t==l.normalMapTexture,t==l.diffuseTexture))log.AppendLine("Review texture import "+t.name);
            }
            foreach(var path in Find("t:Prefab"))
            {
                var p=AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if(!p || !p.GetComponentInChildren<MeshRenderer>(true))continue;
                var groups=p.GetComponentsInChildren<LODGroup>(true);
                var renderers=p.GetComponentsInChildren<MeshRenderer>(true);
                log.AppendLine($"{path} LODGroups {groups.Length} MeshRenderers {renderers.Length}");
                if(groups.Any(g=>g.lodCount==0 || g.GetLODs().Any(a=>a.renderers.Length==0 || a.renderers.Any(r=>!r))))log.AppendLine("Invalid LOD "+path);
                if(renderers.Any(r=>r.sharedMaterials.Any(m=>!m)))log.AppendLine("Missing material "+path);
                if(groups.Length==0 && renderers.Length>4)log.AppendLine("Review LOD cost "+path);
            }
            foreach(var path in Find("t:Material").Where(p=>p.EndsWith(".mat")))
            {
                var mat=AssetDatabase.LoadAssetAtPath<Material>(path);
                if(!mat)continue;
                CheckRefs(mat,log);
                log.AppendLine(path+" "+(mat.shader?mat.shader.name:"Missing shader"));
                if(!mat.shader || !mat.shader.isSupported || mat.shader.name.Contains("ErrorShader") || mat.shader.name=="Standard")log.AppendLine("Unsupported material "+path);
            }
            foreach(string path in Find("t:Shader"))
            {
                var shader=AssetDatabase.LoadAssetAtPath<Shader>(path);
                if(!shader)continue;
                foreach(var msg in ShaderUtil.GetShaderMessages(shader))log.AppendLine(path+" "+msg.severity+" "+msg.message);
            }
            var hashes=new Dictionary<string,string>();
            using(var hash=SHA256.Create())
            foreach(string path in Find("t:Texture2D").Concat(Find("t:Model")).Distinct())
            {
                if(!File.Exists(path))continue;
                using(var file=File.OpenRead(path))
                {
                    string key=Convert.ToBase64String(hash.ComputeHash(file));
                    if(hashes.TryGetValue(key,out string other))log.AppendLine("Duplicate "+path+" = "+other);
                    else hashes[key]=path;
                }
            }
            string location=Path.GetFullPath("Logs/SIMARGL-Graphics.txt");
            Directory.CreateDirectory(Path.GetDirectoryName(location));
            File.WriteAllText(location,log.ToString());
            Debug.Log("Graphics audit "+location);
        }

        [MenuItem(Menu+"Prepare Starter Graphics")]
        public static void Prepare()
        {
            Profiles();
            Materials();
            Audit();
        }
    }
}
