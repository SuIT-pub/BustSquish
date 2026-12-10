using System;
using System.Collections.Generic;
using System.Globalization;

namespace BustSquish.Presets
{
    /// <summary>How one character's breasts respond: whether BustSquish acts on them at all and the shape and timing values
    /// (the config's Shape and Timing sections). A breast preset is a named one of these; a character with a preset keeps
    /// its own copy, saved with the scene.</summary>
    public struct BreastShape
    {
        public bool On;
        public float Softness, BulgeShare, SkinMm, MaxDepthMm, ChestDentMm, GiveWay, Grip, PressSpeed, ReleaseSpeed;

        /// <summary>The plugin's defaults (Settings.cs).</summary>
        public static BreastShape Standard => new BreastShape
        {
            On = true, Softness = 0.5f, BulgeShare = 0.5f, SkinMm = 0f, MaxDepthMm = 120f, ChestDentMm = 4f,
            GiveWay = 0.8f, Grip = 0.5f, PressSpeed = 30f, ReleaseSpeed = 8f,
        };

        private const float Fine = 1e-3f, Coarse = 1e-2f;

        /// <summary>Equal up to slider noise: 0.001 for the 0..1 values, 0.01 for millimetres and speeds.</summary>
        public bool SameAs(BreastShape o) =>
            On == o.On && Near(Softness, o.Softness, Fine) && Near(BulgeShare, o.BulgeShare, Fine) && Near(GiveWay, o.GiveWay, Fine)
            && Near(Grip, o.Grip, Fine) && Near(SkinMm, o.SkinMm, Coarse) && Near(MaxDepthMm, o.MaxDepthMm, Coarse)
            && Near(ChestDentMm, o.ChestDentMm, Coarse) && Near(PressSpeed, o.PressSpeed, Coarse) && Near(ReleaseSpeed, o.ReleaseSpeed, Coarse);

        private static bool Near(float a, float b, float tol) => Math.Abs(a - b) < tol;

        public const string KeyOn = "on", KeySoftness = "softness", KeyBulge = "bulge", KeySkin = "skinMm", KeyDepth = "maxDepthMm",
            KeyChest = "chestDentMm", KeyGiveWay = "giveWay", KeyGrip = "grip", KeyPress = "press", KeyRelease = "release";

        public void Write(IDictionary<string, object> d)
        {
            d[KeyOn] = On;
            d[KeySoftness] = Softness; d[KeyBulge] = BulgeShare; d[KeySkin] = SkinMm; d[KeyDepth] = MaxDepthMm;
            d[KeyChest] = ChestDentMm; d[KeyGiveWay] = GiveWay; d[KeyGrip] = Grip; d[KeyPress] = PressSpeed; d[KeyRelease] = ReleaseSpeed;
        }

        /// <summary>Reads the values written by <see cref="Write"/>; a missing one is <see cref="Standard"/>'s.</summary>
        /// <returns>Whether any of them was there.</returns>
        public static bool TryRead(IDictionary<string, object>? d, out BreastShape s)
        {
            s = Standard;
            if (d == null) return false;
            bool any = false;
            if (d.TryGetValue(KeyOn, out var on) && on is bool b) { s.On = b; any = true; }
            any |= Read(d, KeySoftness, ref s.Softness) | Read(d, KeyBulge, ref s.BulgeShare) | Read(d, KeySkin, ref s.SkinMm)
                 | Read(d, KeyDepth, ref s.MaxDepthMm) | Read(d, KeyChest, ref s.ChestDentMm) | Read(d, KeyGiveWay, ref s.GiveWay)
                 | Read(d, KeyGrip, ref s.Grip) | Read(d, KeyPress, ref s.PressSpeed) | Read(d, KeyRelease, ref s.ReleaseSpeed);
            return any;
        }

        /// <summary>A number as saved (float, or double / int after a serializer round trip).</summary>
        private static bool Read(IDictionary<string, object> d, string key, ref float v)
        {
            if (!d.TryGetValue(key, out var o) || o == null) return false;
            switch (o)
            {
                case float f: v = f; return true;
                case double db: v = (float)db; return true;
                case IConvertible c when !(o is string) && !(o is bool): v = c.ToSingle(CultureInfo.InvariantCulture); return true;
                default: return false;
            }
        }
    }
}
