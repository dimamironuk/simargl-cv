using System;
using UnityEngine;

namespace Simargl.World
{
    public enum PlantKind { Other, DeciduousTree, EvergreenConifer, DeciduousConifer, EvergreenBroadleaf, Shrub, Grass, Fern, DeadVegetation, Moss, Rock, DeadWood, GroundCover }
    public enum DetailHabitat { General, Sun, Shade, Shore, Crop, Stubble, Margin }

    [Serializable]
    public sealed class SeasonalSettings
    {
        [Range(0,1)] public float WinterSnow=.9f;
        [Range(0,1)] public float AutumnLeafFall=.33f;
        [Range(0,1)] public float WinterGrass=.12f;
        public Color SummerGrass=new Color(.47f,.61f,.21f);
        public Color AutumnGrass=new Color(.68f,.53f,.26f);
        public Color WinterGrassColor=new Color(.55f,.46f,.32f);
        public Color Grass(Season season)=>season==Season.Winter?WinterGrassColor:season==Season.Autumn?AutumnGrass:SummerGrass;
    }

    [Serializable]
    public sealed class PlantSeason
    {
        public PlantKind Kind;
        public GameObject Spring, Autumn, Winter;
        public Vector2 HeightMetres;
        [Range(.35f,1.4f)] public float CrownWidth=1;
        [Range(0,1)] public float JuvenileChance=.16f;
        [Range(0,1)] public float AutumnLoss=1;
        public Color SummerTint=Color.white;
        [ColorUsage(false,true)] public Color AutumnTint=new Color(1.85f,.72f,.24f);
        public Material[] Foliage=Array.Empty<Material>();
        public Material[] Wood=Array.Empty<Material>();
        public Texture2D BarkNormal;
        public bool Deciduous => Kind==PlantKind.DeciduousTree || Kind==PlantKind.DeciduousConifer;
        public GameObject Select(GameObject source,Season season)
        {
            if(season==Season.Winter && Winter)return Winter;
            if(season==Season.Autumn && Autumn)return Autumn;
            if(season==Season.Spring && Spring)return Spring;
            return source;
        }
        public bool IsFoliage(Material material)
        {
            if(!material)return false;
            if(Wood!=null && Array.IndexOf(Wood,material)>=0)return false;
            if(Foliage!=null && Array.IndexOf(Foliage,material)>=0)return true;
            string tex=material.mainTexture?material.mainTexture.name:"";
            string key=(tex+" "+material.name).ToLowerInvariant();
            if(key.Contains("bark") || key.Contains("trunk") || key.Contains("wood"))return false;
            return key.Contains("leaf") || key.Contains("leaves") || key.Contains("needle") || key.Contains("flower") || key.Contains("bloom");
        }
    }

    public static class PlantGeometry
    {
        public static GameObject Root(GameObject prefab)
        {
            var groups=prefab.GetComponentsInChildren<LODGroup>(true);
            return groups.Length==1?groups[0].gameObject:prefab;
        }

        public static Bounds Measure(GameObject root)
        {
            var group=root.GetComponent<LODGroup>();
            Renderer[] parts=group && group.lodCount>0?group.GetLODs()[0].renderers:root.GetComponentsInChildren<MeshRenderer>(true);
            Bounds result=default;
            bool found=false;
            foreach(var part in parts)
            {
                if(!part || !part.TryGetComponent<MeshFilter>(out var filter) || !filter.sharedMesh)continue;
                var transform=root.transform.worldToLocalMatrix*part.localToWorldMatrix;
                var bounds=filter.sharedMesh.bounds;
                for(int k=0;k<8;k++)
                {
                    var sign=new Vector3((k&1)==0?1:-1,(k&2)==0?1:-1,(k&4)==0?1:-1);
                    var corner=transform.MultiplyPoint3x4(bounds.center+Vector3.Scale(bounds.extents,sign));
                    if(!found){result=new Bounds(corner,Vector3.zero);found=true;}
                    else result.Encapsulate(corner);
                }
            }
            return result;
        }

        public static bool HasFramework(GameObject root,PlantSeason plant)
        {
            bool leaves=false,wood=false;
            foreach(var part in root.GetComponentsInChildren<MeshRenderer>(true))
            foreach(var material in part.sharedMaterials)
            {
                if(!material)continue;
                if(plant.IsFoliage(material))leaves=true;
                else if(!material.IsKeywordEnabled("_ALPHATEST_ON") || material.mainTexture && material.mainTexture.name.ToLowerInvariant().Contains("bark") || Array.IndexOf(plant.Wood,material)>=0)wood=true;
            }
            return leaves && wood;
        }
    }
}
