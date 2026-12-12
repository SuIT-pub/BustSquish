namespace BustSquish.Core
{
    /// <summary>A body area BustSquish dents.</summary>
    public enum AreaKind { Breasts, Butt, Thighs }

    /// <summary>A set of body areas (a garment follows these).</summary>
    [System.Flags]
    public enum AreaMask : byte { None = 0, Breasts = 1, Butt = 2, Thighs = 4 }

    public static class Areas
    {
        /// <summary>The areas a garment of a clothing slot follows by default: top and inner top the breasts; bottom,
        /// inner bottom, pantyhose and socks (thigh-highs) the butt and thighs; gloves and shoes none.</summary>
        public static AreaMask DefaultFor(int slot)
        {
            switch (slot)
            {
                case 0: case 2: return AreaMask.Breasts;
                case 1: case 3: case 5: case 6: return AreaMask.Butt | AreaMask.Thighs;
                default: return AreaMask.None;
            }
        }

        public static AreaMask Of(AreaKind kind) => (AreaMask)(1 << (int)kind);
    }
}
