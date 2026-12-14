using System;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;
using Simargl.World;

namespace Simargl.Editor
{
    public static class LandscapeAssets
    {
        private const string Root = "Assets/_Project/";
        private const string Materials = Root+"Materials/Environment/";
        private const string Config = Root+"Configs/SeasonalLandscape.asset";
        private const int Size = 512;

        [MenuItem("SIMARGL/Bake landscape assets")]
        public static void Bake()
        {
            var library = AssetDatabase.LoadAssetAtPath<LandscapeLibrary>(Config);
            if (!library)
            {
                library = ScriptableObject.CreateInstance<LandscapeLibrary>();
                AssetDatabase.CreateAsset(library,Config);
            }
            library.layers = new[]
            {
                Ground("Litter",new Color(.41f,.32f,.21f),0),
                Ground("Meadow",new Color(.41f,.49f,.225f),1),
                Ground("Powder",new Color(.85f,.89f,.93f),2),
                Ground("Loam",new Color(.33f,.255f,.18f),3)
            };
            library.foliage = AssetDatabase.LoadAssetAtPath<DiffusionProfileSettings>(
                "Packages/com.unity.render-pipelines.high-definition/Runtime/RenderPipelineResources/FoliageDiffusionProfile.asset");
            library.seasons = new[]{new Color(1,1.11f,.87f),Color.white,new Color(1.25f,.79f,.54f),new Color(.76f,.78f,.74f)};
            library.hills = Lit("Ridges",new Color(.29f,.375f,.28f));
            library.grass = new[]
            {
                Grass("Fescue",0,new Color(.43f,.57f,.23f)),
                Grass("Rye",1,new Color(.59f,.65f,.32f)),
                Grass("Sedge",2,new Color(.35f,.5f,.21f))
            };
            library.cube = Model("Cube");
            library.sphere = Model("Sphere");
            library.capsule = Model("Capsule");
            EditorUtility.SetDirty(library);
            AssetDatabase.SaveAssets();
            var settings = AddressableAssetSettingsDefaultObject.GetSettings(true);
            var entry = settings.CreateOrMoveEntry(AssetDatabase.AssetPathToGUID(Config),settings.DefaultGroup);
            entry.address = LandscapeLibrary.Key;
            EditorUtility.SetDirty(settings.DefaultGroup);
            AssetDatabase.SaveAssets();
            Debug.Log("Seasonal landscape library ready.");
        }

        private static GameObject Model(string id)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Root+"Prefabs/Models/"+id+".prefab");
            var mat = prefab.GetComponent<Renderer>().sharedMaterial;
            mat.enableInstancing = true;
            EditorUtility.SetDirty(mat);
            return prefab;
        }

        private static T Save<T>(T asset,string path) where T : UnityEngine.Object
        {
            var prior = AssetDatabase.LoadAssetAtPath<T>(path);
            if (prior)
            {
                EditorUtility.CopySerialized(asset,prior);
                EditorUtility.SetDirty(prior);
                UnityEngine.Object.DestroyImmediate(asset);
                return prior;
            }
            AssetDatabase.CreateAsset(asset,path);
            return asset;
        }

        private static Material Lit(string name,Color color)
        {
            var mat = new Material(Shader.Find("HDRP/Lit")){name=name,color=color,enableInstancing=true};
            mat.SetFloat("_Smoothness",.17f);
            mat.SetFloat("_DoubleSidedEnable",1);
            mat.SetFloat("_DoubleSidedNormalMode",1);
            HDMaterial.ValidateMaterial(mat);
            return Save(mat,Materials+name+".mat");
        }

        private static float Seamless(float x,float y,float f)
        {
            float a = Mathf.SmoothStep(0,1,x), b = Mathf.SmoothStep(0,1,y);
            float X = 500+x*f, Y = 500+y*f;
            return Mathf.Lerp(Mathf.Lerp(Mathf.PerlinNoise(X,Y),Mathf.PerlinNoise(X-f,Y),a),
                Mathf.Lerp(Mathf.PerlinNoise(X,Y-f),Mathf.PerlinNoise(X-f,Y-f),a),b);
        }

        private static TerrainLayer Ground(string id,Color tone,int kind)
        {
            int count = Size*Size;
            var albedo = new Color32[count];
            var normal = new Color32[count];
            var mask = new Color32[count];
            var heights = new float[count];
            var rnd = new System.Random(453+kind);
            for (int i=0;i<count;i++)
            {
                float x=(i%Size)/(float)Size,y=(i/Size)/(float)Size;
                float a=Seamless(x,y,5),b=Seamless(x,y,23),c=Seamless(x,y,85);
                float v=.32f*a+.29f*b+.20f*c+.19f*(float)rnd.NextDouble();
                heights[i]=v;
                float shade = 1+(v-.5f)*(kind==2 ? .33f : 1.17f);
                var col=tone*shade;
                col.r += (b-.5f)*.082f;
                col.a=1;
                albedo[i]=col;
            }
            if (kind<2)
            for(int i=0;i<23000;i++)
            {
                int start=rnd.Next(count);
                float a=(float)rnd.NextDouble()*6.2832f;
                int len=rnd.Next(3,kind==1 ? 11 : 16);
                float dx=Mathf.Cos(a),dy=Mathf.Sin(a);
                Color strand=tone*(.52f+(float)rnd.NextDouble());
                if(kind==0) strand.r+=.075f;
                strand.a=1;
                for(int j=0;j<len;j++)
                {
                    int u=(start%Size+Mathf.RoundToInt(j*dx))&(Size-1);
                    int v=(start/Size+Mathf.RoundToInt(j*dy))&(Size-1);
                    int idx=u+Size*v;
                    albedo[idx]=Color.Lerp(albedo[idx],strand,.64f);
                    heights[idx]+=.065f;
                }
            }
            for (int i=0;i<count;i++)
            {
                int x=i%Size, row=i-x;
                float dx=heights[row+(x+1)%Size]-heights[row+(x+Size-1)%Size];
                float dy=heights[(i+Size)%count]-heights[(i+count-Size)%count];
                var n=new Vector3(-dx,-dy,kind==2 ? 1.5f : .67f).normalized*.5f+Vector3.one*.5f;
                normal[i]=new Color(n.x,n.y,n.z,1);
                mask[i]=new Color(0,.56f+heights[i]*.65f,heights[i],.88f-.7f*heights[i]);
            }
            Texture2D Texture(string suffix,Color32[] pixels,bool linear)
            {
                string name=id+suffix;
                var texture=new Texture2D(Size,Size,TextureFormat.RGBA32,true,linear)
                    {name=name,wrapMode=TextureWrapMode.Repeat,anisoLevel=8,filterMode=FilterMode.Trilinear};
                texture.SetPixels32(pixels);
                texture.Apply(true,true);
                return Save(texture,Materials+name+".asset");
            }
            var layer = new TerrainLayer { name=id,diffuseTexture=Texture("Albedo",albedo,false),
                normalMapTexture=Texture("Normal",normal,true),maskMapTexture=Texture("Mask",mask,true),
                tileSize=new Vector2(4.5f,4.5f),metallic=0 };
            return Save(layer,Root+"Materials/TerrainLayers/"+id+".terrainlayer");
        }

        private static GameObject Grass(string name,int kind,Color tint)
        {
            var mat=Lit(name,tint);
            var keywords=mat.shaderKeywords;
            mat.shader=Resources.Load<Shader>("Vegetation");
            mat.shaderKeywords=keywords;
            mat.EnableKeyword("MEADOW_BLADES");
            EditorUtility.SetDirty(mat);
            const int count=21;
            var points=new Vector3[count*5];
            var normals=new Vector3[points.Length];
            var uv=new Vector2[points.Length];
            var tris=new int[count*9];
            var rng=new System.Random(443+kind);
            float R() => (float)rng.NextDouble();
            for(int i=0;i<count;i++)
            {
                int j=i*5;
                var radial = Quaternion.Euler(0,R()*360,0)*Vector3.forward;
                var start = radial*(.32f*Mathf.Sqrt(R()))-Vector3.up*.035f;
                float height = (.18f+.28f*R())*(kind==1 ? 1.45f : kind==2 ? .78f : 1);
                var tilt = radial*height*(.15f+R()*.51f);
                var side = Vector3.Cross(radial,Vector3.up)*(.009f+.011f*R())*(kind==2?1.6f:1);
                var mid = start+tilt*.25f+Vector3.up*height*.6f;
                points[j]=start-side;points[j+1]=start+side;
                points[j+2]=mid-side*.65f;points[j+3]=mid+side*.65f;
                points[j+4]=start+Vector3.up*height+tilt;
                uv[j]=Vector2.zero;uv[j+1]=Vector2.right;
                uv[j+2]=new Vector2(0,.6f);uv[j+3]=new Vector2(1,.6f);uv[j+4]=new Vector2(.5f,1);
                for(int k=0;k<5;k++)normals[j+k]=(radial*.52f+Vector3.up).normalized;
                int t=i*9;
                foreach(int index in new[]{0,2,1,1,2,3,2,4,3})tris[t++]=j+index;
            }
            var mesh=new Mesh {name=name,vertices=points,uv=uv,triangles=tris,normals=normals};
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            var go=new GameObject(name,typeof(MeshFilter),typeof(MeshRenderer));
            try
            {
                go.GetComponent<MeshFilter>().sharedMesh=Save(mesh,Materials+name+".asset");
                var renderer=go.GetComponent<MeshRenderer>();
                renderer.sharedMaterial=mat;
                renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
                return PrefabUtility.SaveAsPrefabAsset(go,Root+"Prefabs/Environment/"+name+".prefab");
            }
            finally { UnityEngine.Object.DestroyImmediate(go); }
        }
    }
}
