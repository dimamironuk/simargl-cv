using System;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Simargl.World
{

    internal sealed class ShapeStudio : IDisposable
    {
        internal SpawnableModelEntry Entry { get; private set; }
        private static readonly Color[] Paints =
        {
            new Color(.06f,.43f,.84f), new Color(.96f,.36f,.09f), new Color(.02f,.67f,.55f),
            new Color(.61f,.31f,.87f), new Color(.93f,.18f,.31f), new Color(.97f,.66f,.04f)
        };
        private readonly ShapeMeadow meadow;
        private readonly System.Random random = new System.Random();
        private Texture2D clipSky;
        private readonly Material material;
        private readonly int width, height;
        private readonly float aspect;
        private float tilt, yaw, roll, size;
        internal float Distance => meadow.Distance;
        internal Texture2D Image { get; }
        internal int Shape { get; private set; }
        internal Rect Box { get; private set; }

        internal ShapeStudio(Vector2Int resolution)
        {
            var shader = Resources.Load<Shader>("ShapeStudio");
            if (!shader || !shader.isSupported)
                throw new InvalidOperationException("Недоступний шейдер ShapeStudio.");
            width = resolution.x;
            height = resolution.y;
            aspect = (float)width / height;
            try
            {
                material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
                Image = new Texture2D(width, height, TextureFormat.RGB24, false) { hideFlags = HideFlags.HideAndDontSave };
                meadow = new ShapeMeadow(resolution,random);
            }
            catch { Dispose(); throw; }
        }

        private float Range(float min, float max) => Mathf.Lerp(min, max, (float)random.NextDouble());

        internal void NewWorld() => meadow.Rebuild();
        internal void ChangeWeather() => meadow.ChangeWeather();

        internal void NewPose(SpawnableModelEntry entry)
        {
            Entry = entry;
            Shape = entry.Shape == MeadowPrimitive.Capsule ? 3 : (int)entry.Shape;
            tilt = Range(-20,25);
            yaw = Range(0,360);
            roll = Range(-35,35);
            size = entry.Shape==MeadowPrimitive.Custom ? Range(entry.TargetSizeRangeMeters.x,entry.TargetSizeRangeMeters.y) : Mathf.Clamp(Range(entry.TargetSizeRangeMeters.x,entry.TargetSizeRangeMeters.y),.25f,3f) / (Shape==0 ? .98f : Shape==1 ? 1.2f : 1.51f);
            meadow.Place(entry);
            if(entry.Shape==MeadowPrimitive.Custom)return;
            material.SetInt("_Shape",Shape);
            var paint = Paints[(int)entry.Shape];
            if (meadow.Solid.TryGetComponent<Renderer>(out var renderer) && renderer.sharedMaterial)
                paint = renderer.sharedMaterial.color;
            material.SetVector("_Paint",paint);
        }

        private float Radius(Vector3 axis)
        {
            float a = Mathf.Abs(axis.y);
            float r = Mathf.Sqrt(axis.x*axis.x + axis.z*axis.z);
            switch (Shape)
            {
                case 0: return .415f * (Mathf.Abs(axis.x) + a + Mathf.Abs(axis.z)) + .075f;
                case 1: return .60f;
                case 2: return .46f*r + .49f*a + .06f;
                case 3: return .365f*a + .39f;
                default: return .49f*r + .20f;
            }
        }


        private float Edge(Vector3 axis, Vector3 center, Quaternion inverse)
        {
            float slope = Vector3.Dot(axis,center)/center.z;
            float lo = slope, hi = slope + 1.2f/(center.z-1);
            for (int i=0;i<16;i++)
            {
                float mid = .5f*(lo+hi);
                var n = inverse*(axis - Vector3.forward*mid);
                if ((mid-slope)*center.z < Radius(n.normalized)*n.magnitude) lo=mid;
                else hi=mid;
            }
            return hi;
        }

        internal void Render(float phase, float duration)
        {
            float wave = Mathf.Sin(phase * (2*Mathf.PI));
            var rotation = Quaternion.AngleAxis(Mathf.Clamp(roll + 18*wave,-35,35),Vector3.forward)
                * Quaternion.Euler(Mathf.Clamp(tilt + 12*wave,-20,25), yaw + 360*phase, 0);
            var center = meadow.Move(phase,duration,rotation,size);
            if(Entry.Shape==MeadowPrimitive.Custom)
            {
                if(!meadow.RenderModel(out var bounds))throw new InvalidOperationException("Model outside capture frame.");
                Box=bounds;var saved=RenderTexture.active;
                try{RenderTexture.active=meadow.Background;Image.ReadPixels(new Rect(0,0,width,height),0,0,false);Image.Apply(false);}
                finally{RenderTexture.active=saved;}
                return;
            }
            var inverse = Quaternion.Inverse(meadow.Solid.rotation)*meadow.ViewRotation;
            float span = meadow.VerticalSpan;
            Box = Rect.MinMaxRect(
                .5f-Edge(Vector3.left,center,inverse)/(span*aspect),
                .5f-Edge(Vector3.up,center,inverse)/span,
                .5f+Edge(Vector3.right,center,inverse)/(span*aspect),
                .5f+Edge(Vector3.down,center,inverse)/span);
            if (Box.xMin<0 || Box.yMin<0 || Box.xMax>1 || Box.yMax>1)
                throw new InvalidOperationException("Фігура виходить за межі кадру.");
            material.SetMatrix("_ToLocal", Matrix4x4.Rotate(inverse));
            material.SetVector("_Center",center);
            material.SetVector("_Perspective",new Vector4(span*aspect,span,1f/width,1f/height));
            var sun = RenderSettings.sun;
            Vector3 light = sun ? Quaternion.Inverse(meadow.ViewRotation)*(-sun.transform.forward) : new Vector3(-.65f,.86f,-.58f);
            material.SetVector("_Sun",light);

            var previous = RenderTexture.active;
            bool srgb = GL.sRGBWrite;
            try
            {
                var target = meadow.Background;
                if (duration>0)
                {
                    if (!clipSky)
                    {
                        clipSky = new Texture2D(width,height,target.graphicsFormat,UnityEngine.Experimental.Rendering.TextureCreationFlags.None)
                            { hideFlags=HideFlags.HideAndDontSave };
                        clipSky.Apply(false,true);
                    }
                    if (phase==0) Graphics.CopyTexture(target,clipSky);
                    else Graphics.CopyTexture(clipSky,target);
                }
                GL.sRGBWrite = target.sRGB;
                Graphics.Blit(Texture2D.blackTexture,target,material,0);
                RenderTexture.active = target;
                Image.ReadPixels(new Rect(0,0,width,height),0,0,false);
                Image.Apply(false);
            }
            finally
            {
                RenderTexture.active = previous;
                GL.sRGBWrite = srgb;
            }
        }

        internal static void MarkBox(byte[] pixels, int width, int height, Rect Box)
        {
            int left = Mathf.FloorToInt(Box.xMin*width)-3;
            int right = Mathf.CeilToInt(Box.xMax*width)+3;
            int bottom = Mathf.FloorToInt((1-Box.yMax)*height)-3;
            int top = Mathf.CeilToInt((1-Box.yMin)*height)+3;
            var ink = new Color32(6,29,46,255);
            var gold = new Color32(255,202,55,255);
            Color32 color = ink;
            for (int edge=0;edge<3;edge++)
            {
                color = edge == 0 ? ink : gold;
                for (int i=left;i<right;i++) { Mark(i,bottom+edge); Mark(i,top-edge-1); }
                for (int j=bottom;j<top;j++) { Mark(left+edge,j); Mark(right-edge-1,j); }
            }


            void Mark(int px, int py)
            {
                if ((uint)px >= width || (uint)py >= height) return;
                int index = (py*width + px)*3;
                pixels[index] = color.r;
                pixels[index+1] = color.g;
                pixels[index+2] = color.b;
            }
        }

        public void Dispose()
        {
            meadow?.Dispose();
            if (clipSky) Object.Destroy(clipSky);
            if (Image) Object.Destroy(Image);
            if (material) Object.Destroy(material);
        }
    }
}
