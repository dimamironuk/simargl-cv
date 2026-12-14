using System;
using System.IO;
using System.Linq;
using System.Text;
using Simargl.World;
using UnityEditor;
using UnityEngine;

namespace Simargl.Editor
{
    internal static class LandscapeValidation
    {
        [MenuItem(NaturalVegetation.Menu+"Audit Graphics")]
        [MenuItem(NaturalVegetation.Menu+"Validate Biomes")]
        public static void Audit()
        {
            LandscapeGraphicsTools.Audit();
            Validate();
        }

        [MenuItem(NaturalVegetation.Menu+"Validate Vegetation Scale")]
        [MenuItem(NaturalVegetation.Menu+"Validate Seasonal Prefabs")]
        [MenuItem(NaturalVegetation.Menu+"Validate Terrain Materials")]
        [MenuItem("SIMARGL/Art Pipeline/Validate Seasonal Variants")]
        [MenuItem("SIMARGL/Art Pipeline/Validate Vegetation Scale")]
        [MenuItem("SIMARGL/Environment/Validate Terrain Layers")]
        [MenuItem("SIMARGL/Environment/Validate Biomes")]
        public static void Validate()
        {
            var log=new StringBuilder();
            int errors=0;
            void Check(bool valid,string message)
            {
                if(valid)return;
                errors++;
                log.AppendLine("REVIEW "+message);
            }
            foreach(var id in AssetDatabase.FindAssets("t:BiomeProfile",new[]{"Assets"}))
            {
                var b=AssetDatabase.LoadAssetAtPath<BiomeProfile>(AssetDatabase.GUIDToAssetPath(id));
                if(!b)continue;
                log.AppendLine(b.name+" "+b.VisualSeason+" "+b.Horizon.Shape);
                var layers=b.TerrainLayers.Where(l=>l!=null && l.Enabled).ToList();
                Check(layers.Count>0 && layers.Count<=8,b.name+" layer count");
                Check(!b.Composition.Fields || layers.Count>=4,b.name+" parcels require four ground layers");
                foreach(var entry in layers)
                {
                    var l=entry.Layer;
                    Check(l && l.diffuseTexture && l.maskMapTexture && l.normalMapTexture,b.name+" missing texture");
                    if(!l)continue;
                    Check(l.diffuseTexture && !l.diffuseTexture.name.Contains("_mask") && !l.diffuseTexture.name.Contains("_translucent"),l.name+" auxiliary texture used as albedo");
                    Check(entry.TileSize.x>0 && entry.TileSize.y>0,l.name+" invalid tiling");
                    foreach(var tex in new[]{l.diffuseTexture,l.normalMapTexture,l.maskMapTexture})
                    {
                        if(!tex || !(AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(tex)) is TextureImporter importer))continue;
                        Check(importer.sRGBTexture==(tex==l.diffuseTexture) && (importer.textureType==TextureImporterType.NormalMap)==(tex==l.normalMapTexture)
                            && importer.mipmapEnabled && importer.anisoLevel>=4 && importer.textureCompression!=TextureImporterCompression.Uncompressed,tex.name+" import");
                    }
                    log.AppendLine($"Layer {l.name} tile {entry.TileSize} scale {l.normalScale}");
                }
                foreach(var rule in b.Props)
                {
                    if(rule==null || !rule.Enabled)continue;
                    var plant=rule.Plant;
                    Check(rule.Prefab,b.name+" missing plant");
                    if(!rule.Prefab)continue;
                    var root=PlantGeometry.Root(rule.Prefab);
                    var bounds=PlantGeometry.Measure(root);
                    var height=plant.HeightMetres.y>0?plant.HeightMetres:rule.ScaleRange*bounds.size.y;
                    var lod=root.GetComponent<LODGroup>();
                    log.AppendLine($"Prop {root.name} {plant.Kind} native {bounds.size} base {bounds.min.y:F3} m mature {height} m LOD {(lod?lod.lodCount:0)} foliage {plant.Foliage.Length} wood {plant.Wood.Length}");
                    Check(height.x>0 && height.y>=height.x && height.y<=45 && bounds.size.y>.01f,root.name+" height");
                    Check(Mathf.Abs(bounds.min.y)<bounds.size.y*.08f,root.name+" pivot");
                    Check(plant.Kind!=PlantKind.Shrub || height.y<=3.5f,root.name+" shrub height");
                    Check(plant.Kind!=PlantKind.EvergreenConifer || plant.Foliage.Length>0,root.name+" needles");
                    Check(!plant.Deciduous || plant.Winter || PlantGeometry.HasFramework(root,plant),root.name+" winter model needs a separate crown and trunk");
                    Check(!plant.Foliage.Intersect(plant.Wood).Any(),root.name+" shared wood and foliage slot");
                    foreach(var seasonal in new[]{plant.Spring,plant.Autumn,plant.Winter})
                        if(seasonal)Check(ForestTerrainGenerator.IsValidTerrainTree(seasonal),seasonal.name+" incompatible seasonal mesh");
                    if(lod)foreach(var level in lod.GetLODs())
                        foreach(var part in level.renderers)
                        {
                            if(!part || !part.TryGetComponent<MeshFilter>(out var filter) || !filter.sharedMesh)continue;
                            Check(filter.sharedMesh.subMeshCount==part.sharedMaterials.Length && part.sharedMaterials.All(m=>m),part.name+" material slots");
                        }
                }
                foreach(var rule in b.Details)
                {
                    if(rule==null || !rule.Enabled)continue;
                    Check(rule.Model,b.name+" missing detail");
                    if(!rule.Model)continue;
                    var bounds=PlantGeometry.Measure(rule.Model);
                    var target=rule.HeightMetres.y>0?rule.HeightMetres:rule.ScaleRange*bounds.size.y;
                    Check(target.x>0 && target.y>=target.x && target.y<=(rule.Habitat==DetailHabitat.Shore?3:1.2f),rule.Model.name+" detail height");
                    log.AppendLine($"Detail {rule.Model.name} {rule.Habitat} native {bounds.size} target {target} m");
                }
            }
            var path=Path.GetFullPath("Logs/SIMARGL-Vegetation.txt");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path,log.ToString());
            Debug.Log($"Landscape validation, {errors} entries to review in {path}");
        }
    }
}
