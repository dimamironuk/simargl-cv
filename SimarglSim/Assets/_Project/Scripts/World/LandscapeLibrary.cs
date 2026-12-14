using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace Simargl.World
{
    public sealed class LandscapeLibrary : ScriptableObject
    {
        public const string Key = "SIMARGL/SeasonalLandscape";
        public TerrainLayer[] layers;
        public GameObject[] grass;
        public DiffusionProfileSettings foliage;
        public Material hills;
        public Color[] seasons;
        public GameObject cube, sphere, capsule;
    }
}
