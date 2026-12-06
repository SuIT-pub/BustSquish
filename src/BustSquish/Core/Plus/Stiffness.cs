namespace BustSquish.Plus
{
    /// <summary>How a garment holds the breast: the stiffer, the shallower the dent and the more the breast gives way as a
    /// whole (a bra keeps its shape and the breast moves in it). 0 behaves as nude.</summary>
    public static class Stiffness
    {
        /// <summary>Give way at full stiffness (below 1: the give-way loop needs a little dent to measure the press).</summary>
        public const float MaxGiveWay = 0.97f;

        public static float GiveWay(float giveWay, float stiffness)
        {
            float s = stiffness < 0f ? 0f : stiffness > 1f ? 1f : stiffness;
            return giveWay >= MaxGiveWay ? giveWay : giveWay + s * (MaxGiveWay - giveWay);
        }

        public static float DentScale(float stiffness) => 1f - (stiffness < 0f ? 0f : stiffness > 1f ? 1f : stiffness);
    }
}
