using UnityEngine;

namespace Simargl.World
{
    [CreateAssetMenu(menuName="SIMARGL/Environment/Snow")]
    public sealed class SnowRenderingProfile : ScriptableObject
    {
        [Range(0,1)] public float Coverage=1, Freshness=.84f, Smoothness=.27f, Ice, Detail=.33f;
        [Range(.05f,.85f)] public float MinUp=.38f;
        public Texture2D Albedo, Normal;
    }
}
