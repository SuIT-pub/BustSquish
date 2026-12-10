using System;

namespace BustSquish.Presets
{
    /// <summary>The values a garment preset sets on a garment (see <see cref="Clothing.GarmentSetting"/>).</summary>
    public struct GarmentValues
    {
        public float Stiffness, GapMm, Hold;

        /// <summary>The bra values, also the fallback for a missing value in the presets file.</summary>
        public static GarmentValues Bra => new GarmentValues { Stiffness = 0.6f, GapMm = 1.5f, Hold = 0f };

        /// <summary>Equal up to slider noise: 0.001 for stiffness and hold, 0.01 mm for the gap.</summary>
        public bool SameAs(GarmentValues o) =>
            Math.Abs(Stiffness - o.Stiffness) < 1e-3f && Math.Abs(Hold - o.Hold) < 1e-3f && Math.Abs(GapMm - o.GapMm) < 1e-2f;
    }
}
