using BustSquish.Unity;
using BustSquish.Unity.Ui;

namespace BustSquish.Clothing
{
    /// <summary>The window's "Clothing" tab: the selected character's worn garments and their settings (kept per garment
    /// in BepInEx/config/BustSquish.clothing.tsv, wherever it is worn).</summary>
    internal static class ClothingTab
    {
        private static readonly string[] SlotNames = { "Top", "Bottom", "Bra", "Panties", "Gloves", "Pantyhose", "Socks", "Shoes" };

        private const string IgnoreTip = "On: BustSquish leaves this garment exactly as the game draws it (the skin under it still dents).";
        private const string StiffTip = "How much the garment holds the breast. 0: like bare skin, it dents fully. 1: it keeps its " +
            "shape, it does not dent, the breast moves as a whole instead. Bras start at 0.6, other garments at 0.1.";
        private const string HoldTip = "For push-up tops and others that hold the breast in place. 0: the breast gives way to " +
            "what presses it, as usual. 1: it stays put and only dents.";
        private const string GapTip = "Room between the fingers and the skin under this garment, i.e. how thick the fabric is " +
            "where a hand rests on it. 0 mm: the fingers lie on the skin. Up to 20 mm.";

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
            int n = 0;
            foreach (var w in worn)
            {
                string slot = w.Slot >= 0 && w.Slot < SlotNames.Length ? SlotNames[w.Slot] : "Slot " + w.Slot;
                rows.BeginCard("garment" + n++, w.Name);
                rows.Paragraph(slot + (w.Layer ? ", Wardrobi layer" : ""));
                var s = store.Get(w.Slot, w.Key);
                var def = GarmentSettings.Default(w.Slot);
                bool ignore = rows.Switch("Ignore", s.Ignore, IgnoreTip);
                float stiff = rows.Slider("Stiffness", s.Stiffness, 0f, 1f, def.Stiffness, StiffTip, "0.00");
                float hold = rows.Slider("Hold", s.Hold, 0f, 1f, def.Hold, HoldTip, "0.00");
                float gap = rows.Slider("Finger gap mm", s.GapMm, 0f, 20f, def.GapMm, GapTip);
                bool reset = store.Has(w.Slot, w.Key) && rows.Button("Default", "Back to the defaults for this kind of garment.");
                rows.EndCard();
                if (reset)
                {
                    bool rebuild = s.Ignore != def.Ignore;
                    store.Reset(w.Slot, w.Key);
                    Garments.Changed(rebuild, saveNow: false);
                }
                else if (ignore != s.Ignore || stiff != s.Stiffness || hold != s.Hold || gap != s.GapMm)
                {
                    bool rebuild = ignore != s.Ignore;
                    s.Ignore = ignore; s.Stiffness = stiff; s.Hold = hold; s.GapMm = gap; s.Name = w.Name;
                    store.Set(w.Slot, w.Key, s);
                    Garments.Changed(rebuild, saveNow: false);
                }
            }
        }
    }
}
