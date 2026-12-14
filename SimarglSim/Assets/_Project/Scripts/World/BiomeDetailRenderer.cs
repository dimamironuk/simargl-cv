using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Simargl.World
{
    internal sealed class BiomeDetailRenderer : MonoBehaviour
    {
        private sealed class Part
        {
            public Mesh Mesh;
            public Material Material;
            public int Index;
            public Matrix4x4 Local;
        }
        private sealed class Rule
        {
            public float Distance;
            public readonly List<Part> Parts=new List<Part>();
            public readonly Dictionary<Vector2Int,Matrix4x4[]> Patches=new Dictionary<Vector2Int,Matrix4x4[]>();
        }
        internal float DistanceLimit=45;
        private Terrain terrain;
        private Rule[] rules;
        private readonly List<Material> materials=new List<Material>();
        private readonly Matrix4x4[] batch=new Matrix4x4[1023];
        private readonly Plane[] planes=new Plane[6];
        private readonly List<Vector2Int> discard=new List<Vector2Int>();
        internal void Initialize(Terrain owner,IReadOnlyList<BiomeDetailRule> source,BiomeProfile biome)
        {
            var vegetation=Resources.Load<Shader>("Vegetation");
            terrain=owner;rules=new Rule[source.Count];
            for(int i=0;i<source.Count;i++)
            {
                var config=source[i];var rule=rules[i]=new Rule{Distance=config.DetailDistance};
                foreach(var renderer in config.Model.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if(!renderer.TryGetComponent<MeshFilter>(out var filter)||!filter.sharedMesh)continue;
                    var shared=renderer.sharedMaterials;if(shared.Length==0)continue;
                    for(int m=0;m<filter.sharedMesh.subMeshCount;m++)
                    {
                        var original=shared[Mathf.Min(m,shared.Length-1)];if(!original)continue;
                        var mat=new Material(original){enableInstancing=true};materials.Add(mat);
                        if(vegetation && vegetation.isSupported && (original.shader.name=="HDRP/Lit" || original.shader==vegetation))
                        {
                            var keywords=mat.shaderKeywords;
                            mat.shader=vegetation;
                            mat.shaderKeywords=keywords;
                            mat.EnableKeyword("MEADOW_BLADES");
                            mat.enableInstancing=true;
                        }
                        var color=Color.Lerp(config.HealthyColor,config.DryColor,.35f);
                        if(config.BotanicalPrefab)
                        {
                            color=biome.Seasonal.Grass(biome.VisualSeason);
                            if(config.Habitat==DetailHabitat.Stubble && biome.VisualSeason!=Season.Winter)color=biome.Seasonal.AutumnGrass;
                            mat.SetFloat("_TransmissionMask",.36f);
                        }
                        if(mat.HasProperty("_BaseColor"))mat.SetColor("_BaseColor",mat.GetColor("_BaseColor")*color);
                        else if(mat.HasProperty("_Color"))mat.color*=color;
                        rule.Parts.Add(new Part{Mesh=filter.sharedMesh,Material=mat,Index=m,Local=config.Model.transform.worldToLocalMatrix*renderer.localToWorldMatrix});
                    }
                }
            }
            owner.detailObjectDistance=0;
        }
        internal void Draw(Camera camera)
        {
            if(!terrain||!camera||rules==null||!isActiveAndEnabled)return;
            Shader.SetGlobalFloat("_LandscapeGrassRange",DistanceLimit);
            var data=terrain.terrainData;var origin=terrain.GetPosition();var size=data.size;
            int n=data.detailPatchCount;if(n<=0)return;
            float sx=size.x/n,sz=size.z/n;var eye=camera.transform.position-origin;
            GeometryUtility.CalculateFrustumPlanes(camera,planes);
            for(int i=0;i<rules.Length;i++)
            {
                var r=rules[i];if(r.Parts.Count==0)continue;
                float distance=Mathf.Min(r.Distance,DistanceLimit);
                if(eye.y>data.size.y+distance)continue;
                int x0=Mathf.Clamp(Mathf.FloorToInt((eye.x-distance)/sx),0,n-1),x1=Mathf.Clamp(Mathf.FloorToInt((eye.x+distance)/sx),0,n-1);
                int z0=Mathf.Clamp(Mathf.FloorToInt((eye.z-distance)/sz),0,n-1),z1=Mathf.Clamp(Mathf.FloorToInt((eye.z+distance)/sz),0,n-1);
                discard.Clear();foreach(var key in r.Patches.Keys)if(key.x<x0||key.x>x1||key.y<z0||key.y>z1)discard.Add(key);
                foreach(var key in discard)r.Patches.Remove(key);
                for(int z=z0;z<=z1;z++)for(int x=x0;x<=x1;x++)
                {
                    var bounds=new Bounds(origin+new Vector3((x+.5f)*sx,size.y*.5f,(z+.5f)*sz),new Vector3(sx+2,size.y+4,sz+2));
                    if(!GeometryUtility.TestPlanesAABB(planes,bounds))continue;
                    var key=new Vector2Int(x,z);
                    if(!r.Patches.TryGetValue(key,out var matrices))
                    {
                        var samples=data.ComputeDetailInstanceTransforms(x,z,i,1,out _);
                        matrices=new Matrix4x4[samples.Length];
                        for(int j=0;j<samples.Length;j++)
                        {
                            var t=samples[j];matrices[j]=Matrix4x4.TRS(origin+new Vector3(t.posX,t.posY,t.posZ),Quaternion.Euler(0,t.rotationY*Mathf.Rad2Deg,0),new Vector3(t.scaleXZ,t.scaleY,t.scaleXZ));
                        }
                        r.Patches.Add(key,matrices);
                    }
                    foreach(var part in r.Parts)
                    {
                        int count=0;float limit=distance*distance;
                        foreach(var matrix in matrices)
                        {
                            var p=(Vector3)matrix.GetColumn(3)-origin-eye;
                            if(p.sqrMagnitude>limit)continue;
                            batch[count++]=matrix*part.Local;
                            if(count==1023){Submit(part,count,camera);count=0;}
                        }
                        if(count>0)Submit(part,count,camera);
                    }
                }
            }
        }
        private void Submit(Part part,int count,Camera camera)
        {
            Graphics.DrawMeshInstanced(part.Mesh,part.Index,part.Material,batch,count,null,DistanceLimit>50?ShadowCastingMode.On:ShadowCastingMode.Off,true,terrain.gameObject.layer,camera,LightProbeUsage.Off);
        }
        private void OnDestroy()
        {
            foreach(var material in materials)if(material){if(Application.isPlaying)Destroy(material);else DestroyImmediate(material);}
            materials.Clear();rules=null;
        }
    }
}
