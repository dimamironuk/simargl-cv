using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Simargl.World;
using Cluster=Simargl.World.UnderstoryProfile.Cluster;

namespace Simargl.Editor
{
    public static class ArtPresets
    {
        const string Config="Assets/_Project/Configs/";
        static GameObject Asset(string path)=>AssetDatabase.LoadAssetAtPath<GameObject>(TreePackBuilder.Prefabs+path+".prefab")??throw new FileNotFoundException(path);

        static T Preset<T>(string folder,string id,Action<T> configure) where T:ScriptableObject
        {
            var dir=Config+folder;
            EnvironmentInventory.Folder(dir);
            var path=dir+"/"+id+".asset";
            if(File.Exists(path))return AssetDatabase.LoadAssetAtPath<T>(path);
            var obj=ScriptableObject.CreateInstance<T>();configure(obj);AssetDatabase.CreateAsset(obj,path);return obj;
        }

        [MenuItem("SIMARGL/Environment/Build Art Profiles")]
        public static void Build()
        {
            Cluster Group(PlantKind kind,string[] ids,float count,int amount,float min,float max,float burial,float winter,Color tint)
                =>new Cluster{Kind=kind,Variants=ids.Select(Asset).ToArray(),GroupsPer100m2=count,GroupSize=amount,Height=new Vector2(min,max),Burial=burial,WinterFraction=winter,Tint=tint,MaxSlope=kind==PlantKind.Rock?55:33};
            Cluster Stone(float density,float high)=>Group(PlantKind.Rock,new[]{"Rocks/Rocks.001","Rocks/Rocks.002","Rocks/Rocks.005","Rocks/Rocks.006","Rocks/Rocks.007"},density,4,.17f,high,.29f,1,Color.white);
            Cluster Brush(float density)=>Group(PlantKind.Shrub,new[]{"Shrubs/Shrub010","Shrubs/Shrub012"},density,4,.48f,1.56f,.09f,0,new Color(.86f,.86f,.76f));
            Cluster Low(float density)=>Group(PlantKind.GroundCover,new[]{"GroundCover/LowGrowth"},density,5,.19f,.69f,.11f,.05f,new Color(.92f,.85f,.78f));
            Cluster Sapling(float density)=>Group(PlantKind.EvergreenConifer,new[]{"Trees/Sapling"},density,2,1.7f,5.1f,.035f,.9f,Color.white);
            Cluster Dry(float density)=>Group(PlantKind.Grass,new[]{"Grass/DryTuft"},density,5,.29f,.63f,.08f,.17f,new Color(.89f,.79f,.61f));
            void Cover(string id,params Cluster[] groups)=>Preset<UnderstoryProfile>("Vegetation",id,p=>p.Clusters=groups);
            Cover("Woodland",Stone(.64f,1.11f),Brush(2.2f),Low(4.6f),Sapling(.27f),Dry(1.8f));
            Cover("Pinewoods",Stone(.45f,.78f),Brush(.88f),Low(3.3f),Sapling(1.05f),Dry(.84f));
            Cover("Upland",Stone(2.3f,2.4f),Low(2.6f),Sapling(.6f));
            Cover("Meadow",Stone(.07f,.62f),Brush(.32f),Dry(1.4f));
            Cover("Banks",Stone(.23f,.68f),Brush(.76f),Low(2.2f));
            Cover("Prairie",Dry(5.1f));
            void Snow(string id,float coverage,float age,float shine,float ice,float detail)=>Preset<SnowRenderingProfile>("Graphics/Snow",id,p=>
            {
                p.Coverage=coverage;p.Freshness=age;p.Smoothness=shine;p.Ice=ice;p.Detail=detail;
            });
            Snow("Fresh",.94f,.92f,.24f,0,.47f);Snow("Settled",.81f,.54f,.32f,.04f,.27f);
            Snow("Wet",.69f,.34f,.5f,.17f,.18f);Snow("Ice",1,.13f,.73f,.82f,.08f);Snow("Patchy",.48f,.61f,.32f,.06f,.27f);
        }

        public static void Attach()
        {
            Build();
            void Bind(string starter,string cover,float mix,float visibility,float grass,bool moss)
            {
                var b=AssetDatabase.LoadAssetAtPath<BiomeProfile>(Config+"Biomes/Biome_"+starter+".asset");
                if(!b||b.Understory||EditorUtility.IsDirty(b))return;
                var l=b.Composition;
                if(cover!=null)b.Understory=AssetDatabase.LoadAssetAtPath<UnderstoryProfile>(Config+"Vegetation/"+cover+".asset");
                if(!b.Snow.Profile && b.VisualSeason==Season.Winter)b.Snow.Profile=AssetDatabase.LoadAssetAtPath<SnowRenderingProfile>(Config+"Graphics/Snow/Fresh.asset");
                if(l.InteriorVisibility==0)l.InteriorVisibility=visibility;
                if(l.GrassCover==0)l.GrassCover=grass;
                if(moss)
                {
                    if(!l.Moss)l.Moss=AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Plugins/Realistic Tree/Source/Materials/URP/Bark/Moss.png");
                    if(!l.MossNormals)l.MossNormals=AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Plugins/Realistic Tree/Source/Textures/Moss/Moss_Normal.png");
                }
                if(mix>0)foreach(int height in new[]{10,17,23})
                {
                    var model=Asset("Trees/Conifer_"+height);
                    if(b.Props.Any(p=>p.Prefab==model))continue;
                    var parts=model.GetComponentsInChildren<MeshRenderer>();
                    var rule=new BiomePropRule{Prefab=model,DensityPer100m2=mix/3,MinSpacing=3.6f,MaxSlopeAngle=43,BillboardDistance=115};
                    rule.Plant=new PlantSeason{Kind=PlantKind.EvergreenConifer,HeightMetres=new Vector2(height*.93f,height*1.23f),CrownWidth=.88f,JuvenileChance=.1f,Wood=new[]{parts[0].sharedMaterial},Foliage=new[]{parts[1].sharedMaterial}};
                    b.Props.Add(rule);
                }
                EditorUtility.SetDirty(b);AssetDatabase.SaveAssetIfDirty(b);
            }
            Bind("SummerForest","Woodland",.91f,158,.32f,true);
            Bind("AutumnForest","Woodland",.54f,162,.13f,true);
            Bind("WinterForest","Upland",1.34f,185,0,false);
            Bind("Polissia","Pinewoods",1.56f,125,.37f,true);
            Bind("MixedForest","Woodland",.71f,144,.29f,true);
            Bind("CarpathianLandscape","Upland",.38f,0,.46f,true);
            Bind("ForestSteppe","Meadow",0,0,.79f,false);
            Bind("Steppe","Prairie",0,0,.81f,false);
            Bind("Wetland","Banks",0,0,.52f,true);
            Bind("AgriculturalLandscape",null,0,0,.18f,false);
        }
    }
}
