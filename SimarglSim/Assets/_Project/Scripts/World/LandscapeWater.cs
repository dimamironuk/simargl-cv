using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace Simargl.World
{
    internal sealed class LandscapeWater : MonoBehaviour
    {
        private WaterSurface surface;
        private WaterProfile profile;
        private float heading;

        internal static float Radius(WaterRenderingSettings settings,Vector3 size,float u,float v)
        {
            float dx=(u-settings.Center.x)*size.x, dz=(v-settings.Center.y)*size.z;
            float angle=settings.Rotation*Mathf.Deg2Rad;
            float a=Mathf.Cos(angle),b=Mathf.Sin(angle);
            float x=(dx*a-dz*b)*2/Mathf.Max(.1f,settings.Extent.x);
            float z=(dz*a+dx*b)*2/Mathf.Max(.1f,settings.Extent.y);
            if(settings.Profile.Kind==WaterKind.Coast)return z;
            if(settings.Profile.Kind==WaterKind.River)return Mathf.Max(Mathf.Abs(z),Mathf.Abs(x+.2f*Mathf.Sin(z*7)));
            return Mathf.Sqrt(x*x+z*z)+.12f*(Mathf.PerlinNoise(x*3+20,z*3+20)-.5f);
        }

        internal static void Basin(WaterRenderingSettings settings,Vector3 size,float[,] heights)
        {
            if(!settings.Profile || settings.CarveDepth<=0)return;
            int n=heights.GetLength(0);
            for(int y=0;y<n;y++)for(int x=0;x<n;x++)
            {
                float r=Radius(settings,size,x/(n-1f),y/(n-1f));
                float dx=(x/(n-1f)-settings.Center.x)*size.x;
                float dz=(y/(n-1f)-settings.Center.y)*size.z;
                float angle=settings.Rotation*Mathf.Deg2Rad;
                float a=Mathf.Cos(angle),b=Mathf.Sin(angle);
                float extent=Mathf.Max(Mathf.Abs(dx*a-dz*b)*2/Mathf.Max(.1f,settings.Extent.x),Mathf.Abs(dz*a+dx*b)*2/Mathf.Max(.1f,settings.Extent.y));
                if(settings.Profile.Kind==WaterKind.Coast)extent=r;
                if(extent>1.24f)continue;
                float bed=settings.LocalHeight-Mathf.SmoothStep(-.7f,settings.CarveDepth,Mathf.InverseLerp(.95f,.53f,r));
                float edge=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.99f,1.24f,extent));
                heights[y,x]=Mathf.Lerp(Mathf.Clamp01(bed/size.y),heights[y,x],edge);
            }
        }

        internal static bool Submerged(WaterRenderingSettings settings,TerrainData data,float u,float v)
        {
            return settings.Profile && Radius(settings,data.size,u,v)<=1 && data.GetInterpolatedHeight(u,v)<settings.LocalHeight+.12f;
        }

        internal void Build(Terrain terrain,WaterRenderingSettings settings)
        {
            profile=settings.Profile;
            heading=settings.Rotation;
            var size=terrain.terrainData.size;
            var go=settings.Frozen?GameObject.CreatePrimitive(PrimitiveType.Quad):new GameObject();
            go.name=profile.Kind.ToString();
            go.transform.SetParent(transform,false);
            go.transform.localPosition=new Vector3(size.x*settings.Center.x,settings.LocalHeight,size.z*settings.Center.y);
            go.transform.localRotation=Quaternion.Euler(settings.Frozen?90:0,heading,0);
            float x=Mathf.Max(.2f,settings.Extent.x),z=Mathf.Max(.2f,settings.Extent.y);
            go.transform.localScale=settings.Frozen?new Vector3(x,z,1):new Vector3(x,1,z);
            if(settings.Frozen)
            {
                go.GetComponent<Collider>().enabled=false;
                go.GetComponent<MeshRenderer>().sharedMaterial=profile.Ice;
                if(!profile.Ice) { go.SetActive(false);Debug.LogWarning("Frozen water needs an ice material.",profile); }
                return;
            }
            surface=go.AddComponent<WaterSurface>();
            surface.surfaceType=profile.Kind==WaterKind.River?WaterSurfaceType.River:
                profile.Kind==WaterKind.Puddle || profile.Kind==WaterKind.Pond || profile.Kind==WaterKind.Marsh?WaterSurfaceType.Pool:WaterSurfaceType.OceanSeaLake;
            surface.geometryType=profile.Kind==WaterKind.Coast?WaterGeometryType.Infinite:WaterGeometryType.Quad;
            surface.cpuSimulation=false;
            surface.scatteringColor=profile.Scattering;
            surface.refractionColor=profile.Refraction;
            surface.absorptionDistance=Mathf.Max(.1f,profile.Transparency*(1-.88f*profile.Turbidity));
            surface.maxRefractionDistance=Mathf.Min(3,surface.absorptionDistance);
            surface.largeCurrentSpeedValue=profile.CurrentKmh;
            surface.largeCurrentOrientationValue=90-heading;
            surface.largeBand0Multiplier=surface.largeBand1Multiplier=profile.WaveStrength;
            surface.foam=profile.Foam>0;
            surface.simulationFoamAmount=profile.Foam;
        }

        internal void Weather(GraphicsQualityProfile quality,float wind,float angle,bool rain)
        {
            if(!surface)return;
            surface.caustics=profile.Caustics && quality.Caustics;
            surface.causticsBand=0;
            surface.largeWindSpeed=wind*3.6f;
            surface.largeWindOrientationValue=angle;
            surface.ripplesWindOrientationValue=angle;
            surface.ripplesWindSpeed=Mathf.Clamp(wind*profile.WaveStrength*2+(rain?3:0),.1f,15);
            surface.ripplesFadeStart=quality.RippleDistance;
            surface.ripplesFadeDistance=Mathf.Max(1,quality.RippleDistance);
            surface.ripples=quality.RippleDistance>0;
        }
    }
}
