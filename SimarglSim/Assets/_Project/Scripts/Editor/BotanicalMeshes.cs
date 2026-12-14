using System.Collections.Generic;
using Simargl.World;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace Simargl.Editor
{
    internal static class BotanicalMeshes
    {
        internal static GameObject Build(string folder,string name,int count,float height,float width,float radius,float curve,int seed,bool heads,LandscapeLibrary library)
        {
            string path=folder+"/"+name;
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(path+".prefab");
            if(prefab)return prefab;
            var mesh=AssetDatabase.LoadAssetAtPath<Mesh>(path+".asset");
            if(!mesh)
            {
                var points=new List<Vector3>();
                var uv=new List<Vector2>();
                var normals=new List<Vector3>();
                var indices=new List<int>();
                var random=new System.Random(seed);
                float Unit()=>(float)random.NextDouble();
                void Blade(Vector3 root,Vector3 direction,float size,float breadth,float lean,int joints,bool head)
                {
                    float spin=Unit()*1.7f-.85f;
                    for(int j=0;j<=joints;j++)
                    {
                        float t=j/(float)joints;
                        var pos=root+Vector3.up*(size*t*(1-lean*.17f*t*t))+direction*(size*lean*(.12f*t+.88f*t*t));
                        var edge=Quaternion.AngleAxis(spin*t*82,Vector3.up)*Vector3.Cross(direction,Vector3.up);
                        float w=breadth*.5f*(head?Mathf.Sin(t*3.1f)*.85f+.16f:1-.985f*t*t);
                        var normal=(direction*.58f+Vector3.up*(.52f+.6f*t)).normalized;
                        int v=points.Count;
                        points.Add(pos-edge*w);points.Add(pos+edge*w);
                        normals.Add(normal);normals.Add(normal);
                        uv.Add(new Vector2(0,head?1:t));uv.Add(new Vector2(1,head?1:t));
                        if(j==0)continue;
                        indices.Add(v-2);indices.Add(v);indices.Add(v-1);
                        indices.Add(v-1);indices.Add(v);indices.Add(v+1);
                    }
                }
                for(int i=0;i<count;i++)
                {
                    float a=Unit()*Mathf.PI*2;
                    var dir=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
                    float d=Mathf.Sqrt(Unit());
                    var root=dir*(radius*d)-Vector3.up*.016f;
                    float h=height*(.52f+.54f*Unit())*(1-.14f*d);
                    bool stem=heads && i%6==0;
                    float lean=stem?.095f:curve*(.32f+d*.6f+Unit()*.32f);
                    Blade(root,dir,h,stem?width*.46f:width*(.62f+.46f*Unit()),lean,3,false);
                    if(stem)Blade(root+Vector3.up*(h*.96f)+dir*(lean*h),dir,h*.16f,width*1.75f,.15f,4,true);
                }
                mesh=new Mesh{name=name};
                mesh.SetVertices(points);mesh.SetNormals(normals);mesh.SetUVs(0,uv);mesh.SetTriangles(indices,0);
                mesh.RecalculateTangents();mesh.RecalculateBounds();
                AssetDatabase.CreateAsset(mesh,path+".asset");
            }
            var material=AssetDatabase.LoadAssetAtPath<Material>(path+".mat");
            if(!material)
            {
                material=new Material(Shader.Find("HDRP/Lit")){name=name,enableInstancing=true};
                material.SetFloat("_DoubleSidedEnable",1);
                material.SetFloat("_DoubleSidedNormalMode",2);
                material.SetFloat("_Smoothness",.19f);
                material.SetFloat("_MaterialID",5);
                material.SetFloat("_TransmissionMask",.68f);
                material.SetFloat("_Thickness",.27f);
                if(library && library.foliage)
                {
                    using(var data=new SerializedObject(library.foliage))
                        material.SetFloat("_DiffusionProfileHash",Unity.Mathematics.math.asfloat(data.FindProperty("profile.hash").intValue));
                }
                HDMaterial.ValidateMaterial(material);
                AssetDatabase.CreateAsset(material,path+".mat");
            }
            var go=new GameObject(name,typeof(MeshFilter),typeof(MeshRenderer));
            try
            {
                go.GetComponent<MeshFilter>().sharedMesh=mesh;
                go.GetComponent<MeshRenderer>().sharedMaterial=material;
                return PrefabUtility.SaveAsPrefabAsset(go,path+".prefab");
            }
            finally { Object.DestroyImmediate(go); }
        }
    }
}
