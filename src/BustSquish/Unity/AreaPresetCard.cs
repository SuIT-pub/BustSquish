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
        private readonly PresetRow _row = new PresetRow();

        private AreaPresetCard(AreaKind kind) { _kind = kind; }

        private string Title => _kind == AreaKind.Butt ? "Butt" : _kind == AreaKind.Thighs ? "Thighs" : "Breasts";
        private string Lower => Title.ToLowerInvariant();
        private string Id => "bs_" + _kind.ToString().ToLowerInvariant();

        private const string RevertTip = "Back to the preset's values.";
        private const string SaveTip = "Save these values as a new preset of your own.";
        private const string DeleteTip = "Delete this preset of yours. Characters using it keep their values.";

        /// <summary>The Character tab's card: her preset (one row with its actions) and her own values.</summary>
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
            bool known = store.TryArea(_kind, p.Name, out var original);
            bool user = p.Has && known && !store.IsShipped(_kind, p.Name!);
            var r = _row.Draw(rows, Id + "_preset", "Preset", options, sel,
                $"The {Lower} values this character uses. Global settings: the Settings tab's {Title} values. A preset " +
                "copies its values to the character; they are saved with the scene and card, and stay as they are when the " +
                "preset changes or is missing on another PC.",
                changed, user, user ? p.Name! : "", RevertTip,
                p.Has ? SaveTip : $"Save the global {Lower} values as a new preset and give it to this character.", DeleteTip);
            switch (r.Act)
            {
                case PresetRow.Act.Pick when !(foreign && r.Pick == options.Length - 1):
                    c.ApplyPreset(_kind, r.Pick == 0 ? null : names[r.Pick - 1]);
                    break;
                case PresetRow.Act.Revert: c.ApplyPreset(_kind, p.Name); break;
                case PresetRow.Act.Save:
                    _row.Message = SaveAs(c, r.Name);
                    if (p.Name == PresetStore.CleanName(r.Name)) _row.DoneNaming();
                    break;
                case PresetRow.Act.Delete: _row.Message = Delete(c); break;
            }

            if (p.Has)
            {
                var shape = p.Shape;
                Sliders(rows, ref shape, known ? original : (BreastShape?)null);
                p.Shape = shape;
            }
            else rows.Paragraph($"Uses the global {Title} values (Settings tab).");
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
            var values = p.Has ? p.Shape : Plugin.Cfg.Area(_kind);
            values.On = p.Has ? p.Shape.On : c.SquishEnabled;
            store.SetArea(_kind, name, values);
            Plugin.Cfg.SavePresets();
            p.Name = name;
            p.Shape = values;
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

        /// <summary>The top of the Settings tab's card of the area: the preset of the global values (one row with its
        /// actions) and the preset for new characters.</summary>
        public void DrawGlobal(Rows rows)
        {
            var store = Plugin.Cfg.Presets;
            var names = GlobalNames(store);
            string? match = GlobalMatch(store, names);
            var options = (match == null ? new[] { CustomLabel } : new string[0]).Concat(names).ToArray();
            int sel = match == null ? 0 : names.IndexOf(match);
            bool user = match != null && !store.IsShipped(_kind, match);
            var r = _row.Draw(rows, Id + "_global_preset", "Preset", options, sel,
                $"Sets the global {Lower} values below to a preset's. Custom: the values match no preset. Characters with a " +
                $"{Lower} preset of their own (Character tab) keep theirs.",
                false, user, user ? match! : "", "", "Save the global values below as a new preset of your own.", DeleteTip);
            switch (r.Act)
            {
                case PresetRow.Act.Pick when !(match == null && r.Pick == 0):
                    _row.Message = ApplyGlobal(names[r.Pick - (match == null ? 1 : 0)]);
                    break;
                case PresetRow.Act.Save:
                    _row.Message = SaveGlobalAs(r.Name);
                    if (_row.Message.StartsWith("Saved")) _row.DoneNaming();
                    break;
                case PresetRow.Act.Delete:
                    store.Delete(_kind, match!);
                    Plugin.Cfg.SavePresets();
                    _row.Message = "Deleted \"" + match + "\". Characters using it keep their values.";
                    break;
            }

            // The preset for new characters.
            var e = Plugin.Cfg.PresetForNewEntry(_kind);
            var all = store.Names(_kind);
            var newOptions = new[] { "None (global settings)" }.Concat(all).ToArray();
            int newSel = e.Value.Length == 0 ? 0 : System.Math.Max(0, all.ToList().IndexOf(e.Value) + 1);
            int newPick = rows.Picker("For new characters", Id + "_new_preset", newOptions, newSel, e.Description.Description);
            if (newPick != newSel) e.Value = newPick == 0 ? "" : all[newPick - 1];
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
