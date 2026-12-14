using UnityEngine;

namespace Simargl.World
{
    internal sealed class Horizon : MonoBehaviour
    {
        private Mesh mesh;
        private Material material;
        internal GameObject Rim { get; private set; }

        internal void Build(TerrainData data, Material template, Season season, int seed,BiomeProfile biome)
        {
            var size=data.size;
            var settings=biome?biome.Horizon:new HorizonSettings();
            const int count = 896, rings = 54;
            var points = new Vector3[count*rings];
            var indices = new int[6*count*(rings-1)];
            float shift = (seed&65535)*.03f;
            int cursor = 0;
            var center = size*.5f;
            center.y = .16f*size.y;
            for(int i=0;i<count;i++)
            {
                float a = i*2f*Mathf.PI/count;
                var d = new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
                var edge = Vector3.Scale(d,size)*(.5f/Mathf.Max(Mathf.Abs(d.x),Mathf.Abs(d.z)));
                float flank=Mathf.PerlinNoise(shift+d.x*1.3f,d.z*1.3f);
                float boundary=data.GetInterpolatedHeight(Mathf.Clamp01(.5f+edge.x/size.x),Mathf.Clamp01(.5f+edge.z/size.z));
                for(int ring=0;ring<rings;ring++)
                {
                    float distance = settings.Range*ring*ring/((rings-1)*(rings-1));
                    var world = center+edge+d*(distance-1f);
                    var p=world*settings.Frequency;
                    float ridge = 1f-Mathf.Abs(2f*Mathf.PerlinNoise(shift+p.x*.0022f,p.z*.0022f)-1f);
                    float undulation = ridge*ridge*.39f+.53f*Mathf.PerlinNoise(shift+p.x*.006f,p.z*.006f)
                        + .23f*Mathf.PerlinNoise(p.x*.019f,shift+p.z*.019f)
                        + .092f*Mathf.PerlinNoise(p.x*.043f,shift+p.z*.043f);
                    if(settings.Shape==Skyline.Dunes)undulation=.28f+.16f*Mathf.Sin(p.x*.021f+p.z*.006f+ridge*2)+.08f*ridge;
                    if(settings.Shape==Skyline.Plain)undulation*=.035f;
                    float canopy=settings.Canopy*Mathf.SmoothStep(0,1,Mathf.InverseLerp(.32f,.62f,ridge))*(.68f+.32f*Mathf.PerlinNoise(p.x*.17f,p.z*.17f));
                    if(biome && (!biome.Vegetation.Enabled || biome.Props.Count==0))canopy=0;
                    p=world;
                    float rise=settings.Height*undulation;
                    switch(settings.Shape)
                    {
                        case Skyline.FlatPlain:rise*=.09f;break;
                        case Skyline.WetlandHorizon:rise*=.16f;break;
                        case Skyline.ForestHorizon:rise*=.33f;break;
                        case Skyline.RollingHills:rise*=.35f+.48f*flank;break;
                        case Skyline.MountainRanges:
                            float near=Mathf.Exp(-Mathf.Pow((distance-530)/330,2));
                            float mid=Mathf.Exp(-Mathf.Pow((distance-1280)/420,2));
                            float high=Mathf.Exp(-Mathf.Pow((distance-2130)/550,2));
                            rise*=.15f+(.31f*near+.68f*mid+high)*(.33f+flank);
                            canopy*=1-Mathf.SmoothStep(0,1,distance/940);
                            break;
                        case Skyline.Custom:rise*=settings.DistanceProfile.Evaluate(distance/settings.Range);break;
                    }
                    float height=settings.Shape==Skyline.Sea?0:Mathf.Lerp(boundary,center.y,Mathf.SmoothStep(0,1,distance/530))* .48f + boundary*.52f + rise;
                    p.y=Mathf.Lerp(boundary,height,Mathf.SmoothStep(0,1,distance/640f))
                        +(settings.Shape==Skyline.Sea?0:canopy*Mathf.SmoothStep(0,1,distance/42f))-(ring==0?1.2f:0);
                    int v = ring*count+i;
                    points[v] = p;
                    if(ring==0)continue;
                    int next = ring*count+(i+1)%count;
                    indices[cursor++]=v-count;indices[cursor++]=next-count;indices[cursor++]=v;
                    indices[cursor++]=v;indices[cursor++]=next-count;indices[cursor++]=next;
                }
            }
            mesh = new Mesh { name="Distant ridges",vertices=points,triangles=indices };
            mesh.RecalculateNormals();
            Rim = new GameObject("Distant ridges",typeof(MeshFilter),typeof(MeshRenderer));
            Rim.transform.SetParent(transform,false);
            Rim.GetComponent<MeshFilter>().sharedMesh = mesh;
            material = new Material(template);
            material.color = season==Season.Winter ? new Color(.66f,.69f,.71f) : settings.Color;
            if(biome && biome.Composition.Fields)
            {
                var vegetation=Resources.Load<Shader>("Vegetation");
                if(vegetation && vegetation.isSupported)
                {
                    material.shader=vegetation;
                    material.EnableKeyword("LANDSCAPE_RIM");
                    material.SetFloat("_Smoothness",.16f);
                }
            }
            var r = Rim.GetComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        private void OnDestroy()
        {
            if (Application.isPlaying)
            {
                if(mesh) Destroy(mesh);
                if(material) Destroy(material);
            }
            else
            {
                if(mesh) DestroyImmediate(mesh);
                if(material) DestroyImmediate(material);
            }
        }
    }
}
