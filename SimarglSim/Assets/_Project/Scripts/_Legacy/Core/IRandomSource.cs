namespace Simargl.Dataset
{
    public interface IRandomSource
    {
        float Range(float min, float max);
        int Range(int minInclusive, int maxExclusive);
        bool Chance(float probability);
    }
}
