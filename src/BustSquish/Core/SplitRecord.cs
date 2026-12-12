namespace BustSquish.Core
{
    /// <summary>What a split mesh was before (<see cref="Subdivision"/>), to take the split back: its vertex count and
    /// triangles. Knows the split mesh again by its vertex count and triangles, also in a copy another plugin made of it.</summary>
    public sealed class SplitRecord
    {
        public readonly int OriginalCount;
        public readonly int[][] OriginalTriangles;
        private readonly int _count;
        private readonly ulong _hash;

        public SplitRecord(int originalCount, int[][] originalTriangles, int splitCount, int[][] splitTriangles)
        {
            OriginalCount = originalCount;
            OriginalTriangles = originalTriangles;
            _count = splitCount;
            _hash = Hash(splitTriangles);
        }

        public bool Matches(int vertexCount, int[][] triangles) => vertexCount == _count && Hash(triangles) == _hash;

        /// <summary>FNV-1a over every submesh's indices, submeshes kept apart.</summary>
        public static ulong Hash(int[][] triangles)
        {
            ulong h = 14695981039346656037UL;
            foreach (var t in triangles)
            {
                h = (h ^ (ulong)t.Length) * 1099511628211UL;
                foreach (int i in t) h = (h ^ (uint)i) * 1099511628211UL;
            }
            return h;
        }
    }
}
