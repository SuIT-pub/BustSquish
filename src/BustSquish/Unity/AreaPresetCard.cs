using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using BustSquish.Core;
using BustSquish.Presets;
using BustSquish.Unity.Ui;

namespace BustSquish.Unity
{
    /// <summary>An area's presets (breasts, butt or thighs): on the Character tab the selected character's preset, her own
    /// values and the preset actions (apply again, save as, delete); on the Settings tab the same for the global values of
    /// the area.</summary>
    internal sealed class AreaPresetCard
    {
        private const string GlobalLabel = "Global settings", CustomLabel = "Custom";
        private static readonly AreaPresetCard[] Cards = { new AreaPresetCard(AreaKind.Breasts), new AreaPresetCard(AreaKind.Butt), new AreaPresetCard(AreaKind.Thighs) };
        private static readonly AreaPresetCard[] GlobalCards = { new AreaPresetCard(AreaKind.Breasts), new AreaPresetCard(AreaKind.Butt), new AreaPresetCard(AreaKind.Thighs) };

        /// <summary>The Character tab's card of an area.</summary>
        public static AreaPresetCard For(AreaKind kind) => Cards[(int)kind];
        /// <summary>The preset rows in the Settings tab's card of an area.</summary>
        public static AreaPresetCard GlobalFor(AreaKind kind) => GlobalCards[(int)kind];

        private readonly AreaKind _kind;
        private bool _naming;
        private string _name = "";
        private string _message = "";

        private AreaPresetCard(AreaKind kind) { _kind = kind; }

        private string Title => _kind == AreaKind.Butt ? "Butt" : _kind == AreaKind.Thighs ? "Thighs" : "Breasts";
        private string Lower => Title.ToLowerInvariant();
        private string Id => "bs_" + _kind.ToString().ToLowerInvariant();

        /// <summary>The Character tab's card: her preset and her own values.</summary>
        public void Draw(Rows rows, SquishController c)
        {
            var store = Plugin.Cfg.Presets;
            var p = c.PresetOf(_kind);
            bool changed = p.Changed(store);
            rows.BeginCard(Id, Title + (changed ? "  (changed)" : ""));
            if (_kind != AreaKind.Breasts && !c.AreaOn(_kind))
                rows.Paragraph(Title + " are switched off for this character (above); these values apply once switched on.");

            // The list: global, the presets, and a preset this PC does not know (from another PC's scene, or deleted).
            var names = store.Names(_kind).ToList();
            bool foreign = p.Has && !names.Contains(p.Name!);
            var options = new[] { GlobalLabel }.Concat(names).Concat(foreign ? new[] { p.Name + " (not saved here)" } : new string[0]).ToArray();
            int sel = !p.Has ? 0 : foreign ? options.Length - 1 : names.IndexOf(p.Name!) + 1;
            int pick = rows.Picker("Preset", Id + "_preset", options, sel,
                $"The {Lower} values this character uses. Global settings: the Settings tab's {Title} values. A preset " +
                "copies its values to the character; they are saved with the scene and card, and stay as they are when the " +
                "preset changes or is missing on another PC.");
            if (pick != sel && !(foreign && pick == options.Length - 1))
            {
                c.ApplyPreset(_kind, pick == 0 ? null : names[pick - 1]);
                _message = "";
            }

            if (!p.Has)
            {
                rows.Paragraph($"Uses the global {Title} values (Settings tab).");
                rows.EndCard();
                return;
            }

            // The character's own values.
            bool known = store.TryArea(_kind, p.Name, out var original);
            var shape = p.Shape;
            Sliders(rows, ref shape, known ? original : (BreastShape?)null);
            p.Shape = shape;

            bool user = known && !store.IsShipped(_kind, p.Name!);
            var labels = new List<string>();
            if (changed) labels.Add("Apply again");
            labels.Add("Save as preset…");
            if (user) labels.Add("Delete preset");
            int hit = rows.Buttons(labels.ToArray());
            string what = hit >= 0 ? labels[hit] : "";
            if (what == "Apply again") { c.ApplyPreset(_kind, p.Name); _message = ""; }
            else if (what == "Save as preset…") { _naming = !_naming; _name = user ? p.Name! : ""; _message = ""; }
            else if (what == "Delete preset") _message = Delete(c);

            if (_naming)
            {
                _name = rows.Field("Name", Id + "_preset_name", _name, "The preset's name. A preset of yours with this name is overwritten.");
                if (rows.Button("Save", primary: true))
                {
                    _message = SaveAs(c, _name);
                    if (p.Name == PresetStore.CleanName(_name)) _naming = false;
                }
            }
            if (_message.Length > 0) rows.Paragraph(_message);
            rows.EndCard();
        }

        /// <summary>The area's sliders, labelled by its config entries; reset goes to the preset's value (or the config's
        /// default when the preset is not known here).</summary>
        private void Sliders(Rows rows, ref BreastShape shape, BreastShape? original)
        {
            var entries = Plugin.Cfg.Entries(_kind);
            var fields = BreastShape.Fields(_kind);
            for (int i = 0; i < fields.Length; i++)
            {
                var e = entries[i];
                var range = (AcceptableValueRange<float>)e.Description.AcceptableValues;
                string fmt = range.MaxValue - range.MinValue <= 2f ? "0.00" : range.MaxValue >= 100f ? "0" : "0.0";
                float v = shape.Get(fields[i]);
                float reset = original is BreastShape o ? o.Get(fields[i]) : (float)e.DefaultValue;
                float nv = rows.Slider(e.Definition.Key, v, range.MinValue, range.MaxValue, reset, e.Description.Description, fmt);
                if (nv != v) shape.Set(fields[i], nv);
            }
        }

        /// <summary>Saves the character's values as a user preset and names the character's preset after it.</summary>
        public string SaveAs(SquishController c, string raw)
        {
            string name = PresetStore.CleanName(raw);
            var store = Plugin.Cfg.Presets;
            if (name.Length == 0) return "Type a name first.";
            if (store.IsShipped(_kind, name)) return "\"" + name + "\" is a preset that comes with BustSquish; pick another name.";
            var p = c.PresetOf(_kind);
            store.SetArea(_kind, name, p.Shape);
            Plugin.Cfg.SavePresets();
            p.Name = name;
            return "Saved as \"" + name + "\".";
        }

        /// <summary>Deletes the character's (user) preset; the character keeps its values.</summary>
        public string Delete(SquishController c)
        {
            string? name = c.PresetOf(_kind).Name;
            if (name == null || !Plugin.Cfg.Presets.Delete(_kind, name)) return "Only your own presets can be deleted.";
            Plugin.Cfg.SavePresets();
            return "Deleted \"" + name + "\". Characters using it keep their values.";
        }

        // ---- Settings tab: the global values of the area ----

        /// <summary>The presets usable for the global values: a breast preset that switches the character off has no
        /// global meaning (the master switch is in General).</summary>
        private List<string> GlobalNames(PresetStore store) =>
            store.Names(_kind).Where(n => _kind != AreaKind.Breasts || (store.TryArea(_kind, n, out var s) && s.On)).ToList();

        /// <summary>The first preset whose values the global ones are, or null.</summary>
        private string? GlobalMatch(PresetStore store, List<string> names)
        {
            var now = Plugin.Cfg.Area(_kind);
            foreach (var n in names)
                if (store.TryArea(_kind, n, out var s) && s.SameValues(now, _kind)) return n;
            return null;
        }

        /// <summary>Preset picker and actions at the top of the Settings tab's card of the area: picking a preset sets the
        /// global values to it.</summary>
        public void DrawGlobal(Rows rows)
        {
            var store = Plugin.Cfg.Presets;
            var names = GlobalNames(store);
            string? match = GlobalMatch(store, names);
            var options = (match == null ? new[] { CustomLabel } : new string[0]).Concat(names).ToArray();
            int sel = match == null ? 0 : names.IndexOf(match);
            int pick = rows.Picker("Preset", Id + "_global_preset", options, sel,
                $"Sets the global {Lower} values below to a preset's. Custom: the values match no preset. Characters with a " +
                $"{Lower} preset of their own (Character tab) keep theirs.");
            if (pick != sel && !(match == null && pick == 0))
            {
                _message = ApplyGlobal(names[pick - (match == null ? 1 : 0)]);
                _naming = false;
            }

            bool user = match != null && !store.IsShipped(_kind, match);
            var labels = new List<string> { "Save as preset…" };
            if (user) labels.Add("Delete preset");
            int hit = rows.Buttons(labels.ToArray());
            string what = hit >= 0 ? labels[hit] : "";
            if (what == "Save as preset…") { _naming = !_naming; _name = user ? match! : ""; _message = ""; }
            else if (what == "Delete preset")
            {
                store.Delete(_kind, match!);
                Plugin.Cfg.SavePresets();
                _message = "Deleted \"" + match + "\". Characters using it keep their values.";
            }
            if (_naming)
            {
                _name = rows.Field("Name", Id + "_global_preset_name", _name, "The preset's name. A preset of yours with this name is overwritten.");
                if (rows.Button("Save", primary: true))
                {
                    _message = SaveGlobalAs(_name);
                    if (_message.StartsWith("Saved")) _naming = false;
                }
            }
            if (_message.Length > 0) rows.Paragraph(_message);
        }

        /// <summary>Sets the global values of the area to a preset's.</summary>
        public string ApplyGlobal(string name)
        {
            if (!Plugin.Cfg.Presets.TryArea(_kind, name, out var s)) return "No " + Lower + " preset \"" + name + "\".";
            Plugin.Cfg.SetGlobal(_kind, s, Plugin.Instance.Config);
            return "";
        }

        /// <summary>Saves the global values of the area as a user preset.</summary>
        public string SaveGlobalAs(string raw)
        {
            string name = PresetStore.CleanName(raw);
            var store = Plugin.Cfg.Presets;
            if (name.Length == 0) return "Type a name first.";
            if (store.IsShipped(_kind, name)) return "\"" + name + "\" is a preset that comes with BustSquish; pick another name.";
            var s = Plugin.Cfg.Area(_kind);
            s.On = true;
            store.SetArea(_kind, name, s);
            Plugin.Cfg.SavePresets();
            return "Saved as \"" + name + "\".";
        }
    }
}
