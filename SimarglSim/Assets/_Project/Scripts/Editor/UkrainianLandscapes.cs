using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Simargl.World;
using UnityEditor;
using UnityEngine;

namespace Simargl.Editor
{
    internal static class UkrainianLandscapes
    {
        private enum Template { Polissia, MixedForest, ForestSteppe, AgriculturalLandscape, Steppe, CarpathianLandscape, Wetland }
        private static readonly string[] Labels={"Полісся","Мішаний ліс","Лісостеп","Поля","Степ","Карпатський краєвид","Заплава"};
        private static readonly string[] GroundNames={"sparse_grass","forest_ground_06","dry_decay_leaves","snow_floor","snow_02"};

        [MenuItem(NaturalVegetation.Menu+"Build Default Biomes")]
        [MenuItem("SIMARGL/Environment/Build Default Biomes")]
        public static void Build()
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode)throw new InvalidOperationException("Exit Play mode before building profiles.");
            var defaults=NaturalVegetation.Asset<BiomeDefaults>("BiomeDefaults");
            var source=NaturalVegetation.Asset<BiomeProfile>(NaturalVegetation.Forests[0]);
            if(!source || !defaults)throw new InvalidOperationException("Run Build Layers & Default Biomes first.");
            LandscapeGraphicsTools.Profiles();
            var botanical=NaturalVegetation.Grass();
            var layers=AssetDatabase.FindAssets("t:TerrainLayer").Select(AssetDatabase.GUIDToAssetPath)
                .Select(AssetDatabase.LoadAssetAtPath<TerrainLayer>).Where(l=>l && l.diffuseTexture && l.normalMapTexture && l.maskMapTexture).ToList();
            var maps=GroundNames.Select(key=>layers.First(l=>l.diffuseTexture.name.StartsWith(key+"_diff"))).ToArray();
            var vegetation=source.Props.Where(r=>r.Prefab && ForestTerrainGenerator.IsValidTerrainTree(r.Prefab)).Select(r=>r.Prefab).Distinct().ToList();
            if(vegetation.Count==0)throw new InvalidOperationException("The forest source has no valid vegetation.");
            foreach(Template t in Enum.GetValues(typeof(Template)))
            {
                string path=NaturalVegetation.Folder+"/Biome_"+t+".asset";
                var biome=AssetDatabase.LoadAssetAtPath<BiomeProfile>(path);
                if(!biome)
                {
                    if(File.Exists(path))throw new IOException("Existing asset at "+path);
                    biome=Create(t,maps,vegetation,botanical);
                    AssetDatabase.CreateAsset(biome,path);
                }
                if(!defaults.Profiles.Contains(biome))
                {
                    Undo.RecordObject(defaults,"Register landscape");
                    defaults.Profiles.Add(biome);
                    EditorUtility.SetDirty(defaults);
                }
            }
            AssetDatabase.SaveAssets();
        }

        private static BiomeProfile Create(Template template,TerrainLayer[] maps,List<GameObject> trees,GameObject[] grass)
        {
            var b=ScriptableObject.CreateInstance<BiomeProfile>();
            b.name="Biome_"+template;b.DisplayName=Labels[(int)template];b.VisualSeason=Season.Summer;
            var shape=b.TerrainShape;var layout=b.Composition;var sky=b.Horizon;
            var climate=b.Atmosphere;var light=b.Lighting;
            climate.GenerateHorizon=true;
            climate.AllowedWeather=new List<WeatherPreset>{WeatherPreset.ClearSunny,WeatherPreset.PartlyCloudy,WeatherPreset.Overcast,WeatherPreset.LightRain,WeatherPreset.HeavyStorm,WeatherPreset.DenseFog,WeatherPreset.GoldenHourBacklight};
            b.Vegetation.Clustering=.91f;
            shape.Octaves=5;shape.ClearingCount=0;shape.Persistence=.43f;
            b.Surface.MacroVariation=.48f;
            light.OverrideSun=true;light.ElevationAzimuth=new Vector2(37,123);
            void Terrain(float relief,float multiplier,float frequency,Skyline style,float height,float canopy,Color color)
            {
                layout.ReliefMetres=relief;shape.HeightMultiplier=multiplier;shape.NoiseScale=frequency;
                sky.Shape=style;sky.Height=height;sky.Canopy=canopy;sky.Color=color;
            }
            void Layer(int id,float weight,Color tint,float tile,float affinity=0,bool autumn=false)
            {
                b.TerrainLayers.Add(new TerrainLayerRule{Layer=maps[id],BlendStrength=weight,Tint=tint,TileSize=Vector2.one*tile,NoiseScale=11+b.TerrainLayers.Count*3,
                    WoodlandAffinity=affinity,AutumnLitter=autumn,SnowLayer=id==4});
            }
            void Trees(string prefix,int number,float density,float spacing,float width,float minHeight,float maxHeight,float juvenile)
            {
                var specimens=trees.Where(p=>p.name.StartsWith(prefix,StringComparison.OrdinalIgnoreCase) && !p.name.Contains("Group")).OrderBy(p=>p.name).Take(number).ToArray();
                if(specimens.Length==0)throw new InvalidOperationException("Missing "+prefix+" prefabs");
                int i=0;
                foreach(var prefab in specimens)
                {
                    var r=new BiomePropRule{Prefab=prefab,MinSpacing=spacing,MaxSlopeAngle=40,DensityPer100m2=density/specimens.Length,SpawnWeight=1};
                    NaturalVegetation.Classify(r,i++);
                    r.Plant.CrownWidth=width;
                    r.Plant.HeightMetres=new Vector2(minHeight,maxHeight);
                    r.Plant.JuvenileChance=juvenile;
                    var height=PlantGeometry.Measure(PlantGeometry.Root(prefab)).size.y;
                    r.ScaleRange=r.Plant.HeightMetres/Mathf.Max(.1f,height);
                    b.Props.Add(r);
                }
            }
            void Herb(int i,int density,float min,float max,DetailHabitat zone=DetailHabitat.General,float distance=37)
            {
                b.Details.Add(new BiomeDetailRule{Prefab=grass[i],BotanicalPrefab=grass[i],DetailDensity=density,
                    DetailDistance=distance,HeightMetres=new Vector2(min,max),Habitat=zone,Kind=i==5?PlantKind.DeadVegetation:PlantKind.Grass});
            }
            var moss=new Color(.56f,1.56f,.76f);
            var loam=new Color(.89f,1.04f,.95f);
            var grassland=new Color(.67f,1.84f,.82f);
            var straw=new Color(1.77f,1.73f,1.22f);
            var forest=new Color(.21f,.295f,.199f);
            var meadow=new Color(.43f,.5f,.23f);
            var gold=new Color(.67f,.56f,.3f);
            
            switch(template)
            {
                case Template.Polissia:
                    Terrain(35,.57f,3.1f,Skyline.ForestHorizon,18,16,forest);
                    shape.ClearingCount=12;shape.ClearingRadius=8;
                    layout.ForestCoverage=.79f;layout.PatchMetres=105;layout.CrownSpacing=.42f;
                    climate.Wetness=.24f;light.Visibility=.79f;
                    Layer(1,1,loam,3.2f,.48f);Layer(0,.9f,moss,3.6f,-.43f);Layer(2,.34f,new Color(1.32f,1.31f,1.12f),2.4f);
                    Trees("Spruce",7,.66f,3.3f,.62f,18,28,.15f);Trees("Birch",5,.19f,2.3f,.58f,12,21,.22f);
                    Herb(0,13,.13f,.31f);Herb(1,6,.32f,.55f,DetailHabitat.Sun);
                    break;
                case Template.MixedForest:
                    Terrain(82,.72f,3.6f,Skyline.ForestHorizon,32,18,forest);
                    shape.ClearingCount=14;shape.ClearingRadius=9;
                    layout.ForestCoverage=.89f;layout.PatchMetres=88;layout.CrownSpacing=.41f;layout.UnderstoryReduction=.83f;
                    Layer(1,1,loam,3.5f,.58f);Layer(0,.85f,moss,3.8f,-.74f);Layer(2,.77f,Color.white,2.6f,0,true);
                    Layer(3,0,Color.white,3);Layer(4,0,Color.white,3);
                    climate.AllowedWeather.Add(WeatherPreset.Snowfall);
                    Trees("Birch",6,.35f,2.7f,.68f,13,22,.29f);Trees("Chestnut",5,.25f,4,.79f,15,23,.19f);Trees("Spruce",6,.37f,3,.67f,18,28,.23f);
                    Herb(0,14,.13f,.32f);Herb(1,7,.28f,.62f,DetailHabitat.Sun);
                    break;
                case Template.ForestSteppe:
                    Terrain(112,.86f,3.6f,Skyline.RollingHills,59,7,meadow);
                    layout.ForestCoverage=.36f;layout.PatchMetres=176;layout.UnderstoryReduction=.65f;
                    Layer(0,1.7f,grassland,4.4f,-.79f);Layer(1,.76f,loam,4.7f,.92f);Layer(0,1,new Color(.95f,1.89f,.72f),3.2f);
                    Trees("Birch",5,.103f,3.2f,.78f,12,20,.25f);Trees("Chestnut",5,.071f,4.1f,.93f,14,22,.28f);
                    Herb(1,15,.26f,.63f);Herb(0,9,.1f,.25f);
                    break;
                case Template.AgriculturalLandscape:
                    Terrain(39,.78f,2.75f,Skyline.FlatPlain,23,4,meadow);
                    layout.Fields=true;layout.ForestCoverage=.72f;layout.ParcelMetres=new Vector2(143,75);layout.FieldRotation=23;
                    layout.CropColors=new[]{new Color(.89f,1.26f,.81f),new Color(.51f,1.99f,.77f),new Color(2.28f,2.11f,2.03f),new Color(.78f,.88f,.72f)};
                    for(int fields=0;fields<4;fields++)Layer(fields==3?1:0,1,Color.white,fields==3?3:4.1f);
                    Trees("Birch",4,.012f,4,.72f,9,16,.21f);Trees("Chestnut",3,.006f,5,.86f,13,18,.23f);
                    Herb(3,20,.5f,.95f,DetailHabitat.Crop);Herb(5,15,.14f,.31f,DetailHabitat.Stubble);Herb(1,10,.23f,.57f,DetailHabitat.Margin);
                    light.ElevationAzimuth=new Vector2(32,138);
                    break;
                case Template.Steppe:
                    Terrain(41,.71f,2.7f,Skyline.FlatPlain,52,0,gold);
                    layout.ForestCoverage=.19f;layout.PatchMetres=190;
                    Layer(0,1.7f,straw,4.4f);Layer(0,1,new Color(1.37f,1.4f,.86f),3.1f);Layer(1,.25f,new Color(1.25f,1.1f,.73f),4.5f);
                    Trees("Chestnut",3,.0014f,5,.81f,4,9,.22f);
                    Herb(2,22,.49f,.93f);Herb(5,12,.24f,.48f);
                    b.Seasonal.SummerGrass=new Color(.81f,.68f,.38f);
                    climate.WindStrength=6.4f;climate.CloudSpeed=17;light.CloudDensity=.67f;light.ElevationAzimuth=new Vector2(19,108);
                    break;
                case Template.CarpathianLandscape:
                    Terrain(375,.97f,3.35f,Skyline.MountainRanges,485,12,new Color(.19f,.248f,.226f));
                    layout.RidgeAmplitude=.72f;layout.ForestCoverage=.64f;layout.PatchMetres=135;layout.Treeline=.53f;
                    sky.Frequency=.74f;sky.Range=2620;
                    Layer(0,1.6f,grassland,3.7f,-.6f);Layer(1,1,loam,3.4f,.83f);Layer(1,3,new Color(.63f,.92f,1.46f),5.5f);
                    b.TerrainLayers[2].SlopeRange=new Vector2(34,90);
                    Trees("Spruce",8,.46f,3.4f,.68f,16,27,.21f);Trees("Birch",4,.054f,3.5f,.59f,10,17,.13f);
                    Herb(1,10,.24f,.55f);Herb(0,9,.13f,.28f);light.Visibility=1.48f;
                    break;
                case Template.Wetland:
                    Terrain(24,.67f,2.2f,Skyline.WetlandHorizon,11,7,forest);
                    layout.ForestCoverage=.48f;layout.PatchMetres=154;
                    Layer(1,1.7f,new Color(.73f,.92f,.79f),2.8f);Layer(0,1.35f,moss,3.4f);Layer(2,.33f,loam,2.3f);
                    Trees("Weeping_Willow",6,.085f,4.5f,.95f,8,14,.19f);Trees("Birch",5,.071f,3.8f,.76f,11,18,.27f);
                    Herb(4,21,.76f,1.55f,DetailHabitat.Shore,57);Herb(0,9,.12f,.38f);Herb(1,7,.37f,.72f);
                    climate.Wetness=.54f;climate.WindStrength=1.9f;light.Visibility=.54f;
                    b.Water.Profile=NaturalVegetation.Asset<WaterProfile>("Marsh");
                    b.Water.LocalHeight=7.3f;b.Water.CarveDepth=2.2f;b.Water.Center=new Vector2(.5f,.32f);
                    b.Water.Extent=new Vector2(193,116);b.Water.Rotation=-16;
                    break;
            }
            return b;
        }
    }
}
