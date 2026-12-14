using System;
using UnityEngine;

namespace Simargl.World
{
    [CreateAssetMenu(menuName="SIMARGL/Environment/Understory")]
    public sealed class UnderstoryProfile : ScriptableObject
    {
        [Serializable]
        public sealed class Cluster
        {
            public PlantKind Kind;
            public GameObject[] Variants=Array.Empty<GameObject>();
            public Vector2 Height=new Vector2(.25f,.95f);
            [Range(0,12)] public float GroupsPer100m2=1;
            [Range(1,8)] public int GroupSize=3;
            [Range(0,1)] public float Burial;
            [Range(0,85)] public float MaxSlope=32;
            [Range(0,1)] public float WinterFraction;
            public Color Tint=Color.white;
        }
        public Cluster[] Clusters=Array.Empty<Cluster>();
    }
}
