using UnityEngine;
using UnityEngine.UI;

namespace Simargl.World
{
    public sealed class LandscapeGlass : Image
    {
        [SerializeField] private Image outline;

        internal void Style(Color border, float corner, bool highlighted = false)
        {
            sprite = LandscapeHud.LoadIcon("Panel");
            type = Type.Sliced;
            if (!outline)
            {
                var go = new GameObject("Border",typeof(RectTransform),typeof(Image));
                outline = go.GetComponent<Image>();
                var frame = outline.rectTransform;
                frame.SetParent(transform,false);
                frame.SetAsFirstSibling();
                frame.anchorMin = Vector2.zero;
                frame.anchorMax = Vector2.one;
                frame.offsetMin = frame.offsetMax = Vector2.zero;
                outline.raycastTarget = false;
                outline.sprite = LandscapeHud.LoadIcon("Frame");
                outline.type = Type.Sliced;
            }
            outline.color = border;
            outline.pixelsPerUnitMultiplier = highlighted ? .79f : 1f;
        }
    }
}
