using System.Collections.Generic;
using UnityEngine;

namespace Simargl.Flight
{
    public static class ViewportBounds
    {
        private static readonly int[,] Faces = {{0,1,3,2},{4,6,7,5},{0,4,5,1},{2,3,7,6},{0,2,6,4},{1,5,7,3}};

        public static bool TryGet(Camera camera, GameObject instance, out Rect result)
        {
            result = default;
            float minX = 1, minY = 1, maxX = 0, maxY = 0;
            bool found = false;
            var points = new Vector3[8];
            var polygon = new List<Vector3>(12);
            foreach (var renderer in instance.GetComponentsInChildren<Renderer>())
            {
                if (!renderer.enabled || renderer.forceRenderingOff || (camera.cullingMask & (1 << renderer.gameObject.layer)) == 0) continue;
                var bounds = renderer.localBounds;
                for (int i = 0; i < 8; i++)
                {
                    var p = bounds.center + Vector3.Scale(bounds.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    points[i] = camera.transform.InverseTransformPoint(renderer.localToWorldMatrix.MultiplyPoint3x4(p));
                }
                for (int face = 0; face < 6; face++)
                {
                    polygon.Clear();
                    for (int j = 0; j < 4; j++) polygon.Add(points[Faces[face,j]]);
                    Clip(polygon, 2, camera.nearClipPlane, true);
                    Clip(polygon, 2, camera.farClipPlane, false);
                    for (int i = 0; i < polygon.Count; i++) polygon[i] = camera.WorldToViewportPoint(camera.transform.TransformPoint(polygon[i]));
                    Clip(polygon, 0, 0, true);
                    Clip(polygon, 0, 1, false);
                    Clip(polygon, 1, 0, true);
                    Clip(polygon, 1, 1, false);
                    foreach (var p in polygon)
                    {
                        minX = Mathf.Min(minX, p.x); minY = Mathf.Min(minY, p.y);
                        maxX = Mathf.Max(maxX, p.x); maxY = Mathf.Max(maxY, p.y);
                        found = true;
                    }
                }
            }
            if (!found || maxX <= minX || maxY <= minY) return false;
            result = Rect.MinMaxRect(Mathf.Clamp01(minX), Mathf.Clamp01(minY), Mathf.Clamp01(maxX), Mathf.Clamp01(maxY));
            return true;
        }

        private static void Clip(List<Vector3> polygon, int axis, float edge, bool greater)
        {
            if (polygon.Count == 0) return;
            var output = new List<Vector3>(polygon.Count + 2);
            var a = polygon[polygon.Count - 1];
            bool aInside = greater ? a[axis] >= edge : a[axis] <= edge;
            foreach (var b in polygon)
            {
                bool bInside = greater ? b[axis] >= edge : b[axis] <= edge;
                if (aInside != bInside) output.Add(Vector3.LerpUnclamped(a, b, (edge-a[axis])/(b[axis]-a[axis])));
                if (bInside) output.Add(b);
                a = b;
                aInside = bInside;
            }
            polygon.Clear();
            polygon.AddRange(output);
        }
    }
}
