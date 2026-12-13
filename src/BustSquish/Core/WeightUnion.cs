using System.Collections.Generic;

namespace BustSquish.Core
{
    /// <summary>How many bones a vertex on the edge between two skinned vertices would need. A GPU vertex carries four;
    /// a midpoint whose ends hang on more loses weight and is drawn off the surface when the bones move apart.</summary>
    public static class WeightUnion
    {
        public const int MaxBones = 4;

        public static int Count(int[] boneA, float[] weightA, int[] boneB, float[] weightB)
        {
            var u = new HashSet<int>();
            for (int i = 0; i < boneA.Length; i++) if (weightA[i] > 0f) u.Add(boneA[i]);
            for (int i = 0; i < boneB.Length; i++) if (weightB[i] > 0f) u.Add(boneB[i]);
            return u.Count;
        }

        public static bool Fits(int count) => count <= MaxBones;

    }
}
