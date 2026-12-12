namespace BustSquish.Core
{
    /// <summary>Which garment vertices belong to an area: weight on the area's bones (at least a minimum, so a trace of
    /// weight elsewhere on the body does not pull a vertex in), and none on a skirt bone (cf_J_sk_*: the game swings
    /// those, they are left alone).</summary>
    public static class PartPick
    {
        public static bool Picks(int[] boneIdx, float[] boneW, int v, bool[] counts, bool[] skirt, float minWeight)
        {
            float on = 0f;
            for (int k = 0; k < 4; k++)
            {
                float w = boneW[v * 4 + k];
                if (w <= 0f) continue;
                int b = boneIdx[v * 4 + k];
                if (skirt[b]) return false;
                if (counts[b]) on += w;
            }
            return on > 0f && on >= minWeight;
        }
    }
}
