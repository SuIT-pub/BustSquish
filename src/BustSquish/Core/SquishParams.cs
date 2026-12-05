namespace BustSquish.Core
{
    /// <summary>Solver settings. Lengths are world units (HS2 ≈ 10 units per metre).</summary>
    public sealed class SquishParams
    {
        /// <summary>Gap kept between skin and collider surface.</summary>
        public float Skin = 0.02f;
        /// <summary>Deepest a contact may push a vertex.</summary>
        public float MaxDepth = 0.6f;
        /// <summary>0..1: how far the dent spreads around the contact (falloff radius 0.1 .. 0.8 units).</summary>
        public float Softness = 0.5f;
        /// <summary>0..1: share of the pushed-in volume that bulges out around the contact (0 = compresses only).</summary>
        public float BulgeShare = 0.5f;
        public float PressSpeed = 30f;
        public float ReleaseSpeed = 8f;

        public float FalloffRadius => 0.1f + 0.7f * (Softness < 0f ? 0f : Softness > 1f ? 1f : Softness);

        /// <summary>How far the skin around a contact follows it (screening length of the spread, world units): 6 mm at
        /// Softness 0, 27 mm at 0.5, 48 mm at 1. A fingertip 10 mm deep pulls the skin 20 mm away a few mm down.</summary>
        public float SpreadLength => 0.06f + 0.42f * (Softness < 0f ? 0f : Softness > 1f ? 1f : Softness);
    }
}
