using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Simargl.World;
using UnityEditor;
using UnityEngine;

namespace Simargl.Editor
{
    internal static class NaturalVegetation
    {
        internal const string Menu="SIMARGL/Graphics/";
        internal static readonly string[] Forests={"Biome_SummerForest","Biome_AutumnForest","Biome_WinterForest"};
        internal static string PathOf(string name,string type)
        {
            return AssetDatabase.FindAssets(name+" t:"+type,new[]{"Assets"}).Select(AssetDatabase.GUIDToAssetPath)
                .FirstOrDefault(p=>Path.GetFileNameWithoutExtension(p)==name);
        }
        internal static T Asset<T>(string name) where T:UnityEngine.Object
        {
            var path=PathOf(name,typeof(T).Name);
            return string.IsNullOrEmpty(path)?null:AssetDatabase.LoadAssetAtPath<T>(path);
        }
        internal static string Folder=>Path.GetDirectoryName(PathOf(Forests[0],"BiomeProfile")).Replace('\\','/');
        internal static GameObject[] Grass()
        {
            var root=Folder+"/Botanical";
            if(!AssetDatabase.IsValidFolder(root))AssetDatabase.CreateFolder(Folder,"Botanical");
            var library=Asset<LandscapeLibrary>("SeasonalLandscape");
            return new[]{
                BotanicalMeshes.Build(root,"Woodrush",19,.29f,.012f,.17f,.85f,97,false,library),
                BotanicalMeshes.Build(root,"Meadow",24,.48f,.009f,.21f,.67f,21,true,library),
                BotanicalMeshes.Build(root,"Feather",28,.74f,.008f,.24f,.84f,412,true,library),
                BotanicalMeshes.Build(root,"Cereal",24,.82f,.014f,.24f,.29f,582,true,library),
                BotanicalMeshes.Build(root,"Rush",17,1.48f,.027f,.22f,.42f,106,true,library),
                BotanicalMeshes.Build(root,"Stalks",14,.39f,.009f,.21f,.4f,7,true,library)
            };
        }
        internal static void Classify(BiomePropRule rule,int variant)
        {
            string name=rule.Prefab.name;
            bool spruce=name.StartsWith("Spruce"),birch=name.StartsWith("Birch"),willow=name.Contains("Willow");
            if(!spruce && !birch && !willow && !name.StartsWith("Chestnut"))return;
            var plant=rule.Plant;
            plant.Kind=spruce?PlantKind.EvergreenConifer:PlantKind.DeciduousTree;
            plant.HeightMetres=spruce?new Vector2(17,29):birch?new Vector2(12,21):willow?new Vector2(8,16):new Vector2(15,23);
            if(name.Contains("Group"))plant.HeightMetres*=.74f;
            plant.CrownWidth=spruce?.69f:birch?.67f:willow?.94f:.82f;
            plant.JuvenileChance=spruce?.16f:birch?.23f:.12f;
            plant.SummerTint=spruce?new Color(.74f,.81f,.76f):birch?new Color(.93f,.96f,.8f):new Color(.89f,.92f,.82f);
            plant.AutumnTint=birch?new Color(2.52f,.91f,.18f):willow?new Color(1.56f,.91f,.54f):new Color(2.18f,.63f,.24f);
            plant.AutumnTint*=Mathf.Lerp(.81f,1.1f,(variant%7)/6f);
            plant.AutumnTint.a=1;
            plant.AutumnLoss=.55f+(variant%5)*.11f;
            var slots=rule.Prefab.GetComponentsInChildren<MeshRenderer>(true).SelectMany(r=>r.sharedMaterials).Where(m=>m).Distinct().ToArray();
            plant.Foliage=slots.Where(plant.IsFoliage).ToArray();
            plant.Wood=slots.Except(plant.Foliage).ToArray();
            if(willow)plant.BarkNormal=Asset<Texture2D>("Willow_Normal");
        }

        [MenuItem(Menu+"Initialize Forest Vegetation")]
        public static void Initialize()
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode)throw new InvalidOperationException("Exit Play mode before initializing profiles.");
            var grass=Grass();
            foreach(var name in Forests)
            {
                var b=Asset<BiomeProfile>(name);
                if(!b || b.Props.Count!=42 || b.Props.Any(p=>p.Plant.Kind!=PlantKind.Other || p.Plant.HeightMetres.y>0))continue;
                Undo.RecordObject(b,"Forest vegetation settings");
                bool winter=b.VisualSeason==Season.Winter;
                int index=0;
                foreach(var r in b.Props)
                {
                    Classify(r,index++);
                    r.LocalAbundance=r.Prefab.name.Contains("Willow")?.09f:r.Prefab.name.Contains("Group")?.36f:
                        r.Plant.Kind==PlantKind.EvergreenConifer?(winter?1.48f:.88f):1;
                }
                b.Composition.ClearingRadiusOverride=10;
                b.Composition.ForestCoverage=.82f;
                b.Composition.CrownSpacing=.43f;
                b.Composition.Density=winter?.49f:b.VisualSeason==Season.Autumn?.51f:.56f;
                b.Composition.UnderstoryReduction=.78f;
                foreach(var d in b.Details)
                {
                    if(!d.Prefab || d.BotanicalPrefab)continue;
                    bool high=d.Prefab.name=="Rye";
                    d.BotanicalPrefab=winter?grass[5]:grass[high?1:0];
                    d.HeightMetres=winter?new Vector2(.16f,.36f):high?new Vector2(.23f,.58f):new Vector2(.11f,.29f);
                    d.Abundance=winter?1.2f:high?1.8f:1.5f;
                    d.Habitat=high?DetailHabitat.Sun:DetailHabitat.General;
                }
                foreach(var layer in b.TerrainLayers)
                    if(!winter && !layer.PuddleLayer && !layer.SnowLayer)
                        layer.WoodlandAffinity=layer.Layer.name.Contains("sparse_grass")?-.77f:.64f;
                EditorUtility.SetDirty(b);
            }
            AssetDatabase.SaveAssets();
        }
    }
}
