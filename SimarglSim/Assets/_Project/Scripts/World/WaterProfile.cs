using UnityEngine;

namespace Simargl.World
{
    public enum WaterKind { Lake, River, Pond, Marsh, Coast, Puddle }

    [CreateAssetMenu(menuName="SIMARGL/Graphics/Water")]
    public sealed class WaterProfile : ScriptableObject
    {
        public WaterKind Kind;
        public Color Refraction=new Color(.27f,.54f,.48f), Scattering=new Color(.08f,.24f,.19f);
        [Range(.1f,25)] public float Transparency=4;
        [Range(0,1)] public float Turbidity=.2f;
        [Range(0,2)] public float WaveStrength=.42f;
        [Range(0,30)] public float CurrentKmh;
        [Range(0,1)] public float Foam=.35f;
        public bool Caustics=true;
        public Material Ice;
    }
}
