using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace BustSquish.Plus
{
    /// <summary>How one garment behaves over the breasts. Set by the user in the window, kept per garment.</summary>
    public struct GarmentSetting
    {
        /// <summary>0..1: how much it holds the breast (see <see cref="Plus.Stiffness"/>).</summary>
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
    }

    /// <summary>Every garment's setting, keyed by clothing slot and item id, global (not per scene). Garments without an
    /// entry use the slot default. Stored as text, one garment per line:
    /// slot TAB id TAB stiffness TAB gap mm TAB ignore (0/1) TAB name TAB hold (missing in older files: 0).</summary>
    public sealed class GarmentSettings
    {
        private readonly Dictionary<long, GarmentSetting> _map = new Dictionary<long, GarmentSetting>();

        private static long Key(int slot, int id) => ((long)slot << 32) | (uint)id;

        /// <summary>Slot 2 (inner top: bra or bikini) holds the breast; any other slot barely.</summary>
        public static GarmentSetting Default(int slot) => slot == 2
            ? new GarmentSetting { Stiffness = 0.6f, GapMm = 1.5f, Name = "" }
            : new GarmentSetting { Stiffness = 0.1f, GapMm = 2f, Name = "" };

        public bool Has(int slot, int id) => _map.ContainsKey(Key(slot, id));
        public GarmentSetting Get(int slot, int id) => _map.TryGetValue(Key(slot, id), out var s) ? s : Default(slot);
        public void Set(int slot, int id, GarmentSetting setting) => _map[Key(slot, id)] = setting;
        public void Reset(int slot, int id) => _map.Remove(Key(slot, id));

        public string Save()
        {
            var c = CultureInfo.InvariantCulture;
            var sb = new StringBuilder("# BustSquish garment settings: slot, id, stiffness 0-1, finger gap mm, ignore 0/1, name, hold 0-1\n");
            foreach (var kv in _map)
            {
                int slot = (int)(kv.Key >> 32), id = unchecked((int)(kv.Key & 0xFFFFFFFF));
                var s = kv.Value;
                sb.Append(slot).Append('\t').Append(id.ToString(c)).Append('\t').Append(s.Stiffness.ToString("R", c)).Append('\t')
                  .Append(s.GapMm.ToString("R", c)).Append('\t').Append(s.Ignore ? '1' : '0').Append('\t')
                  .Append((s.Name ?? "").Replace('\t', ' ').Replace('\n', ' ')).Append('\t')
                  .Append(s.Hold.ToString("R", c)).Append('\n');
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
                if (f.Length < 5) continue;
                if (!int.TryParse(f[0], NumberStyles.Integer, c, out int slot) || !int.TryParse(f[1], NumberStyles.Integer, c, out int id)
                    || !float.TryParse(f[2], NumberStyles.Float, c, out float st) || !float.TryParse(f[3], NumberStyles.Float, c, out float gap))
                    continue;
                float hold = f.Length > 6 && float.TryParse(f[6], NumberStyles.Float, c, out float h) ? h : 0f;
                r.Set(slot, id, new GarmentSetting { Stiffness = st, GapMm = gap, Ignore = f[4] == "1", Name = f.Length > 5 ? f[5] : "", Hold = hold });
            }
            return r;
        }
    }
}
