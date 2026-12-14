using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using BustSquish.Core;

namespace BustSquish.Presets
{
    /// <summary>Area (breast, butt, thigh), garment and settings presets: the shipped ones (in code, fixed) and the user's
    /// own (saved as text, one per line: kind TAB name TAB key=value TAB ...; kind is "breast", "butt", "thigh",
    /// "garment" or "settings"). A user preset cannot take a shipped preset's name.</summary>
    public sealed class PresetStore
    {
        private static readonly (string Name, BreastShape Shape)[] ShippedBreast =
        {
            ("Standard", BreastShape.Standard),
            ("Defined", With(s => { s.Softness = 0.085f; s.GiveWay = 0.65f; s.SkinMm = 0.72f; s.ChestDentMm = 0f; return s; })),
            ("Soft", With(s => { s.Softness = 0.8f; s.GiveWay = 0.9f; return s; })),
            ("Off", With(s => { s.On = false; return s; })),
        };
        private static readonly (string Name, BreastShape Shape)[] ShippedButt = { ("Standard", BreastShape.StandardFor(AreaKind.Butt)) };
        private static readonly (string Name, BreastShape Shape)[] ShippedThigh = { ("Standard", BreastShape.StandardFor(AreaKind.Thighs)) };

        private static readonly (string Name, GarmentValues Values)[] ShippedGarment =
        {
            ("Bikini", new GarmentValues { Stiffness = 0f, GapMm = 1.5f, Hold = 0f }),
            ("Bra", GarmentValues.Bra),
            ("Push-up", new GarmentValues { Stiffness = 0.6f, GapMm = 1.5f, Hold = 0.7f }),
            ("Top/shirt", new GarmentValues { Stiffness = 0.1f, GapMm = 2f, Hold = 0f }),
            ("Thick top/jacket", new GarmentValues { Stiffness = 0.3f, GapMm = 4f, Hold = 0f }),
        };

        /// <summary>The shipped settings preset: every config value at its default (it has no values of its own; the
        /// settings window resets the entries).</summary>
        public const string DefaultsName = "Defaults";

        private static BreastShape With(Func<BreastShape, BreastShape> f) => f(BreastShape.Standard);

        private static (string Name, BreastShape Shape)[] Shipped(AreaKind kind) =>
            kind == AreaKind.Butt ? ShippedButt : kind == AreaKind.Thighs ? ShippedThigh : ShippedBreast;

        /// <summary>The file's kind of an area's presets.</summary>
        public static string FileKind(AreaKind kind) => kind == AreaKind.Butt ? "butt" : kind == AreaKind.Thighs ? "thigh" : "breast";

        private readonly SortedDictionary<string, BreastShape>[] _area =
        {
            new SortedDictionary<string, BreastShape>(Order.Instance),
            new SortedDictionary<string, BreastShape>(Order.Instance),
            new SortedDictionary<string, BreastShape>(Order.Instance),
        };
        private readonly SortedDictionary<string, GarmentValues> _garment = new SortedDictionary<string, GarmentValues>(Order.Instance);
        private readonly SortedDictionary<string, Dictionary<string, string>> _settings =
            new SortedDictionary<string, Dictionary<string, string>>(Order.Instance);
        private readonly string[]?[] _areaNames = new string[3][];
        private string[]? _garmentNames, _settingsNames;

        /// <summary>Shipped first (fixed order), then the user's, by name.</summary>
        public IReadOnlyList<string> Names(AreaKind kind) =>
            _areaNames[(int)kind] ??= Shipped(kind).Select(p => p.Name).Concat(_area[(int)kind].Keys).ToArray();
        public IReadOnlyList<string> BreastNames => Names(AreaKind.Breasts);
        public IReadOnlyList<string> GarmentNames => _garmentNames ??= ShippedGarment.Select(p => p.Name).Concat(_garment.Keys).ToArray();
        /// <summary><see cref="DefaultsName"/> first, then the user's settings presets, by name.</summary>
        public IReadOnlyList<string> SettingsNames => _settingsNames ??= new[] { DefaultsName }.Concat(_settings.Keys).ToArray();

        public bool IsShipped(AreaKind kind, string name) => Shipped(kind).Any(p => p.Name == name);
        public bool IsShipped(string name, bool garment) =>
            garment ? ShippedGarment.Any(p => p.Name == name) : IsShipped(AreaKind.Breasts, name);
        public static bool IsShippedSettings(string name) => name == DefaultsName;

        public bool TryArea(AreaKind kind, string? name, out BreastShape s)
        {
            s = BreastShape.StandardFor(kind);
            if (name == null) return false;
            foreach (var p in Shipped(kind)) if (p.Name == name) { s = p.Shape; return true; }
            return _area[(int)kind].TryGetValue(name, out s);
        }

        public bool TryBreast(string? name, out BreastShape s) => TryArea(AreaKind.Breasts, name, out s);

        public bool TryGarment(string? name, out GarmentValues v)
        {
            v = GarmentValues.Bra;
            if (name == null) return false;
            foreach (var p in ShippedGarment) if (p.Name == name) { v = p.Values; return true; }
            return _garment.TryGetValue(name, out v);
        }

        /// <summary>A user settings preset's values: config entry ("Section/Key") to its saved text. False for
        /// <see cref="DefaultsName"/> and unknown names.</summary>
        public bool TrySettings(string? name, out IReadOnlyDictionary<string, string> values)
        {
            values = new Dictionary<string, string>();
            if (name == null || !_settings.TryGetValue(name, out var v)) return false;
            values = v;
            return true;
        }

        /// <summary>Saves (or overwrites) a user preset of an area.</summary>
        /// <returns>False for an empty name or a shipped preset's name.</returns>
        public bool SetArea(AreaKind kind, string name, BreastShape s)
        {
            name = CleanName(name);
            if (name.Length == 0 || IsShipped(kind, name)) return false;
            _area[(int)kind][name] = s; _areaNames[(int)kind] = null;
            return true;
        }

        public bool SetBreast(string name, BreastShape s) => SetArea(AreaKind.Breasts, name, s);

        public bool SetGarment(string name, GarmentValues v)
        {
            name = CleanName(name);
            if (name.Length == 0 || IsShipped(name, true)) return false;
            _garment[name] = v; _garmentNames = null;
            return true;
        }

        /// <summary>Saves (or overwrites) a user settings preset: config entry ("Section/Key") to its text. Keys and
        /// values are cleaned like names (no tabs or line breaks); a key without "/" or with "=" is left out.</summary>
        /// <returns>False for an empty name or <see cref="DefaultsName"/>.</returns>
        public bool SetSettings(string name, IEnumerable<KeyValuePair<string, string>> values)
        {
            name = CleanName(name);
            if (name.Length == 0 || IsShippedSettings(name)) return false;
            var d = new Dictionary<string, string>();
            foreach (var kv in values)
            {
                string k = CleanName(kv.Key);
                if (k.IndexOf('/') <= 0 || k.IndexOf('=') >= 0) continue;
                d[k] = CleanValue(kv.Value);
            }
            _settings[name] = d; _settingsNames = null;
            return true;
        }

        /// <returns>Whether a user preset of that name was removed (shipped ones cannot be).</returns>
        public bool Delete(AreaKind kind, string name)
        {
            bool done = _area[(int)kind].Remove(name);
            if (done) _areaNames[(int)kind] = null;
            return done;
        }

        public bool Delete(string name, bool garment)
        {
            if (!garment) return Delete(AreaKind.Breasts, name);
            bool done = _garment.Remove(name);
            if (done) _garmentNames = null;
            return done;
        }

        public bool DeleteSettings(string name)
        {
            bool done = _settings.Remove(name);
            if (done) _settingsNames = null;
            return done;
        }

        /// <summary>A name fit for the file: tabs and line breaks become spaces, trimmed; "" when nothing is left.</summary>
        public static string CleanName(string? raw) => CleanValue(raw).Trim();

        /// <summary>A value fit for the file: tabs and line breaks become spaces.</summary>
        private static string CleanValue(string? raw)
        {
            if (raw == null) return "";
            var sb = new StringBuilder(raw.Length);
            foreach (char ch in raw) sb.Append(ch == '\t' || ch == '\n' || ch == '\r' ? ' ' : ch);
            return sb.ToString();
        }

        public string Save()
        {
            var c = CultureInfo.InvariantCulture;
            var sb = new StringBuilder("# BustSquish presets: kind (breast, butt, thigh, garment or settings) TAB name TAB key=value ...\n");
            foreach (AreaKind kind in new[] { AreaKind.Breasts, AreaKind.Butt, AreaKind.Thighs })
                foreach (var kv in _area[(int)kind])
                {
                    var s = kv.Value;
                    sb.Append(FileKind(kind)).Append('\t').Append(kv.Key);
                    if (kind == AreaKind.Breasts) Pair(sb, BreastShape.KeyOn, s.On ? "1" : "0");
                    foreach (int i in BreastShape.Fields(kind)) Pair(sb, BreastShape.Key(i), s.Get(i));
                    sb.Append('\n');
                }
            foreach (var kv in _garment)
            {
                sb.Append("garment\t").Append(kv.Key);
                Pair(sb, "stiffness", kv.Value.Stiffness); Pair(sb, "gapMm", kv.Value.GapMm); Pair(sb, "hold", kv.Value.Hold);
                sb.Append('\n');
            }
            foreach (var kv in _settings)
            {
                sb.Append("settings\t").Append(kv.Key);
                foreach (var e in kv.Value.OrderBy(e => e.Key, StringComparer.Ordinal)) Pair(sb, e.Key, e.Value);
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
                AreaKind? area = f[0] == "breast" ? AreaKind.Breasts : f[0] == "butt" ? AreaKind.Butt : f[0] == "thigh" ? AreaKind.Thighs : (AreaKind?)null;
                if (area is AreaKind kind)
                {
                    var s = BreastShape.StandardFor(kind);
                    if (kind == AreaKind.Breasts && values.TryGetValue(BreastShape.KeyOn, out var on)) s.On = on != "0";
                    foreach (int i in BreastShape.Fields(kind))
                    {
                        float v = s.Get(i);
                        Num(values, BreastShape.Key(i), ref v);
                        s.Set(i, v);
                    }
                    r.SetArea(kind, f[1], s);
                }
                else if (f[0] == "garment")
                {
                    var v = GarmentValues.Bra;
                    Num(values, "stiffness", ref v.Stiffness); Num(values, "gapMm", ref v.GapMm); Num(values, "hold", ref v.Hold);
                    r.SetGarment(f[1], v);
                }
                else if (f[0] == "settings") r.SetSettings(f[1], values);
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
