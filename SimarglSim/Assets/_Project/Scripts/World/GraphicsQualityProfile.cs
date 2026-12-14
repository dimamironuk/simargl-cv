using UnityEngine;

namespace Simargl.World
{
    public enum LandscapeQuality { Balanced, Performance, Ultra, Reference }

    [CreateAssetMenu(menuName="SIMARGL/Graphics/Quality")]
    public sealed class GraphicsQualityProfile : ScriptableObject
    {
        public LandscapeQuality Mode;
        [Min(1)] public float MeshDistance = 64, TreeDistance = 760, GrassDistance = 40, ShadowDistance = 96;
        [Range(1,4)] public int Cascades = 3;
        [Range(512,4096)] public int ShadowResolution = 2048;
        [Range(.1f,2)] public float LodBias = .62f;
        [Range(0,30)] public float ParallaxDistance;
        [Range(16,160)] public int CloudSteps = 48;
        [Range(0,100)] public float RippleDistance = 22;
        public bool CloudShadows = true, ContactShadows = true, VolumetricFog = true, Reflections, Caustics;
        [Range(1,8)] public float PixelError = 3;
        [Min(10)] public float SurfaceDistance = 420;

        public void Preset(LandscapeQuality mode)
        {
            Mode=mode;
            bool fast=mode==LandscapeQuality.Performance, ultra=mode==LandscapeQuality.Ultra, reference=mode==LandscapeQuality.Reference;
            MeshDistance=fast?42:reference?185:ultra?90:65;
            TreeDistance=fast?490:reference?1600:ultra?1100:780;
            GrassDistance=fast?22:reference?110:ultra?70:40;
            ShadowDistance=fast?54:reference?240:ultra?120:95;
            ShadowResolution=fast?1024:reference?4096:2048;
            Cascades=fast?2:reference?4:3;
            LodBias=fast?.38f:reference?1.4f:ultra?.82f:.6f;
            CloudSteps=fast?32:reference?128:ultra?80:48;
            ParallaxDistance=reference?14:ultra?7:0;
            RippleDistance=fast?0:reference?75:ultra?38:22;
            ContactShadows=CloudShadows=VolumetricFog=!fast;
            Caustics=Reflections=ultra||reference;
            PixelError=fast?5:reference?1:ultra?2:3;
            SurfaceDistance=fast?210:reference?1800:ultra?850:510;
        }

        internal static GraphicsQualityProfile Load(int index)
        {
            var mode=(LandscapeQuality)Mathf.Clamp(index,0,3);
            var asset=Resources.Load<GraphicsQualityProfile>("SIMARGL/Quality/"+mode);
            if(asset)return asset;
            if(!fallback[(int)mode])
            {
                asset=CreateInstance<GraphicsQualityProfile>();
                asset.hideFlags=HideFlags.HideAndDontSave;
                asset.Preset(mode);
                fallback[(int)mode]=asset;
            }
            return fallback[(int)mode];
        }
        private static readonly GraphicsQualityProfile[] fallback=new GraphicsQualityProfile[4];
    }
}
