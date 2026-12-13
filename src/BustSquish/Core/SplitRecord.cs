namespace BustSquish.Core
{
    /// <summary>What a split mesh was before (<see cref="Subdivision"/>), to take the split back: its vertex count and
    /// triangles. Knows the split mesh again by its vertex count and triangles, also in a copy another plugin made of it.</summary>
    public sealed class SplitRecord
    {
        public readonly int OriginalCount;
        public readonly int[][] OriginalTriangles;
        /// <summary>Per added vertex v (from <see cref="OriginalCount"/> on): the two ends of the edge it splits, at
        /// [2*(v-OriginalCount)] and [+1]; both lie before v (rounds are recorded in creation order).</summary>
        public readonly int[] Parents;
        /// <summary>The original triangles of all submeshes in submesh order, flattened (as BodyMesh.Triangles).</summary>
        public readonly int[] FlatOriginalTriangles;
        private readonly int _count;
        private readonly ulong _hash;

        public SplitRecord(int originalCount, int[][] originalTriangles, int splitCount, int[][] splitTriangles, int[]? parents = null)
        {
            OriginalCount = originalCount;
            OriginalTriangles = originalTriangles;
            Parents = parents ?? new int[0];
            int len = 0; foreach (var t in originalTriangles) len += t.Length;
            FlatOriginalTriangles = new int[len];
            int o = 0; foreach (var t in originalTriangles) { System.Array.Copy(t, 0, FlatOriginalTriangles, o, t.Length); o += t.Length; }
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
