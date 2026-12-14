using UnityEngine;

namespace Simargl.World
{
    internal sealed class LandscapeSurface : MonoBehaviour
    {
        private Texture2D terrainField;
        internal bool Ready => material;
        private Material material;
        private Terrain terrain;
        private BiomeProfile biome;
        private TerrainLayer snow;

        internal void Initialize(Terrain target,BiomeProfile profile,GraphicsQualityProfile quality)
        {
            terrain=target;
            biome=profile;
            var shader=Resources.Load<Shader>("LandscapeTerrain");
            if (!shader || !shader.isSupported) { Debug.LogWarning("Landscape shader unavailable, keeping HDRP Terrain Lit.");return; }
            var layers=target.terrainData.terrainLayers;
            material=new Material(shader){enableInstancing=true,name="Landscape Terrain Lit"};
            material.SetFloat("_EnableHeightBlend",1);
            material.SetFloat("_HeightTransition",biome.Surface.HeightTransition);
            material.EnableKeyword("_TERRAIN_BLEND_HEIGHT");
            material.EnableKeyword("_TERRAIN_INSTANCED_PERPIXEL_NORMAL");
            if (layers.Length>4)material.EnableKeyword("_TERRAIN_8_LAYERS");
            foreach(var layer in layers)
            {
                if(layer.normalMapTexture)material.EnableKeyword("_NORMALMAP");
                if(layer.maskMapTexture)material.EnableKeyword("_MASKMAP");
            }
            foreach(var rule in biome.TerrainLayers)
                if(rule!=null && rule.Enabled && rule.SnowLayer && rule.Layer){snow=rule.Layer;break;}
            terrainField=TerrainField.Build(target.terrainData);
            target.materialTemplate=material;
            Apply(quality);
        }

        internal void Apply(GraphicsQualityProfile quality)
        {
            if (!material) return;
            Shader.SetGlobalTexture("_TerrainField",terrainField);
            terrain.heightmapPixelError=quality.PixelError;
            terrain.basemapDistance=quality.SurfaceDistance;
            var cfg=biome.Surface;
            var layout=biome.Composition;
            var size=terrain.terrainData.size;
            if(layout.Fields || layout.GrassCover>.1f)terrain.basemapDistance=Mathf.Max(quality.SurfaceDistance,Mathf.Max(size.x,size.z)*1.5f);
            Shader.SetGlobalVector("_FieldGeometry",new Vector4(layout.ParcelMetres.x,layout.ParcelMetres.y,layout.GrassCover,layout.Moss?1:0));
            Shader.SetGlobalInteger("_ParcelSeed",terrain.GetComponentInParent<ForestTerrainGenerator>().LastSeed);
            Shader.SetGlobalTexture("_GroundMoss",layout.Moss);
            Shader.SetGlobalTexture("_GroundMossNormals",layout.MossNormals?layout.MossNormals:Texture2D.grayTexture);
            Shader.SetGlobalColor("_GroundCover",biome.Seasonal.Grass(biome.VisualSeason).linear);
            if(layout.Fields && layout.CropColors!=null)
                for(int i=0;i<4;i++)Shader.SetGlobalColor("_FieldColor"+i,i<layout.CropColors.Length?layout.CropColors[i]:Color.white);
            float radians=layout.FieldRotation*Mathf.Deg2Rad;
            Shader.SetGlobalVector("_ParcelRows",new Vector4(Mathf.Cos(radians),Mathf.Sin(radians),layout.Fields?layout.FurrowSpacing:0,biome.Snow.Freshness));
            Shader.SetGlobalVector("_LandscapeTerrain",new Vector4(cfg.MacroStart,cfg.MacroVariation,cfg.MicroStrength,Mathf.Cos(cfg.TriplanarSlope*Mathf.Deg2Rad)));
            Shader.SetGlobalVector("_LandscapeExtent",new Vector4(1/size.x,1/size.z,terrain.GetPosition().y,1/size.y));
            Shader.SetGlobalVector("_LandscapeDetail",new Vector4(quality.ParallaxDistance,cfg.Relief,terrain.GetPosition().x,terrain.GetPosition().z));
            var preset=biome.Snow.Profile;
            var albedo=preset && preset.Albedo?preset.Albedo:snow?snow.diffuseTexture:null;
            var normal=preset && preset.Normal?preset.Normal:snow?snow.normalMapTexture:null;
            var useSnow=biome.Snow.Enabled && albedo && normal;
            Shader.SetGlobalVector("_SnowGrain",preset?new Vector4(preset.Coverage,preset.Freshness,preset.Ice,preset.Detail):new Vector4(1,biome.Snow.Freshness,0,.3f));
            Shader.SetGlobalVector("_LandscapeSnow",new Vector4(preset?preset.MinUp:biome.Snow.MinUp,preset?preset.Smoothness:biome.Snow.Smoothness,useSnow?1:0,quality.Mode==LandscapeQuality.Performance?3:1));
            Shader.SetGlobalTexture("_LandscapeSnowAlbedo",useSnow?albedo:null);
            Shader.SetGlobalTexture("_LandscapeSnowNormal",useSnow?normal:null);
        }

        private void OnDestroy()
        {
            if(terrainField)
            {
                if(Application.isPlaying)Destroy(terrainField);else DestroyImmediate(terrainField);
            }
            if (!material)return;
            if(Application.isPlaying)Destroy(material);else DestroyImmediate(material);
        }
    }
}
