using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Simargl.World
{
    internal sealed class UnderstoryRenderer : MonoBehaviour
    {
        private sealed class Batch
        {
            public Material Material;
            public Mesh Mesh;
            public float Height;
            public readonly List<Matrix4x4> Instances=new List<Matrix4x4>();
        }
        private sealed class Patch
        {
            public Bounds Bounds;
            public readonly List<(Batch,Matrix4x4)> Items=new List<(Batch,Matrix4x4)>();
        }
        private const float Step=16;
        private readonly Dictionary<Vector2Int,Patch> patches=new Dictionary<Vector2Int,Patch>();
        private readonly List<Vector2Int> old=new List<Vector2Int>();
        private readonly List<(UnderstoryProfile.Cluster,Batch[])> groups=new List<(UnderstoryProfile.Cluster,Batch[])>();
        private readonly Plane[] planes=new Plane[6];
        private readonly Matrix4x4[] data=new Matrix4x4[1023];
        private readonly Dictionary<(Material,PlantKind,Color),Material> owned=new Dictionary<(Material,PlantKind,Color),Material>();
        private Terrain terrain;
        private ForestTerrainGenerator generator;
        private BiomeProfile biome;
        private int seed;

        internal void Initialize(ForestTerrainGenerator owner,Terrain ground)
        {
            generator=owner;terrain=ground;biome=owner.ActiveBiome;seed=owner.LastSeed;
            var shader=Resources.Load<Shader>("Vegetation");
            foreach(var c in biome.Understory.Clusters)
            {
                if(c==null||c.GroupsPer100m2<=0||c.Variants==null)continue;
                var entries=new List<Batch>();
                foreach(var p in c.Variants)
                {
                    if(!p||!p.TryGetComponent<MeshFilter>(out var f)||!f.sharedMesh||!p.TryGetComponent<MeshRenderer>(out var r)||!r.sharedMaterial)continue;
                    var original=r.sharedMaterial;var key=(original,c.Kind,c.Tint);
                    if(!owned.TryGetValue(key,out var mat))
                    {
                        mat=new Material(original);owned.Add(key,mat);
                        if(shader && shader.isSupported && original.shader.name=="HDRP/Lit")
                        {
                            var keywords=mat.shaderKeywords;
                            mat.shader=shader;mat.shaderKeywords=keywords;
                            if(mat.IsKeywordEnabled("_ALPHATEST_ON"))
                            {
                                mat.renderQueue=(int)RenderQueue.AlphaTest;
                                mat.SetFloat("_ZTestGBuffer",(float)CompareFunction.LessEqual);
                                mat.SetFloat("_ZTestDepthEqualForOpaque",(float)CompareFunction.LessEqual);
                            }
                            mat.EnableKeyword(c.Kind==PlantKind.Rock?"LANDSCAPE_ROCK":"LOW_SHRUB");
                            mat.SetColor("_BaseColor",original.GetColor("_BaseColor")*c.Tint*(biome.VisualSeason==Season.Autumn && (c.Kind==PlantKind.Shrub||c.Kind==PlantKind.GroundCover)?new Color(1.28f,.82f,.51f):Color.white));
                        }
                        mat.enableInstancing=true;
                    }
                    entries.Add(new Batch{Material=mat,Mesh=f.sharedMesh,Height=Mathf.Max(.01f,f.sharedMesh.bounds.size.y)});
                }
                if(entries.Count>0)groups.Add((c,entries.ToArray()));
            }
        }

        private Patch Build(Vector2Int id)
        {
            var patch=new Patch();
            var random=new System.Random(unchecked(seed^id.x*73856093^id.y*19349663));
            float Unit()=>(float)random.NextDouble();
            var d=terrain.terrainData;
            var origin=terrain.GetPosition();
            var size=d.size;
            float min=float.MaxValue,max=float.MinValue;
            foreach(var (c,variants) in groups)
            {
                float count=c.GroupsPer100m2*Step*Step*.01f;
                if(biome.VisualSeason==Season.Winter)count*=c.WinterFraction;
                int n=Mathf.FloorToInt(count+Unit());
                for(int i=0;i<n;i++)
                {
                    float x=(id.x+Unit())*Step,z=(id.y+Unit())*Step;
                    float moisture=Mathf.PerlinNoise(x*.046f+51,z*.046f+91);
                    if(moisture<.29f+Unit()*.22f)continue;
                    int amount=random.Next(1,c.GroupSize+1);
                    for(int j=0;j<amount;j++)
                    {
                        float u=(x+(Unit()-.5f)*3.8f)/size.x,v=(z+(Unit()-.5f)*3.8f)/size.z;
                        if(u<=0||u>=1||v<=0||v>=1||LandscapeWater.Submerged(biome.Water,d,u,v)||d.GetSteepness(u,v)>c.MaxSlope)continue;
                        var variant=variants[random.Next(variants.Length)];
                        float h=Mathf.Lerp(c.Height.x,c.Height.y,Unit()*Unit());
                        float scale=h/variant.Height;
                        float y=d.GetInterpolatedHeight(u,v)-h*c.Burial;
                        min=Mathf.Min(min,y);max=Mathf.Max(max,y+h);
                        var pos=origin+new Vector3(u*size.x,y,v*size.z);
                        var tilt=Quaternion.FromToRotation(Vector3.up,d.GetInterpolatedNormal(u,v));
                        var rotation=Quaternion.Slerp(Quaternion.identity,tilt,c.Kind==PlantKind.Rock?.84f:.19f)*Quaternion.Euler(0,Unit()*360,0);
                        patch.Items.Add((variant,Matrix4x4.TRS(pos,rotation,Vector3.one*scale)));
                    }
                }
            }
            if(patch.Items.Count>0)patch.Bounds=new Bounds(origin+new Vector3((id.x+.5f)*Step,(max+min)*.5f,(id.y+.5f)*Step),new Vector3(Step+11,max-min+6,Step+11));
            return patch;
        }

        internal void Draw(Camera camera)
        {
            if(!camera||!terrain||!terrain.terrainData||!isActiveAndEnabled)return;
            var eye=camera.transform.position;
            var local=eye-terrain.GetPosition();
            float reach=Mathf.Clamp(generator.GraphicsProfile.GrassDistance*1.18f,24,100);
            int x=Mathf.FloorToInt(local.x/Step),z=Mathf.FloorToInt(local.z/Step),n=Mathf.CeilToInt(reach/Step);
            GeometryUtility.CalculateFrustumPlanes(camera,planes);
            old.Clear();
            foreach(var k in patches.Keys)if(Mathf.Abs(k.x-x)>n||Mathf.Abs(k.y-z)>n)old.Add(k);
            foreach(var k in old)patches.Remove(k);
            for(int j=z-n;j<=z+n;j++)for(int i=x-n;i<=x+n;i++)
            {
                var id=new Vector2Int(i,j);
                if(!patches.TryGetValue(id,out var patch))patches.Add(id,patch=Build(id));
                if(patch.Items.Count==0||!GeometryUtility.TestPlanesAABB(planes,patch.Bounds))continue;
                foreach(var (b,m) in patch.Items)
                {
                    float dist=((Vector3)m.GetColumn(3)-eye).sqrMagnitude;
                    if(dist>=reach*reach)continue;
                    var transform=m;
                    float fade=Mathf.InverseLerp(reach*reach*.58f,reach*reach,dist);
                    transform.m13-=fade*b.Height*m.GetColumn(1).magnitude;
                    b.Instances.Add(transform);
                }
            }
            foreach(var (_,entries) in groups)foreach(var b in entries)
            {
                for(int i=0;i<b.Instances.Count;i+=data.Length)
                {
                    int count=Math.Min(data.Length,b.Instances.Count-i);
                    b.Instances.CopyTo(i,data,0,count);
                    Graphics.DrawMeshInstanced(b.Mesh,0,b.Material,data,count,null,ShadowCastingMode.On,true,gameObject.layer,camera,LightProbeUsage.Off);
                }
                b.Instances.Clear();
            }
        }

        private void OnDestroy()
        {
            foreach(var m in owned.Values)if(m)Destroy(m);
            owned.Clear();patches.Clear();groups.Clear();
        }
    }
}
