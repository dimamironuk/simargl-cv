using UnityEngine;

namespace Simargl.World
{
    // Fit the layout to the usable area of the canvas. The camera still renders at full size.
    [ExecuteAlways, DisallowMultipleComponent, RequireComponent(typeof(RectTransform))]
    public sealed class LandscapeViewport : MonoBehaviour
    {
        private RectTransform layout;
        private RectTransform parentRect;
        private DrivenRectTransformTracker tracker;
        private Rect lastArea;

        private void OnEnable()
        {
            layout = (RectTransform)transform;
            parentRect = transform.parent as RectTransform;
            tracker.Add(this,layout,DrivenTransformProperties.AnchoredPosition |
                DrivenTransformProperties.SizeDelta | DrivenTransformProperties.Scale);
            lastArea = default;
            Apply();
        }

        private void OnDisable() => tracker.Clear();

        private void LateUpdate() => Apply();

        internal static Rect Fit(Vector2 size, Rect visible)
        {
            float left = Mathf.Clamp01(visible.xMin) * size.x;
            float right = Mathf.Clamp01(visible.xMax) * size.x;
            float top = Mathf.Clamp01(visible.yMin) * size.y;
            float bottom = Mathf.Clamp01(visible.yMax) * size.y;
            return Rect.MinMaxRect(left,top,right,bottom);
        }

        internal void Apply()
        {
            if (!parentRect || Screen.width <= 0 || Screen.height <= 0) return;
            var safe = Screen.safeArea;
            var visible = new Rect(safe.xMin/Screen.width,1f-safe.yMax/Screen.height,
                safe.width/Screen.width,safe.height/Screen.height);
#if UNITY_EDITOR
            visible = ClipToGameView(visible);
#endif
            var area = Fit(parentRect.rect.size,visible);
            if (area.width <= 0 || area.height <= 0) return;
            float scale = Mathf.Min(area.width/1280f,area.height/720f);
            var offset = new Vector2(area.x,-area.y);
            if (lastArea == area && layout.anchoredPosition == offset && layout.sizeDelta == area.size/scale) return;
            lastArea = area;
            layout.anchoredPosition = offset;
            layout.localScale = new Vector3(scale,scale,1);
            layout.sizeDelta = area.size/scale;
        }

#if UNITY_EDITOR
        // Zooming or panning Game View clips its render target without changing Screen.safeArea.
        private static readonly System.Type ViewType = typeof(UnityEditor.EditorWindow).Assembly.GetType("UnityEditor.GameView");
        private const System.Reflection.BindingFlags Flags = System.Reflection.BindingFlags.Instance |
            System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
        private static readonly System.Reflection.PropertyInfo Target = ViewType?.GetProperty("targetInView",Flags);
        private static readonly System.Reflection.PropertyInfo Port = ViewType?.GetProperty("viewInWindow",Flags);
        private UnityEditor.EditorWindow game;
        private double nextCheck;
        private Rect clip = new Rect(0,0,1,1);

        private Rect ClipToGameView(Rect safe)
        {
            if (Target == null || Port == null) return safe;
            if (UnityEditor.EditorApplication.timeSinceStartup >= nextCheck)
            {
                nextCheck = UnityEditor.EditorApplication.timeSinceStartup + .15;
                var focused = UnityEditor.EditorWindow.focusedWindow;
                if (focused && focused.GetType()==ViewType) game = focused;
                if (!game)
                {
                    var views = Resources.FindObjectsOfTypeAll(ViewType);
                    if (views.Length == 0) return safe;
                    game = views[0] as UnityEditor.EditorWindow;
                }
                var target = (Rect)Target.GetValue(game);
                var port = (Rect)Port.GetValue(game);
                if (target.width>0 && target.height>0 && port.width>0 && port.height>0)
                    clip = new Rect(-target.x/target.width,-target.y/target.height,
                        port.width/target.width,port.height/target.height);
            }
            return Rect.MinMaxRect(Mathf.Max(safe.xMin,clip.xMin),Mathf.Max(safe.yMin,clip.yMin),
                Mathf.Min(safe.xMax,clip.xMax),Mathf.Min(safe.yMax,clip.yMax));
        }
#endif
    }
}
