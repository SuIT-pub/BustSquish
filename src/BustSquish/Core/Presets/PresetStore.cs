using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace BustSquish.Presets
{
    /// <summary>Breast and garment presets: the shipped ones (in code, fixed) and the user's own (saved as text, one per
    /// line: kind TAB name TAB key=value TAB ...; kind is "breast" or "garment"). A user preset cannot take a shipped
    /// preset's name.</summary>
    public sealed class PresetStore
    {
        private static readonly (string Name, BreastShape Shape)[] ShippedBreast =
        {
            ("Standard", BreastShape.Standard),
            ("Defined", With(s => { s.Softness = 0.085f; s.GiveWay = 0.65f; s.SkinMm = 0.72f; s.ChestDentMm = 0f; return s; })),
            ("Soft", With(s => { s.Softness = 0.8f; s.GiveWay = 0.9f; return s; })),
            ("Off", With(s => { s.On = false; return s; })),
        };

        private static readonly (string Name, GarmentValues Values)[] ShippedGarment =
        {
            ("Bikini", new GarmentValues { Stiffness = 0f, GapMm = 1.5f, Hold = 0f }),
            ("Bra", GarmentValues.Bra),
            ("Push-up", new GarmentValues { Stiffness = 0.6f, GapMm = 1.5f, Hold = 0.7f }),
            ("Top/shirt", new GarmentValues { Stiffness = 0.1f, GapMm = 2f, Hold = 0f }),
            ("Thick top/jacket", new GarmentValues { Stiffness = 0.3f, GapMm = 4f, Hold = 0f }),
        };

        private static BreastShape With(Func<BreastShape, BreastShape> f) => f(BreastShape.Standard);

        private readonly SortedDictionary<string, BreastShape> _breast = new SortedDictionary<string, BreastShape>(Order.Instance);
        private readonly SortedDictionary<string, GarmentValues> _garment = new SortedDictionary<string, GarmentValues>(Order.Instance);
        private string[]? _breastNames, _garmentNames;

        /// <summary>Shipped first (fixed order), then the user's, by name.</summary>
        public IReadOnlyList<string> BreastNames => _breastNames ??= ShippedBreast.Select(p => p.Name).Concat(_breast.Keys).ToArray();
        public IReadOnlyList<string> GarmentNames => _garmentNames ??= ShippedGarment.Select(p => p.Name).Concat(_garment.Keys).ToArray();

        public bool IsShipped(string name, bool garment) =>
            garment ? ShippedGarment.Any(p => p.Name == name) : ShippedBreast.Any(p => p.Name == name);

        public bool TryBreast(string? name, out BreastShape s)
        {
            s = BreastShape.Standard;
            if (name == null) return false;
            foreach (var p in ShippedBreast) if (p.Name == name) { s = p.Shape; return true; }
            return _breast.TryGetValue(name, out s);
        }

        public bool TryGarment(string? name, out GarmentValues v)
        {
            v = GarmentValues.Bra;
            if (name == null) return false;
            foreach (var p in ShippedGarment) if (p.Name == name) { v = p.Values; return true; }
            return _garment.TryGetValue(name, out v);
        }

        /// <summary>Saves (or overwrites) a user preset.</summary>
        /// <returns>False for an empty name or a shipped preset's name.</returns>
        public bool SetBreast(string name, BreastShape s)
        {
            name = CleanName(name);
            if (name.Length == 0 || IsShipped(name, false)) return false;
            _breast[name] = s; _breastNames = null;
            return true;
        }

        public bool SetGarment(string name, GarmentValues v)
        {
            name = CleanName(name);
            if (name.Length == 0 || IsShipped(name, true)) return false;
            _garment[name] = v; _garmentNames = null;
            return true;
        }

        /// <returns>Whether a user preset of that name was removed (shipped ones cannot be).</returns>
        public bool Delete(string name, bool garment)
        {
            bool done = garment ? _garment.Remove(name) : _breast.Remove(name);
            if (done) { _breastNames = null; _garmentNames = null; }
            return done;
        }

        /// <summary>A name fit for the file: tabs and line breaks become spaces, trimmed; "" when nothing is left.</summary>
        public static string CleanName(string? raw)
        {
            if (raw == null) return "";
            var sb = new StringBuilder(raw.Length);
            foreach (char ch in raw) sb.Append(ch == '\t' || ch == '\n' || ch == '\r' ? ' ' : ch);
            return sb.ToString().Trim();
        }

        public string Save()
        {
            var c = CultureInfo.InvariantCulture;
            var sb = new StringBuilder("# BustSquish presets: kind (breast or garment) TAB name TAB key=value ...\n");
            foreach (var kv in _breast)
            {
                var s = kv.Value;
                sb.Append("breast\t").Append(kv.Key);
                Pair(sb, BreastShape.KeyOn, s.On ? "1" : "0");
                Pair(sb, BreastShape.KeySoftness, s.Softness); Pair(sb, BreastShape.KeyBulge, s.BulgeShare);
                Pair(sb, BreastShape.KeySkin, s.SkinMm); Pair(sb, BreastShape.KeyDepth, s.MaxDepthMm);
                Pair(sb, BreastShape.KeyChest, s.ChestDentMm); Pair(sb, BreastShape.KeyGiveWay, s.GiveWay);
                Pair(sb, BreastShape.KeyGrip, s.Grip); Pair(sb, BreastShape.KeyPress, s.PressSpeed);
                Pair(sb, BreastShape.KeyRelease, s.ReleaseSpeed);
                sb.Append('\n');
            }
            foreach (var kv in _garment)
            {
                sb.Append("garment\t").Append(kv.Key);
                Pair(sb, "stiffness", kv.Value.Stiffness); Pair(sb, "gapMm", kv.Value.GapMm); Pair(sb, "hold", kv.Value.Hold);
                sb.Append('\n');
            }
            return sb.ToString();

            void Pair(StringBuilder b, string key, object v) =>
                b.Append('\t').Append(key).Append('=').Append(v is float f ? f.ToString("R", c) : v.ToString());
        }

        public static PresetStore Load(string text)
        {
            var r = new PresetStore();
            foreach (var raw in text.Split('\n'))
            {
                var line = raw.TrimEnd('\r');
                if (line.Length == 0 || line[0] == '#') continue;
                var f = line.Split('\t');
                if (f.Length < 2) continue;
                var values = new Dictionary<string, string>();
                for (int i = 2; i < f.Length; i++)
                {
                    int eq = f[i].IndexOf('=');
                    if (eq > 0) values[f[i].Substring(0, eq)] = f[i].Substring(eq + 1);
                }
                if (f[0] == "breast")
                {
                    var s = BreastShape.Standard;
                    if (values.TryGetValue(BreastShape.KeyOn, out var on)) s.On = on != "0";
                    Num(values, BreastShape.KeySoftness, ref s.Softness); Num(values, BreastShape.KeyBulge, ref s.BulgeShare);
                    Num(values, BreastShape.KeySkin, ref s.SkinMm); Num(values, BreastShape.KeyDepth, ref s.MaxDepthMm);
                    Num(values, BreastShape.KeyChest, ref s.ChestDentMm); Num(values, BreastShape.KeyGiveWay, ref s.GiveWay);
                    Num(values, BreastShape.KeyGrip, ref s.Grip); Num(values, BreastShape.KeyPress, ref s.PressSpeed);
                    Num(values, BreastShape.KeyRelease, ref s.ReleaseSpeed);
                    r.SetBreast(f[1], s);
                }
                else if (f[0] == "garment")
                {
                    var v = GarmentValues.Bra;
                    Num(values, "stiffness", ref v.Stiffness); Num(values, "gapMm", ref v.GapMm); Num(values, "hold", ref v.Hold);
                    r.SetGarment(f[1], v);
                }
            }
            return r;
        }

        private static void Num(Dictionary<string, string> values, string key, ref float v)
        {
            if (values.TryGetValue(key, out var t) && float.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out float x)) v = x;
        }

        /// <summary>Case-insensitive for the list order, then ordinal so names differing only in case stay apart.</summary>
        private sealed class Order : IComparer<string>
        {
            public static readonly Order Instance = new Order();
            public int Compare(string? a, string? b)
            {
                int c = string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
                return c != 0 ? c : string.CompareOrdinal(a, b);
            }
        }
    }
}
