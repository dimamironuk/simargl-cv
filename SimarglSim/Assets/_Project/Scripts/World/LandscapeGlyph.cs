using UnityEngine;
using UnityEngine.UI;

namespace Simargl.World
{
    // Icons use the Canvas atlas and scale with the surrounding text.
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class LandscapeGlyph : MaskableGraphic
    {
        [SerializeField] internal int Symbol;
        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            var r = rectTransform.rect;
            void Stroke(params float[] p)
            {
                for (int i = 0; i+3 < p.Length; i+=2)
                {
                    Vector2 Point(int j) => new Vector2(r.x + p[j]*r.width/32, r.yMax-p[j+1]*r.height/32);
                    var a = Point(i);
                    var b = Point(i+2);
                    var t = (b-a).normalized*.72f;
                    var n = new Vector2(-t.y,t.x);
                    int v = vh.currentVertCount;
                    vh.AddVert(a-n-t,color,Vector2.zero);
                    vh.AddVert(a+n-t,color,Vector2.zero);
                    vh.AddVert(b+n+t,color,Vector2.zero);
                    vh.AddVert(b-n+t,color,Vector2.zero);
                    vh.AddTriangle(v,v+1,v+2);
                    vh.AddTriangle(v,v+2,v+3);
                }
            }
            switch (Symbol)
            {
                case 0:
                    Stroke(12,19,5,15,1,5,14,13,16,20,18,13,31,5,27,15,20,19);
                    Stroke(4,11,10,15); Stroke(28,11,22,15);
                    Stroke(13,10,16,7,19,10); Stroke(12,22,16,27,20,22); break;
                case 1:
                    Stroke(2,11,16,4,30,11,16,18,2,11,2,22);
                    Stroke(7,14,7,23,16,27,25,23,25,14); break;
                case 2:
                    Stroke(2,16,8,9,16,6,24,9,30,16,24,23,16,26,8,23,2,16);
                    Stroke(11,16,13,12,19,12,21,16,19,20,13,20,11,16); break;
                case 3:
                    Stroke(2,6,12,6,16,10,28,10,28,13,2,13,2,6,2,26,30,26,30,13,27,13); break;
                case 4:
                    Stroke(2,27,2,12,16,4,30,12,30,27,2,27);
                    Stroke(8,27,8,15,24,15,24,27); Stroke(8,21,24,21); break;
                case 5:
                    Stroke(1,26,11,10,17,19,22,13,31,26,1,26);
                    Stroke(8,15,11,17,14,15); Stroke(18,7,20,4,24,4,26,7,24,10,20,10,18,7); break;
                case 6:
                    for (int i=0;i<3;i++)
                    {
                        int y=6+i*10, x=i==1?10:21;
                        Stroke(2,y,x-3,y,x-3,y-3,x+3,y-3,x+3,y+3,x-3,y+3,x-3,y);
                        Stroke(x+3,y,30,y);
                    }
                    break;
                case 7:
                    Stroke(20,9,20,4,3,4,3,28,20,28,20,23);
                    Stroke(12,16,30,16); Stroke(24,10,30,16,24,22); break;
                case 9:
                    Stroke(2,9,16,2,30,9,16,16,2,9);
                    Stroke(8,12,2,16,16,23,30,16,24,12);
                    Stroke(8,19,2,23,16,30,30,23,24,19); break;
                case 10:
                    Stroke(2,5,30,5,30,27,2,27,2,5);
                    Stroke(2,23,10,15,15,20,22,12,30,20);
                    Stroke(9,9,11,11,9,13,7,11,9,9); break;
                case 11:
                    Stroke(2,7,21,7,21,25,2,25,2,7);
                    Stroke(21,13,30,8,30,24,21,19); break;
                case 12:
                    Stroke(7,3,28,16,7,29,7,3); break;
                case 13:
                    Stroke(3,8,29,8); Stroke(11,8,11,4,21,4,21,8);
                    Stroke(7,8,9,29,23,29,25,8);
                    Stroke(13,13,13,24); Stroke(19,13,19,24); break;
                default: Stroke(10,4,22,16,10,28); break;
            }
        }
    }
}
