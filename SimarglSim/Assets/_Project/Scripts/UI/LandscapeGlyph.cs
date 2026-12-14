using UnityEngine;
using UnityEngine.UI;

namespace Simargl.World
{
    [ExecuteAlways, RequireComponent(typeof(CanvasRenderer))]
    public sealed class LandscapeGlyph : Image
    {
        [SerializeField] internal int Symbol;

        private static readonly string[] Icons =
        {
            "Emblem", "Training", "Aircraft", "Folder", "Hangar", "Terrain", "Settings",
            "Exit", "Chevron", "Layers", "Camera", "Video", "Play", "Trash"
        };

        protected override void OnEnable()
        {
            base.OnEnable();
            RefreshSprite();
        }

        public void RefreshSprite()
        {
            string name = Symbol >= 0 && Symbol < Icons.Length ? Icons[Symbol] : "Chevron";
            if (Symbol == 1 && transform.parent && transform.parent.name == "Resources") name = "Model";
            if (Symbol == 9 && transform.parent && transform.parent.name == "StorageAnalytics") name = "Analytics";
            overrideSprite = LandscapeHud.LoadIcon(name);
            SetAllDirty();
        }
    }
}
