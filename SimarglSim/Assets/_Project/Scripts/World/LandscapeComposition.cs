using UnityEngine;

namespace Simargl.World
{
    internal readonly struct LandscapeComposition
    {
        private readonly LandscapeCompositionSettings rules;
        private readonly Vector2 origin,axes;
        private readonly int seed;
        internal LandscapeComposition(LandscapeCompositionSettings rules,int seed)
        {
            this.rules=rules;
            this.seed=seed;
            origin=new Vector2(seed&1023,(seed>>10)&1023);
            float angle=rules.FieldRotation*Mathf.Deg2Rad;
            axes=new Vector2(Mathf.Cos(angle),Mathf.Sin(angle));
        }

        private float Noise(Vector2 p)=>Mathf.PerlinNoise(origin.x+p.x,origin.y+p.y);

        internal float Density(Vector2 metres)
        {
            if(rules.ForestCoverage<=0)return 0;
            var p=metres/Mathf.Max(5,rules.PatchMetres);
            float shape=Noise(p)*.73f+Noise(p*3.2f)*.2f+Noise(p*10)*.07f;
            float threshold=Mathf.Lerp(.81f,.16f,rules.ForestCoverage);
            return Mathf.SmoothStep(0,1,Mathf.InverseLerp(threshold-.075f,threshold+.1f,shape));
        }

        internal float Ridges(float u,float v)
        {
            var p=new Vector2(u*2.2f+v*.68f,v*1.6f-u*.4f);
            p.x+=.31f*Noise(p*2);
            float shape=1-Mathf.Abs(Noise(p)*2-1);
            float crags=1-Mathf.Abs(Noise(p*3.2f)*2-1);
            return shape*shape*(.69f+.23f*crags+.08f*Noise(p*11));
        }

        internal int Parcel(Vector2 metres,out float margin)
        {
            var size=rules.ParcelMetres;
            float y=(metres.y*axes.x-metres.x*axes.y)/Mathf.Max(8,size.y);
            int row=Mathf.FloorToInt(y);
            float x=(metres.x*axes.x+metres.y*axes.y)/Mathf.Max(8,size.x)+row*.363f;
            int col=Mathf.FloorToInt(x);
            margin=Mathf.Min((.5f-Mathf.Abs(x-col-.5f))*size.x,(.5f-Mathf.Abs(y-row-.5f))*size.y);
            uint key=unchecked((uint)(row*31337+col*1709+seed));
            key^=key>>16; key*=0x7feb352d; key^=key>>15;
            return (int)(key%4);
        }
    }
}
