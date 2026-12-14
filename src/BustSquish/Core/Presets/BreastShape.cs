using System;
using System.Collections.Generic;
using System.Globalization;
using BustSquish.Core;

namespace BustSquish.Presets
{
    /// <summary>How one body area of a character responds: the shape and timing values (the config's Breasts, Butt and
    /// Thighs sections) and, for the breasts, whether BustSquish acts on the character at all. Each area uses only some of
    /// the values (see <see cref="Fields"/>). An area preset is a named one of these; a character with a preset keeps its
    /// own copy, saved with the scene.</summary>
    public struct BreastShape
    {
        public bool On;
        public float Softness, BulgeShare, SkinMm, MaxDepthMm, ChestDentMm, GiveWay, Grip, PressSpeed, ReleaseSpeed;

        /// <summary>The plugin's breast defaults (Settings.cs).</summary>
        public static BreastShape Standard => new BreastShape
        {
            On = true, Softness = 0.5f, BulgeShare = 0.5f, SkinMm = 0f, MaxDepthMm = 120f, ChestDentMm = 4f,
            GiveWay = 0.8f, Grip = 0.5f, PressSpeed = 30f, ReleaseSpeed = 8f,
        };

        /// <summary>The plugin's defaults of an area (Settings.cs); the values the area does not use are the breasts'.</summary>
        public static BreastShape StandardFor(AreaKind kind)
        {
            var s = Standard;
            switch (kind)
            {
                case AreaKind.Butt:
                    s.Softness = 0.35f; s.BulgeShare = 0f; s.MaxDepthMm = 80f; s.PressSpeed = 30f; s.ReleaseSpeed = 12f; s.GiveWay = 0.3f;
                    break;
                case AreaKind.Thighs:
                    s.Softness = 1f; s.BulgeShare = 0.1f; s.MaxDepthMm = 35f; s.PressSpeed = 30f; s.ReleaseSpeed = 12f; s.GiveWay = 0f;
                    break;
            }
            return s;
        }

        /// <summary>Number of values (indices for <see cref="Get"/> and <see cref="Set"/>).</summary>
        public const int Count = 9;
        public const int ISoftness = 0, IBulge = 1, ISkin = 2, IDepth = 3, IChest = 4, IGiveWay = 5, IGrip = 6, IPress = 7, IRelease = 8;

        private static readonly int[] BreastFields = { ISoftness, IBulge, ISkin, IDepth, IChest, IGiveWay, IGrip, IPress, IRelease };
        private static readonly int[] ButtFields = { ISoftness, IBulge, IDepth, IPress, IRelease, IGiveWay };
        private static readonly int[] ThighFields = { ISoftness, IBulge, IDepth, IPress, IRelease };

        /// <summary>The values an area uses, in the order of its config section (Settings.cs): the breasts all nine; the
        /// butt softness, bulge, max depth, press, release and give way; the thighs the same without give way (both take
        /// the skin thickness from the breasts' global value).</summary>
        public static int[] Fields(AreaKind kind) => kind == AreaKind.Butt ? ButtFields : kind == AreaKind.Thighs ? ThighFields : BreastFields;

        public float Get(int i) => i switch
        {
            ISoftness => Softness, IBulge => BulgeShare, ISkin => SkinMm, IDepth => MaxDepthMm, IChest => ChestDentMm,
            IGiveWay => GiveWay, IGrip => Grip, IPress => PressSpeed, _ => ReleaseSpeed,
        };

        public void Set(int i, float v)
        {
            switch (i)
            {
                case ISoftness: Softness = v; break; case IBulge: BulgeShare = v; break; case ISkin: SkinMm = v; break;
                case IDepth: MaxDepthMm = v; break; case IChest: ChestDentMm = v; break; case IGiveWay: GiveWay = v; break;
                case IGrip: Grip = v; break; case IPress: PressSpeed = v; break; default: ReleaseSpeed = v; break;
            }
        }

        private const float Fine = 1e-3f, Coarse = 1e-2f;

        /// <summary>Slider noise of value <paramref name="i"/>: 0.001 for the 0..1 values, 0.01 for millimetres and speeds.</summary>
        private static float Tolerance(int i) => i == ISoftness || i == IBulge || i == IGiveWay || i == IGrip ? Fine : Coarse;

        /// <summary>Equal up to slider noise, as breast values (all nine and on/off).</summary>
        public bool SameAs(BreastShape o) => SameAs(o, AreaKind.Breasts);

        /// <summary>Equal up to slider noise in the values <paramref name="kind"/> uses; for the breasts also on/off.</summary>
        public bool SameAs(BreastShape o, AreaKind kind) => (kind != AreaKind.Breasts || On == o.On) && SameValues(o, kind);

        /// <summary>Equal up to slider noise in the values <paramref name="kind"/> uses, on/off aside.</summary>
        public bool SameValues(BreastShape o, AreaKind kind)
        {
            foreach (int i in Fields(kind))
                if (Math.Abs(Get(i) - o.Get(i)) >= Tolerance(i)) return false;
            return true;
        }

        public const string KeyOn = "on", KeySoftness = "softness", KeyBulge = "bulge", KeySkin = "skinMm", KeyDepth = "maxDepthMm",
            KeyChest = "chestDentMm", KeyGiveWay = "giveWay", KeyGrip = "grip", KeyPress = "press", KeyRelease = "release";

        /// <summary>The saved key of value <paramref name="i"/>.</summary>
        public static string Key(int i) => i switch
        {
            ISoftness => KeySoftness, IBulge => KeyBulge, ISkin => KeySkin, IDepth => KeyDepth, IChest => KeyChest,
            IGiveWay => KeyGiveWay, IGrip => KeyGrip, IPress => KeyPress, _ => KeyRelease,
        };

        /// <summary>Writes the breast values (on/off and all nine).</summary>
        public void Write(IDictionary<string, object> d) => Write(d, AreaKind.Breasts, "");

        /// <summary>Writes the values <paramref name="kind"/> uses (and on/off for the breasts), each key prefixed.</summary>
        public void Write(IDictionary<string, object> d, AreaKind kind, string prefix)
        {
            if (kind == AreaKind.Breasts) d[prefix + KeyOn] = On;
            foreach (int i in Fields(kind)) d[prefix + Key(i)] = Get(i);
        }

        /// <summary>Reads breast values written by <see cref="Write(IDictionary{string, object})"/>; a missing one is
        /// <see cref="Standard"/>'s.</summary>
        /// <returns>Whether any of them was there.</returns>
        public static bool TryRead(IDictionary<string, object>? d, out BreastShape s) => TryRead(d, AreaKind.Breasts, "", out s);

        /// <summary>Reads the values of <paramref name="kind"/> written with the same prefix; a missing one is the area's
        /// standard value.</summary>
        /// <returns>Whether any of them was there.</returns>
        public static bool TryRead(IDictionary<string, object>? d, AreaKind kind, string prefix, out BreastShape s)
        {
            s = StandardFor(kind);
            if (d == null) return false;
            bool any = false;
            if (kind == AreaKind.Breasts && d.TryGetValue(prefix + KeyOn, out var on) && on is bool b) { s.On = b; any = true; }
            foreach (int i in Fields(kind))
            {
                float v = s.Get(i);
                if (Read(d, prefix + Key(i), ref v)) { s.Set(i, v); any = true; }
            }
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
