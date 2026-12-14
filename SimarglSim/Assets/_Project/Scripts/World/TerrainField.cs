using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace Simargl.World
{
    internal static class TerrainField
    {
        [BurstCompile]
        private struct FieldJob : IJobParallelFor
        {
            [ReadOnly] public NativeArray<float> Heights;
            [ReadOnly] public NativeArray<float> Cover;
            [WriteOnly] public NativeArray<Color32> Output;
            public int Width;
            public float Height;
            public void Execute(int i)
            {
                int x=i%Width,y=i/Width;
                float canopy=0,basin=0;
                for(int dz=-2;dz<=2;dz++)
                for(int dx=-2;dx<=2;dx++)
                {
                    int j=math.clamp(x+dx,0,Width-1)+Width*math.clamp(y+dz,0,Width-1);
                    basin+=Heights[j]-Heights[i];
                    canopy=math.max(canopy,Cover[j]*math.max(0,1-(dx*dx+dz*dz)*.16f));
                }
                Output[i]=new Color32((byte)(math.saturate(canopy)*255),(byte)(math.saturate(.5f+basin*.1f*Height)*255),0,255);
            }
        }

        internal static Texture2D Build(TerrainData data)
        {
            int n=data.heightmapResolution;
            float[,] h=data.GetHeights(0,0,n,n);
            float[] linear=new float[n*n];
            System.Buffer.BlockCopy(h,0,linear,0,linear.Length*sizeof(float));
            using(var heights=new NativeArray<float>(linear,Allocator.TempJob))
            using(var cover=new NativeArray<float>(n*n,Allocator.TempJob))
            using(var output=new NativeArray<Color32>(n*n,Allocator.TempJob))
            {
                var cells=cover;
                foreach(var tree in data.treeInstances)
                {
                    int i=Mathf.RoundToInt(tree.position.x*(n-1))+n*Mathf.RoundToInt(tree.position.z*(n-1));
                    cells[i]=Mathf.Max(cover[i],Mathf.Min(1,tree.widthScale));
                }
                new FieldJob{Heights=heights,Cover=cover,Output=output,Width=n,Height=data.size.y}.Schedule(output.Length,64).Complete();
                var map=new Texture2D(n,n,TextureFormat.RGBA32,true,true){name="Canopy and local relief",wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Trilinear};
                map.SetPixelData(output,0);
                map.Apply(true,true);
                return map;
            }
        }
    }
}
