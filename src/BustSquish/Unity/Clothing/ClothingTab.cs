using System.Linq;
using BustSquish.Presets;
using BustSquish.Unity;
using BustSquish.Unity.Ui;

namespace BustSquish.Clothing
{
    /// <summary>The window's "Clothing" tab: the selected character's worn garments and their settings (kept per garment
    /// in BepInEx/config/BustSquish.clothing.tsv, wherever it is worn).</summary>
    internal static class ClothingTab
    {
        private static readonly string[] SlotNames = { "Top", "Bottom", "Bra", "Panties", "Gloves", "Pantyhose", "Socks", "Shoes" };

        private static readonly Core.AreaKind[] AreaKinds = { Core.AreaKind.Breasts, Core.AreaKind.Butt, Core.AreaKind.Thighs };
        private static string AreaLabel(Core.AreaKind k) => k == Core.AreaKind.Breasts ? "breasts" : k == Core.AreaKind.Butt ? "butt" : "thighs";
        private const string AlsoTip = "On: this garment also follows the dents there, beyond what its slot covers (a swimsuit or bodysuit in the top slot over the butt, a dress over the thighs).";
        private const string IgnoreTip = "On: BustSquish leaves this garment exactly as the game draws it (the skin under it still dents).";
        private const string StiffTip = "How much the garment holds the breast. 0: like bare skin, it dents fully. 1: it keeps its " +
            "shape, it does not dent, the breast moves as a whole instead. Bras start at 0.6, other garments at 0.1.";
        private const string HoldTip = "For push-up tops and others that hold the breast in place. 0: the breast gives way to " +
            "what presses it, as usual. 1: it stays put and only dents.";
        private const string GapTip = "Room between the fingers and the skin under this garment, i.e. how thick the fabric is " +
            "where a hand rests on it. 0 mm: the fingers lie on the skin. Up to 20 mm.";

        private const string PresetTip = "Values for a kind of garment. Picking one sets Stiffness, Hold and Finger gap; " +
            "moving a slider afterwards keeps the name and shows (changed). Custom: values of your own.";
        private const string PushUpPreset = "Push-up";
        private static string? _naming;
        private static string _name = "", _message = "", _messageFor = "";

        public static void Register() => SettingsWindow.ExtraTabs.Add(("Clothing", Draw));

        private static void Draw(Rows rows)
        {
            var c = SettingsWindow.Selected();
            if (c == null) { rows.Paragraph("Select a character in the Studio workspace."); return; }
            rows.Label(c.ChaControl.fileParam.fullname, bold: true);
            rows.Paragraph("Per garment, wherever it is worn (every character, every scene). Point at an option to see what it does.");
            Garments.SaveWhenIdle();
            var worn = c.Garments.WornNow(c.ChaControl);
            if (worn.Count == 0) { rows.Paragraph("Nothing worn."); return; }
            var store = Garments.Store;
            PushUpAi.Read(c.ChaControl, out bool braPushUp, out bool topPushUp);
            int n = 0;
            foreach (var w in worn)
            {
                string slot = w.Slot >= 0 && w.Slot < SlotNames.Length ? SlotNames[w.Slot] : "Slot " + w.Slot;
                var s = store.Get(w.Slot, w.Key);
                var def = GarmentSettings.Default(w.Slot);
                var presets = Plugin.Cfg.Presets;
                string pname = s.Preset ?? "";
                var values = new GarmentValues { Stiffness = s.Stiffness, GapMm = s.GapMm, Hold = s.Hold };
                bool known = presets.TryGarment(pname, out var pv);
                bool changed = known && !pv.SameAs(values);
                string id = w.Slot + "/" + w.Key;
                rows.BeginCard("garment" + n++, w.Name + (changed ? "  (changed)" : ""));
                rows.Paragraph(slot + (w.Layer ? ", Wardrobi layer" : ""));
                var names = presets.GarmentNames.ToList();
                bool foreign = pname.Length > 0 && !known;
                var options = new[] { "Custom" }.Concat(names).Concat(foreign ? new[] { pname + " (not saved here)" } : new string[0]).ToArray();
                int sel = pname.Length == 0 ? 0 : foreign ? options.Length - 1 : names.IndexOf(pname) + 1;
                int pick = rows.Picker("Preset", "bs_gp_" + id, options, sel, PresetTip);
                if (pick != sel && !(foreign && pick == options.Length - 1))
                {
                    ApplyPreset(w.Slot, w.Key, w.Name, pick == 0 ? "" : names[pick - 1]);
                    s = store.Get(w.Slot, w.Key);
                }
                if (PushUpHint.Suggest(w.Slot, braPushUp, topPushUp, store.Has(w.Slot, w.Key)) && !w.Layer)
                {
                    rows.Paragraph("PushUpAI pushes this up. The Push-up preset makes the breast stay put under it.");
                    if (rows.Button("Use Push-up preset", primary: true) && ApplyPreset(w.Slot, w.Key, w.Name, PushUpPreset))
                        s = store.Get(w.Slot, w.Key);
                }
                bool ignore = rows.Switch("Ignore", s.Ignore, IgnoreTip);
                // Areas beyond the slot's own (a swimsuit in the top slot also covers the butt).
                var add = s.AddAreas;
                var own = Core.Areas.DefaultFor(w.Slot);
                foreach (var kind in AreaKinds)
                {
                    var m = Core.Areas.Of(kind);
                    if ((own & m) != 0) continue;
                    bool on = rows.Switch("Also follows " + AreaLabel(kind), (add & m) != 0, AlsoTip);
                    add = on ? add | m : add & ~m;
                }
                float stiff = rows.Slider("Stiffness", s.Stiffness, 0f, 1f, def.Stiffness, StiffTip, "0.00");
                float hold = rows.Slider("Hold", s.Hold, 0f, 1f, def.Hold, HoldTip, "0.00");
                float gap = rows.Slider("Finger gap mm", s.GapMm, 0f, 20f, def.GapMm, GapTip);
                var labels = new System.Collections.Generic.List<string>();
                if (changed) labels.Add("Apply again");
                labels.Add("Save as preset…");
                if (store.Has(w.Slot, w.Key)) labels.Add("Default");
                int hit = rows.Buttons(labels.ToArray());
                string what = hit >= 0 ? labels[hit] : "";
                bool reset = what == "Default";
                if (what == "Apply again") { ApplyPreset(w.Slot, w.Key, w.Name, pname); s = store.Get(w.Slot, w.Key); stiff = s.Stiffness; hold = s.Hold; gap = s.GapMm; }
                if (what == "Save as preset…") { _naming = _naming == id ? null : id; _name = known && !presets.IsShipped(pname, true) ? pname : ""; _message = ""; }
                if (_naming == id)
                {
                    _name = rows.Field("Name", "bs_gp_name", _name, "The preset's name. A preset of yours with this name is overwritten.");
                    if (rows.Button("Save", primary: true))
                    {
                        _message = SaveAs(w.Slot, w.Key, _name); _messageFor = id;
                        if (store.Get(w.Slot, w.Key).Preset == PresetStore.CleanName(_name)) _naming = null;
                        s = store.Get(w.Slot, w.Key);
                    }
                }
                if (_messageFor == id && _message.Length > 0) rows.Paragraph(_message);
                rows.EndCard();
                if (reset)
                {
                    bool rebuild = s.Ignore != def.Ignore || s.AddAreas != Core.AreaMask.None;
                    store.Reset(w.Slot, w.Key);
                    Garments.Changed(rebuild, saveNow: false);
                }
                else if (ignore != s.Ignore || add != s.AddAreas || stiff != s.Stiffness || hold != s.Hold || gap != s.GapMm)
                {
                    bool rebuild = ignore != s.Ignore || add != s.AddAreas;
                    s.Ignore = ignore; s.AddAreas = add; s.Stiffness = stiff; s.Hold = hold; s.GapMm = gap; s.Name = w.Name; // the preset name stays
                    store.Set(w.Slot, w.Key, s);
                    Garments.Changed(rebuild, saveNow: false);
                }
            }
        }

        /// <summary>Sets a garment to a preset's values and name ("" : custom, the values stay).</summary>
        public static bool ApplyPreset(int slot, string key, string garmentName, string preset)
        {
            var store = Garments.Store;
            var s = store.Get(slot, key);
            if (preset.Length > 0)
            {
                if (!Plugin.Cfg.Presets.TryGarment(preset, out var v)) return false;
                s.Stiffness = v.Stiffness; s.GapMm = v.GapMm; s.Hold = v.Hold;
            }
            s.Preset = preset; s.Name = garmentName;
            store.Set(slot, key, s);
            Garments.Changed(false, saveNow: true);
            return true;
        }

        /// <summary>Saves a garment's values as a user garment preset and names the garment's preset after it.</summary>
        public static string SaveAs(int slot, string key, string raw)
        {
            string name = PresetStore.CleanName(raw);
            var presets = Plugin.Cfg.Presets;
            if (name.Length == 0) return "Type a name first.";
            if (presets.IsShipped(name, true)) return "\"" + name + "\" is a preset that comes with BustSquish; pick another name.";
            var store = Garments.Store;
            var s = store.Get(slot, key);
            presets.SetGarment(name, new GarmentValues { Stiffness = s.Stiffness, GapMm = s.GapMm, Hold = s.Hold });
            Plugin.Cfg.SavePresets();
            s.Preset = name;
            store.Set(slot, key, s);
            Garments.Changed(false, saveNow: true);
            return "Saved as \"" + name + "\".";
        }
    }
}
