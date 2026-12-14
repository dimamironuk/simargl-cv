using System.Collections.Generic;
using UnityEngine;

namespace Simargl.World
{
    public sealed class BiomeDefaults : ScriptableObject
    {
        public const string ResourceKey = "SIMARGL/BiomeDefaults";
        public List<BiomeProfile> Profiles = new List<BiomeProfile>();
    }
}
