using System.Linq;
using BepInEx.Configuration;
using BustSquish.Presets;
using BustSquish.Unity.Ui;

namespace BustSquish.Unity
{
    /// <summary>The Character tab's "Breasts" card: the selected character's breast preset, its own values and the
    /// preset actions (apply again, save as, delete).</summary>
    internal static class BreastPresetCard
    {
        private const string GlobalLabel = "Global settings";
        private static bool _naming;
        private static string _name = "";
        private static string _message = "";

        public static void Draw(Rows rows, SquishController c)
        {
            var store = Plugin.Cfg.Presets;
            var p = c.Preset;
            bool changed = p.Changed(store);
            rows.BeginCard("breasts", "Breasts" + (changed ? "  (changed)" : ""));

            // The list: global, the presets, and a preset this PC does not know (from another PC's scene, or deleted).
            var names = store.BreastNames.ToList();
            bool foreign = p.Has && !names.Contains(p.Name!);
            var options = new[] { GlobalLabel }.Concat(names).Concat(foreign ? new[] { p.Name + " (not saved here)" } : new string[0]).ToArray();
            int sel = !p.Has ? 0 : foreign ? options.Length - 1 : names.IndexOf(p.Name!) + 1;
            int pick = rows.Picker("Preset", "bs_breast_preset", options, sel,
                "The breast values this character uses. Global settings: the Settings tab's Shape and Timing values. A preset " +
                "copies its values to the character; they are saved with the scene and card, and stay as they are when the " +
                "preset changes or is missing on another PC.");
            if (pick != sel && !(foreign && pick == options.Length - 1))
            {
                c.ApplyPreset(pick == 0 ? null : names[pick - 1]);
                _message = "";
            }

            if (!p.Has)
            {
                rows.Paragraph("Uses the global Shape and Timing values (Settings tab).");
                rows.EndCard();
                return;
            }

            // The character's own values.
            var entries = Plugin.Cfg.ShapeEntries;
            bool known = store.TryBreast(p.Name, out var original);
            var shape = p.Shape;
            for (int i = 0; i < entries.Length; i++)
            {
                var e = entries[i];
                var range = (AcceptableValueRange<float>)e.Description.AcceptableValues;
                string fmt = range.MaxValue - range.MinValue <= 2f ? "0.00" : range.MaxValue >= 100f ? "0" : "0.0";
                float v = Settings.ShapeValue(shape, i);
                float reset = known ? Settings.ShapeValue(original, i) : (float)e.DefaultValue;
                float nv = rows.Slider(e.Definition.Key, v, range.MinValue, range.MaxValue, reset, e.Description.Description, fmt);
                if (nv != v) Settings.SetShapeValue(ref shape, i, nv);
            }
            p.Shape = shape;

            bool user = known && !store.IsShipped(p.Name!, false);
            var labels = new System.Collections.Generic.List<string>();
            if (changed) labels.Add("Apply again");
            labels.Add("Save as preset…");
            if (user) labels.Add("Delete preset");
            int hit = rows.Buttons(labels.ToArray());
            string what = hit >= 0 ? labels[hit] : "";
            if (what == "Apply again") { c.ApplyPreset(p.Name); _message = ""; }
            else if (what == "Save as preset…") { _naming = !_naming; _name = user ? p.Name! : ""; _message = ""; }
            else if (what == "Delete preset") _message = Delete(c);

            if (_naming)
            {
                _name = rows.Field("Name", "bs_preset_name", _name, "The preset's name. A preset of yours with this name is overwritten.");
                if (rows.Button("Save", primary: true))
                {
                    _message = SaveAs(c, _name);
                    if (c.Preset.Name == PresetStore.CleanName(_name)) _naming = false;
                }
            }
            if (_message.Length > 0) rows.Paragraph(_message);
            rows.EndCard();
        }

        /// <summary>Saves the character's values as a user preset and names the character's preset after it.</summary>
        public static string SaveAs(SquishController c, string raw)
        {
            string name = PresetStore.CleanName(raw);
            var store = Plugin.Cfg.Presets;
            if (name.Length == 0) return "Type a name first.";
            if (store.IsShipped(name, false)) return "\"" + name + "\" is a preset that comes with BustSquish; pick another name.";
            store.SetBreast(name, c.Preset.Shape);
            Plugin.Cfg.SavePresets();
            c.Preset.Name = name;
            return "Saved as \"" + name + "\".";
        }

        /// <summary>Deletes the character's (user) preset; the character keeps its values.</summary>
        public static string Delete(SquishController c)
        {
            string? name = c.Preset.Name;
            if (name == null || !Plugin.Cfg.Presets.Delete(name, false)) return "Only your own presets can be deleted.";
            Plugin.Cfg.SavePresets();
            return "Deleted \"" + name + "\". Characters using it keep their values.";
        }
    }
}
