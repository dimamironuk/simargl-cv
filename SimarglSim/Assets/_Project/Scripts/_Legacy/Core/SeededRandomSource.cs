using System;

namespace Simargl.Dataset
{
    public sealed class SeededRandomSource : IRandomSource
    {
        private readonly Random _random;

        public SeededRandomSource(int seed)
        {
            _random = new Random(seed);
        }

        public float Range(float min, float max) => min + (float)_random.NextDouble() * (max - min);

        public int Range(int minInclusive, int maxExclusive) => _random.Next(minInclusive, maxExclusive);

        public bool Chance(float probability) => _random.NextDouble() < probability;
    }
}
