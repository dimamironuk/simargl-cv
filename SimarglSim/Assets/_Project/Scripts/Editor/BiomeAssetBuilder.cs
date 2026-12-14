using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Simargl.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Simargl.Editor
{
    public static class BiomeAssetBuilder
    {
        private const string Root="Assets/_Project/";
        private const string Textures=Root+"Textures/Terrain/Layer";
        private const string Layers=Root+"Materials/TerrainLayers";
        private const string Configs=Root+"Configs/Biomes";
        private const string Registry=Configs+"/Resources/SIMARGL/BiomeDefaults.asset";
        private static readonly Regex Suffix=new Regex(@"(?:[_\-.](?:diff(?:use)?|albedo|base[_-]?color|col(?:or)?|nor[_-]?gl|normal[_-]?gl|normal|rough(?:ness)?|disp(?:lacement)?|height|ao|ambient[_-]?occlusion|metal(?:lic|ness)?|maskmap|mask|translucen(?:t|cy)|nor|opacity|alpha|bump|specular|normal_dx))(?:[_\-.].*)?$",RegexOptions.IgnoreCase);

        [MenuItem("SIMARGL/Terrain/Build Layers & Default Biomes")]
        [MenuItem("SIMARGL/Graphics/Build Layers & Default Biomes")]
        public static void Build()
        {
            if(!AssetDatabase.IsValidFolder(Textures)) { Debug.LogError("SIMARGL: missing "+Textures);return; }
            EnsureFolder(Layers);EnsureFolder(Configs);EnsureFolder(Path.GetDirectoryName(Registry).Replace('\\','/'));
            var maps=new Dictionary<string,TerrainLayer>(StringComparer.OrdinalIgnoreCase);
            var paths=AssetDatabase.FindAssets("t:Texture2D",new[]{Textures}).Select(AssetDatabase.GUIDToAssetPath).OrderBy(p=>p).ToArray();
            try
            {
                foreach(var folder in paths.GroupBy(p=>Path.GetDirectoryName(p).Replace('\\','/')))
                foreach(var group in folder.GroupBy(p=>Suffix.Replace(Path.GetFileNameWithoutExtension(p),""),StringComparer.OrdinalIgnoreCase))
                {
                    var items=group.ToArray();
                    string albedo=Find(items,"diff","albedo","basecolor","base_color","base-color","color","col");
                    string normal=Find(items,"nor_gl","normal_gl","normal","nor");
                    if(normal!=null) ConfigureImport(normal,true,false);
                    if(albedo==null)continue;
                    ConfigureImport(albedo,false,true);
                    string rough=Find(items,"rough","roughness"), disp=Find(items,"disp","displacement","height"), ao=Find(items,"ao","ambient_occlusion","ambient-occlusion","ambientocclusion"), metal=Find(items,"metal","metallic","metalness");
                    string mask=Find(items.Where(p=>!Regex.IsMatch(Path.GetFileNameWithoutExtension(p),@"_(mask|translucent|translucency)_",RegexOptions.IgnoreCase)).ToArray(),"maskmap");
                    foreach(var extra in items)
                        if(extra!=albedo && extra!=normal && extra!=mask) ConfigureImport(extra,false,false);
                    string id=Regex.Replace(folder.Key.Substring(Textures.Length).Trim('/').Replace('/','_')+"_"+group.Key,@"[^a-zA-Z0-9_\-]","_").Trim('_');
                    string layerPath=Layers+"/SIMARGL_"+id+".terrainlayer";
                    var layer=AssetDatabase.LoadAssetAtPath<TerrainLayer>(layerPath);
                    if(layer && layer.diffuseTexture)
                    {
                        maps[group.Key]=layer;maps[id]=layer;
                        if(layer.maskMapTexture)ConfigureImport(AssetDatabase.GetAssetPath(layer.maskMapTexture),false,false);
                        continue;
                    }
                    if (mask==null || (mask.EndsWith("_maskmap.png",StringComparison.OrdinalIgnoreCase) && LegacyMask(mask)))
                    {
                        string inputs=string.Join("|",new[]{rough,disp,ao,metal,albedo}.Select(p=>p==null?"":AssetDatabase.AssetPathToGUID(p)+File.GetLastWriteTimeUtc(p).Ticks));
                        mask=Layers+"/"+group.Key+"_"+Hash128.Compute(inputs)+"_Packed.png";
                        if(!File.Exists(mask)) BuildMask(mask,rough,disp,ao,metal,albedo);
                    }
                    ConfigureImport(mask,false,false);
                    bool fresh=!layer;
                    if(fresh){layer=new TerrainLayer{name="SIMARGL_"+id,tileSize=Vector2.one*4,metallic=0,smoothness=.3f};AssetDatabase.CreateAsset(layer,layerPath);}
                    if (!fresh && (layer.diffuseTexture && AssetDatabase.GetAssetPath(layer.diffuseTexture)!=albedo ||
                        layer.normalMapTexture && AssetDatabase.GetAssetPath(layer.normalMapTexture)!=normal ||
                        layer.maskMapTexture && !layer.maskMapTexture.name.EndsWith("_Packed") && !LegacyMask(AssetDatabase.GetAssetPath(layer.maskMapTexture))))
                    {
                        maps[group.Key]=layer;maps[id]=layer;continue;
                    }
                    layer.diffuseTexture=AssetDatabase.LoadAssetAtPath<Texture2D>(albedo);
                    layer.normalMapTexture=normal==null?null:AssetDatabase.LoadAssetAtPath<Texture2D>(normal);
                    layer.maskMapTexture=AssetDatabase.LoadAssetAtPath<Texture2D>(mask);
                    if(fresh){layer.maskMapRemapMin=Vector4.zero;layer.maskMapRemapMax=Vector4.one;}
                    EditorUtility.SetDirty(layer);
                    maps[group.Key]=layer;maps[id]=layer;
                }
                var grass=Lookup(maps,"sparse_grass","Layer_Grass");var ground=Lookup(maps,"forest_ground_06","Layer_Dirt");
                var leaves=Lookup(maps,"dry_decay_leaves","Layer_Dirt");var snowFloor=Lookup(maps,"snow_floor","Layer_Snow");var snowFresh=Lookup(maps,"snow_02","Layer_Snow");
                var generators=Resources.FindObjectsOfTypeAll<ForestTerrainGenerator>().Where(g=>g && !EditorUtility.IsPersistent(g) && g.gameObject.scene.IsValid() && g.gameObject.scene.isLoaded).ToArray();
                var species=generators.SelectMany(g=>g.species??new List<TreeSpecies>()).Where(t=>t!=null && t.prefab && t.weight>0).GroupBy(t=>t.prefab).Select(g=>g.First()).ToList();
                if(species.Count==0)
                {
                    var prefabs=AssetDatabase.FindAssets("t:Prefab",new[]{"Assets"}).Select(AssetDatabase.GUIDToAssetPath)
                        .Where(p=>Regex.IsMatch(p,@"tree|chestnut|oak|birch|pine|spruce|beech|maple|fir|willow",RegexOptions.IgnoreCase))
                        .Select(AssetDatabase.LoadAssetAtPath<GameObject>).Where(p=>p && p.GetComponentInChildren<LODGroup>(true) && ForestTerrainGenerator.IsValidTerrainTree(p)).Distinct();
                    species.AddRange(prefabs.Select(p=>new TreeSpecies{prefab=p}));
                }
                var library=AssetDatabase.LoadAssetAtPath<LandscapeLibrary>(Root+"Configs/SeasonalLandscape.asset");
                var details=new List<GameObject>();
                if(library && library.grass!=null)details.AddRange(library.grass.Where(g=>g));
                details.AddRange(generators.Select(g=>g.grassPrefab).Where(g=>g));
                var grassPrototype=AssetDatabase.LoadAssetAtPath<GameObject>(Root+"Prefabs/Environment/SIMARGL_GrassPrototype.prefab");if(grassPrototype)details.Add(grassPrototype);
                details=details.Distinct().ToList();
                var profiles=new List<BiomeProfile>{
                    Default("Biome_SummerForest","Літній ліс",Season.Summer,ground,grass,snowFresh,species,details),
                    Default("Biome_AutumnForest","Осінній ліс",Season.Autumn,leaves,ground,snowFresh,species,details),
                    Default("Biome_WinterForest","Зимовий ліс",Season.Winter,snowFloor,ground,snowFresh,species,details)
                };
                var registry=AssetDatabase.LoadAssetAtPath<BiomeDefaults>(Registry);
                if(!registry){registry=ScriptableObject.CreateInstance<BiomeDefaults>();AssetDatabase.CreateAsset(registry,Registry);}
                if(registry.Profiles==null)registry.Profiles=new List<BiomeProfile>();
                foreach(var profile in profiles)if(!registry.Profiles.Contains(profile))registry.Profiles.Add(profile);
                EditorUtility.SetDirty(registry);
                foreach(var gen in generators)
                {
                    if(gen.Biomes!=null && gen.Biomes.Any(b=>b))continue;
                    Undo.RecordObject(gen,"Assign SIMARGL default biomes");gen.Biomes=new List<BiomeProfile>(profiles);
                    EditorUtility.SetDirty(gen);EditorSceneManager.MarkSceneDirty(gen.gameObject.scene);
                }
                AssetDatabase.SaveAssets();
                Debug.Log($"SIMARGL: {maps.Values.Distinct().Count()} generated layers, {profiles.Count} default profiles, {species.Count} source props, {details.Count} detail prefabs. Existing biome settings preserved. Save modified scenes.");
            }
            finally {EditorUtility.ClearProgressBar();AssetDatabase.Refresh();}
        }

        private static string Find(string[] paths,params string[] kinds)
        {
            foreach(var kind in kinds)
            foreach(var path in paths)
            {
                var name=Path.GetFileNameWithoutExtension(path);
                if(Regex.IsMatch(name,@"(?:^|[_\-.])"+Regex.Escape(kind)+@"(?:[_\-.]|$)",RegexOptions.IgnoreCase))return path;
            }
            return null;
        }

        private static void EnsureFolder(string path)
        {
            if(AssetDatabase.IsValidFolder(path))return;
            var parent=Path.GetDirectoryName(path).Replace('\\','/');EnsureFolder(parent);AssetDatabase.CreateFolder(parent,Path.GetFileName(path));
        }

        private static bool LegacyMask(string path)
        {
            if(!path.EndsWith("_maskmap.png",StringComparison.OrdinalIgnoreCase))return false;
            var probe=new Texture2D(2,2,TextureFormat.RGBA32,false,true);
            try
            {
                if (!probe.LoadImage(File.ReadAllBytes(path)))return false;
                for(int x=0;x<16;x++)for(int y=0;y<16;y++)
                {
                    var sample=probe.GetPixelBilinear((x+.5f)/16,(y+.5f)/16);
                    if(sample.r>.003f || Mathf.Abs(sample.b-.5f)>.003f)return false;
                }
                return true;
            }
            finally { UnityEngine.Object.DestroyImmediate(probe); }
        }

        private static void ConfigureImport(string path,bool normal,bool srgb)
        {
            var importer=AssetImporter.GetAtPath(path) as TextureImporter;if(!importer)return;
            var type=normal?TextureImporterType.NormalMap:TextureImporterType.Default;
            if(importer.textureType==type && importer.sRGBTexture==srgb && importer.wrapMode==TextureWrapMode.Repeat && importer.mipmapEnabled &&
                importer.anisoLevel>=8 && importer.streamingMipmaps && importer.textureCompression==TextureImporterCompression.CompressedHQ)return;
            importer.anisoLevel=8;importer.streamingMipmaps=true;importer.textureCompression=TextureImporterCompression.CompressedHQ;
            importer.textureType=type;importer.sRGBTexture=srgb;importer.wrapMode=TextureWrapMode.Repeat;importer.mipmapEnabled=true;importer.SaveAndReimport();
        }

        private sealed class Pixels
        {
            public Color32[] Data;public int Width,Height;
            public float Sample(float u,float v)
            {
                int x=Mathf.Clamp(Mathf.FloorToInt(u*Width),0,Width-1),y=Mathf.Clamp(Mathf.FloorToInt(v*Height),0,Height-1);
                return Data[y*Width+x].r/255f;
            }
        }

        private static Pixels ReadMap(string path)
        {
            if(string.IsNullOrEmpty(path))return null;
            ConfigureImport(path,false,false);
            var importer=AssetImporter.GetAtPath(path) as TextureImporter;
            if(!importer)return null;
            bool readable=importer.isReadable;var compression=importer.textureCompression;
            try
            {
                if(!readable || compression!=TextureImporterCompression.Uncompressed){importer.isReadable=true;importer.textureCompression=TextureImporterCompression.Uncompressed;importer.SaveAndReimport();}
                var texture=AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                return texture?new Pixels{Data=texture.GetPixels32(),Width=texture.width,Height=texture.height}:null;
            }
            finally
            {
                importer=AssetImporter.GetAtPath(path) as TextureImporter;
                if(importer && (importer.isReadable!=readable || importer.textureCompression!=compression)){importer.isReadable=readable;importer.textureCompression=compression;importer.SaveAndReimport();}
            }
        }

        private static void BuildMask(string path,string rough,string disp,string ao,string metal,string albedo)
        {
            var r=ReadMap(rough);var d=ReadMap(disp);var a=ReadMap(ao);var m=ReadMap(metal);
            var source=AssetDatabase.LoadAssetAtPath<Texture2D>(albedo);
            int w=Mathf.Min(2048,r?.Width??d?.Width??source.width),h=Mathf.Min(2048,r?.Height??d?.Height??source.height);
            var pixels=new Color32[w*h];
            for(int y=0;y<h;y++)for(int x=0;x<w;x++)
            {
                float u=(x+.5f)/w,v=(y+.5f)/h;
                float occlusion=a?.Sample(u,v)??1;
                pixels[y*w+x]=new Color(m?.Sample(u,v)??0,occlusion,d?.Sample(u,v)??.5f,1-(r?.Sample(u,v)??.7f));
            }
            var tex=new Texture2D(w,h,TextureFormat.RGBA32,false,true);
            try{tex.SetPixels32(pixels);tex.Apply(false,false);File.WriteAllBytes(path,tex.EncodeToPNG());}
            finally{UnityEngine.Object.DestroyImmediate(tex);}
            AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport|ImportAssetOptions.ForceUpdate);
            ConfigureImport(path,false,false);
            var importer=AssetImporter.GetAtPath(path) as TextureImporter;
            if(importer){importer.alphaSource=TextureImporterAlphaSource.FromInput;importer.alphaIsTransparency=false;importer.textureCompression=TextureImporterCompression.CompressedHQ;importer.SaveAndReimport();}
        }

        private static TerrainLayer Lookup(Dictionary<string,TerrainLayer> maps,string key,string fallback)
        {
            if(maps.TryGetValue(key,out var layer))return layer;
            layer=AssetDatabase.LoadAssetAtPath<TerrainLayer>(Layers+"/"+fallback+".terrainlayer");
            if(!layer)Debug.LogWarning("SIMARGL: no terrain layer for "+key);return layer;
        }

        private static BiomeProfile Default(string id,string label,Season season,TerrainLayer primary,TerrainLayer secondary,TerrainLayer snow,List<TreeSpecies> species,List<GameObject> details)
        {
            string path=Configs+"/"+id+".asset";
            var profile=AssetDatabase.LoadAssetAtPath<BiomeProfile>(path);if(profile)return profile;
            profile=ScriptableObject.CreateInstance<BiomeProfile>();profile.DisplayName=label;profile.VisualSeason=season;
            bool winter=season==Season.Winter;
            void Layer(TerrainLayer l,float weight,Vector2 slope,bool isSnow=false)
            {
                if(!l)return;profile.TerrainLayers.Add(new TerrainLayerRule{Layer=l,BlendStrength=weight,SlopeRange=slope,TileSize=l.tileSize,NoiseScale=12,SnowLayer=isSnow});
            }
            Layer(primary,winter?3:1,new Vector2(0,90));Layer(secondary,winter?.55f:1.1f,new Vector2(0,season==Season.Summer?32:90));
            if(snow && snow!=primary && snow!=secondary)Layer(snow,winter?2:0,new Vector2(0,55),true);
            else if(snow)foreach(var rule in profile.TerrainLayers)if(rule.Layer==snow)rule.SnowLayer=true;
            float weights=Mathf.Max(.01f,species.Sum(t=>t.weight));
            foreach(var tree in species)profile.Props.Add(new BiomePropRule{Prefab=tree.prefab,SpawnWeight=tree.weight,DensityPer100m2=2.1f/weights,ScaleRange=new Vector2(tree.minScale,tree.maxScale),MinSpacing=2,BillboardDistance=170,CastShadows=true});
            foreach(var detail in details)profile.Details.Add(new BiomeDetailRule{Prefab=detail,DetailDensity=winter?1:Mathf.Max(1,10/Mathf.Max(1,details.Count)),DetailDistance=45,HealthyColor=season==Season.Autumn?new Color(.63f,.48f,.23f):winter?new Color(.7f,.75f,.78f):new Color(.45f,.65f,.28f)});
            profile.Atmosphere.AllowedWeather=winter?new List<WeatherPreset>{WeatherPreset.ClearSunny,WeatherPreset.PartlyCloudy,WeatherPreset.Overcast,WeatherPreset.Snowfall,WeatherPreset.DenseFog}:new List<WeatherPreset>{WeatherPreset.ClearSunny,WeatherPreset.PartlyCloudy,WeatherPreset.Overcast,WeatherPreset.LightRain,WeatherPreset.HeavyStorm,WeatherPreset.DenseFog,WeatherPreset.GoldenHourBacklight};
            if(!winter && primary)profile.TerrainLayers.Add(new TerrainLayerRule{Layer=primary,TileSize=primary.tileSize,BlendStrength=0,PuddleLayer=true,SurfaceWetness=.85f});
            profile.Atmosphere.SnowCoverage=winter?.8f:0;profile.Atmosphere.Wetness=winter?.08f:.04f;profile.Atmosphere.GenerateHorizon=true;
            profile.Atmosphere.VegetationTint=season==Season.Autumn?new Color(1.15f,.82f,.49f):winter?new Color(.79f,.78f,.75f):Color.white;
            AssetDatabase.CreateAsset(profile,path);return profile;
        }
    }
}
