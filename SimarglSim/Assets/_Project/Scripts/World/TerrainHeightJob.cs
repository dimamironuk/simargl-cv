using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace Simargl.World
{
    [BurstCompile(FloatMode = FloatMode.Fast)]
    internal struct TerrainHeightJob : IJobParallelFor
    {
        [WriteOnly] public NativeArray<float> heights;
        public int resolution,octaves;
        public float scale,amplitude;
        public float2 seed;

        public void Execute(int index)
        {
            float2 uv = new float2(index % resolution,index / resolution)/(resolution-1);
            float2 q = uv * scale + seed;
            float2 warp = new float2(noise.cnoise(q),noise.cnoise(q+71.6f));
            q += .23f*warp;
            float sum = 0, weight = .56f;
            float2 f = q;
            for (int octave=0;octave<octaves;octave++)
            {
                sum += noise.cnoise(f)*weight;
                f = f*2.03f + 1.7f;
                weight *= .47f;
            }
            float ridge = 1-math.abs(noise.cnoise(q*1.65f));
            float stream = math.smoothstep(.015f,.15f,math.abs(noise.cnoise(q*1.4f)));
            float edge = math.smoothstep(0,.075f,math.cmin(math.min(uv,1-uv)));
            float h = (sum*.23f + ridge*ridge*.085f + stream*.04f)*amplitude;
            heights[index] = math.clamp(.16f + edge*h,.025f,.94f);
        }
    }
}
