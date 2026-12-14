using System;
using System.Collections.Generic;
using System.Linq;
using Simargl.Flight;
using UnityEngine;

namespace Simargl.World
{
    public enum SolidMotion { StraightGlide, WaveFlapping, CircleSoar, ErraticDart }
    public enum MeadowPrimitive { Cube, Sphere, Capsule, Custom }

    [Serializable]
    public sealed class SpawnableModelEntry
    {
        public bool Enabled = true;
        public MeadowPrimitive Shape;
        [Min(0)] public int ClassId;
        public string LabelName;
        public GameObject Prefab;
        public Vector2 TargetSizeRangeMeters = new Vector2(.8f, 1.5f);
        public Vector2 SpeedRangeMs = new Vector2(18f, 40f);
        public Vector2 AltitudeRangeMeters = new Vector2(20f, 140f);
        public SolidMotion FlightBehavior;
        public FlightArchetype Archetype = FlightArchetype.ReconUav;
        public FlightProfile FlightProfile;
        [Min(.01f)] public float SpawnWeight = 1f;
    }

    [CreateAssetMenu(menuName = "SIMARGL/Primitive catalog")]
    public sealed class SpawnableCatalog : ScriptableObject
    {
        public List<SpawnableModelEntry> Models = new List<SpawnableModelEntry>();

        [NonSerialized] internal int Revision;

        private void OnValidate() => System.Threading.Interlocked.Increment(ref Revision);

        internal SpawnableModelEntry[] Entries() => Models.Where(m => m != null).OrderBy(m => m.ClassId).ToArray();

        internal SpawnableModelEntry[] CheckedEntries()
        {
            var entries = Entries();
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < entries.Length; i++)
            {
                var entry = entries[i];
                if (entry.ClassId != i || !Enum.IsDefined(typeof(MeadowPrimitive), entry.Shape))
                    throw new InvalidOperationException("Перевірте фігури та нумерацію класів від нуля без пропусків.");
                if (entry.Shape == MeadowPrimitive.Custom && !entry.Prefab) throw new InvalidOperationException("Assign a prefab for " + entry.LabelName);
                if (string.IsNullOrWhiteSpace(entry.LabelName) || entry.LabelName.Contains("\n") ||
                    entry.LabelName.Contains("\r") || !names.Add(entry.LabelName))
                    throw new InvalidOperationException("Потрібні унікальні назви класів.");
                if (!(entry.SpawnWeight > 0 && entry.SpawnWeight < float.PositiveInfinity) || !Valid(entry.TargetSizeRangeMeters) ||
                    !Valid(entry.SpeedRangeMs) || !Valid(entry.AltitudeRangeMeters))
                    throw new InvalidOperationException("Перевірте діапазони параметрів фігури " + entry.LabelName);
            }
            if (!entries.Any(m => m.Enabled)) throw new InvalidOperationException("Увімкніть фігуру в каталозі.");
            return entries;
        }

        private static bool Valid(Vector2 v) => v.x > 0 && v.y >= v.x && v.y < float.PositiveInfinity;
    }
}
