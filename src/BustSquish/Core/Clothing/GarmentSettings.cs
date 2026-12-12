using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace BustSquish.Clothing
{
    /// <summary>How one garment behaves over the breasts. Set by the user in the window, kept per garment.</summary>
    public struct GarmentSetting
    {
        /// <summary>0..1: how much it holds the breast (see <see cref="Clothing.Stiffness"/>).</summary>
        public float Stiffness;
        /// <summary>How far above the skin a hand rests on it (mm).</summary>
        public float GapMm;
        /// <summary>0..1: how firmly it keeps the breast in place (a push-up top): 0 = the breast gives way as usual,
        /// 1 = it stays put and only dents.</summary>
        public float Hold;
        /// <summary>Leave this garment alone.</summary>
        public bool Ignore;
        /// <summary>Display name (the game's list name).</summary>
        public string Name;
        /// <summary>The garment preset these values came from ("" or null: none); the values may have been moved since.</summary>
        public string Preset;
        /// <summary>Areas this garment follows beyond its slot's default (a swimsuit in the top slot: the butt too).</summary>
        public Core.AreaMask AddAreas;
    }

    /// <summary>Every garment's setting, keyed by clothing slot and the garment's key, global (not per scene). The key
    /// of a mod garment is its mod's GUID and its id in the mod ("guid/id"): the number the game gives it changes as mods
    /// come and go. A game garment's key is its id. Garments without an entry use the slot default. Stored as text, one
    /// garment per line: slot TAB key TAB stiffness TAB gap mm TAB ignore (0/1) TAB name TAB hold (missing in older
    /// files: 0) TAB preset name (missing in older files: none) TAB added areas (<see cref="Core.AreaMask"/> as a number;
    /// missing in older files: none). Older files hold the number the game gave the garment then: see <see cref="Adopt"/>.</summary>
    public sealed class GarmentSettings
    {
        private readonly Dictionary<(int slot, string key), GarmentSetting> _map = new Dictionary<(int, string), GarmentSetting>();

        /// <summary>Slot 2 (inner top: bra or bikini) holds the breast; any other slot barely.</summary>
        public static GarmentSetting Default(int slot) => slot == 2
            ? new GarmentSetting { Stiffness = 0.6f, GapMm = 1.5f, Name = "" }
            : new GarmentSetting { Stiffness = 0.1f, GapMm = 2f, Name = "" };

        public bool Has(int slot, string key) => _map.ContainsKey((slot, key));
        public GarmentSetting Get(int slot, string key) => _map.TryGetValue((slot, key), out var s) ? s : Default(slot);
        /// <summary>The areas a garment follows: its slot's default plus what the user added.</summary>
        public Core.AreaMask AreasOf(int slot, string key) => Core.Areas.DefaultFor(slot) | Get(slot, key).AddAreas;
        public void Set(int slot, string key, GarmentSetting setting) => _map[(slot, key)] = setting;
        public void Reset(int slot, string key) => _map.Remove((slot, key));

        /// <summary>A garment worn with key <paramref name="key"/> and, in this session, game number
        /// <paramref name="number"/>: an entry saved under that number (before keys) moves to the key, unless the key has
        /// one already or the entry was saved for a garment of another name (the game numbers mod items anew as mods come
        /// and go, so the number may be another garment's today).</summary>
        /// <returns>Whether an entry moved.</returns>
        public bool Adopt(int slot, int number, string key, string name)
        {
            string old = number.ToString(CultureInfo.InvariantCulture);
            if (old == key || Has(slot, key) || !_map.TryGetValue((slot, old), out var s)) return false;
            if (!string.IsNullOrEmpty(s.Name) && s.Name != name) return false;
            _map.Remove((slot, old));
            _map[(slot, key)] = s;
            return true;
        }

        public string Save()
        {
            var c = CultureInfo.InvariantCulture;
            var sb = new StringBuilder("# BustSquish garment settings: slot, key (mod guid/id or game id), stiffness 0-1, finger gap mm, ignore 0/1, name, hold 0-1, preset, added areas (1 breasts, 2 butt, 4 thighs)\n");
            foreach (var kv in _map)
            {
                var s = kv.Value;
                sb.Append(kv.Key.slot).Append('\t').Append(kv.Key.key).Append('\t').Append(s.Stiffness.ToString("R", c)).Append('\t')
                  .Append(s.GapMm.ToString("R", c)).Append('\t').Append(s.Ignore ? '1' : '0').Append('\t')
                  .Append((s.Name ?? "").Replace('\t', ' ').Replace('\n', ' ')).Append('\t')
                  .Append(s.Hold.ToString("R", c)).Append('\t')
                  .Append((s.Preset ?? "").Replace('\t', ' ').Replace('\n', ' ')).Append('\t')
                  .Append((int)s.AddAreas).Append('\n');
            }
            return sb.ToString();
        }

        public static GarmentSettings Load(string text)
        {
            var r = new GarmentSettings();
            var c = CultureInfo.InvariantCulture;
            foreach (var raw in text.Split('\n'))
            {
                var line = raw.TrimEnd('\r');
                if (line.Length == 0 || line[0] == '#') continue;
                var f = line.Split('\t');
                if (f.Length < 5 || f[1].Length == 0) continue;
                if (!int.TryParse(f[0], NumberStyles.Integer, c, out int slot)
                    || !float.TryParse(f[2], NumberStyles.Float, c, out float st) || !float.TryParse(f[3], NumberStyles.Float, c, out float gap))
                    continue;
                float hold = f.Length > 6 && float.TryParse(f[6], NumberStyles.Float, c, out float h) ? h : 0f;
                r.Set(slot, f[1], new GarmentSetting { Stiffness = st, GapMm = gap, Ignore = f[4] == "1", Name = f.Length > 5 ? f[5] : "", Hold = hold,
                    Preset = f.Length > 7 ? f[7] : "",
                    AddAreas = f.Length > 8 && byte.TryParse(f[8], NumberStyles.Integer, c, out byte areas) ? (Core.AreaMask)(areas & 7) : Core.AreaMask.None });
            }
            return r;
        }
    }
}
