using UnityEngine;
using UnityEngine.UI;

namespace Simargl.World
{
    // A rounded UI panel with a fine edge and vertical tint, using the UI atlas.
    public sealed class LandscapeGlass : Image
    {
        [SerializeField] private Color edge;
        [SerializeField] private float radius;

        internal void Style(Color border, float corner)
        {
            edge = border;
            radius = corner;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Rect rect = rectTransform.rect;
            float r = Mathf.Min(radius, Mathf.Min(rect.width,rect.height) * .5f);
            if (r < 1) { base.OnPopulateMesh(mesh); return; }
            const int steps = 6;
            const int count = 4 * (steps + 1);
            mesh.AddVert(rect.center,color,Vector2.zero);
            for (int corner = 0; corner < 4; corner++)
            {
                float x = corner == 0 || corner == 3 ? rect.xMax-r : rect.xMin+r;
                float y = corner < 2 ? rect.yMax-r : rect.yMin+r;
                var centre = new Vector2(x,y);
                Color fill = color;
                if (corner < 2) fill += new Color(.046f,.061f,.072f,0);
                for (int i=0; i<=steps; i++)
                {
                    float angle = (corner + i/(float)steps) * Mathf.PI * .5f;
                    var normal = new Vector2(Mathf.Cos(angle),Mathf.Sin(angle));
                    var inner = centre + normal * (r-1);
                    mesh.AddVert(inner,fill,Vector2.zero);
                    mesh.AddVert(inner,edge,Vector2.zero);
                    mesh.AddVert(centre+normal*r,edge,Vector2.zero);
                }
            }
            for (int i=0; i<count; i++)
            {
                int a = 1+i*3;
                int b = 1+((i+1)%count)*3;
                mesh.AddTriangle(0,b,a);
                mesh.AddTriangle(a+1,b+1,a+2);
                mesh.AddTriangle(a+2,b+1,b+2);
            }
        }
    }
}
