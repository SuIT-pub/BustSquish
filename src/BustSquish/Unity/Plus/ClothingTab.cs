#if PLUS
using BustSquish.Unity;
using UnityEngine;

namespace BustSquish.Plus
{
    /// <summary>The window's "Clothing" tab: the selected character's worn garments and their settings (kept per garment
    /// in BepInEx/config/BustSquish.clothing.tsv, wherever it is worn).</summary>
    internal static class ClothingTab
    {
        private static readonly string[] SlotNames = { "Top", "Bottom", "Bra", "Panties", "Gloves", "Pantyhose", "Socks", "Shoes" };

        public static void Register() => SettingsWindow.ExtraTabs.Add(("Clothing", Draw));

        private static void Draw()
        {
            var c = SettingsWindow.Selected();
            if (c == null) { GUILayout.Label("Select a character in the Studio workspace."); return; }
            GUILayout.Label(c.ChaControl.fileParam.fullname, GUI.skin.box);
            GUILayout.Label("Per garment, wherever it is worn. Stiffness: how much it holds the breast (the stiffer, the less " +
                "it dents and the more the breast moves as a whole). Hold: how firmly it keeps the breast in place, for push-up tops " +
                "(1 = the breast does not move away, it only dents). Finger gap: room between the fingers and the skin under it.");
            var worn = c.Garments.WornNow();
            if (worn.Count == 0) { GUILayout.Label("Nothing worn."); return; }
            var store = BustSquish.Plus.Garments.Store;
            foreach (var w in worn)
            {
                string slot = w.Slot >= 0 && w.Slot < SlotNames.Length ? SlotNames[w.Slot] : "Slot " + w.Slot;
                GUILayout.BeginVertical(GUI.skin.box);
                GUILayout.Label($"{w.Name}  ({slot}{(w.Layer ? ", Wardrobi layer" : "")})");
                var s = store.Get(w.Slot, w.Key);
                var def = BustSquish.Plus.GarmentSettings.Default(w.Slot);
                bool ignore = GUILayout.Toggle(s.Ignore, " Ignore (leave this garment as the game draws it)");
                float stiff = SettingsWindow.Slider("Stiffness", s.Stiffness, 0f, 1f, def.Stiffness);
                float hold = SettingsWindow.Slider("Hold", s.Hold, 0f, 1f, def.Hold);
                float gap = SettingsWindow.Slider("Finger gap mm", s.GapMm, 0f, 20f, def.GapMm);
                bool reset = store.Has(w.Slot, w.Key) && GUILayout.Button("Default");
                GUILayout.EndVertical();
                if (reset)
                {
                    bool rebuild = s.Ignore != def.Ignore;
                    store.Reset(w.Slot, w.Key);
                    BustSquish.Plus.Garments.Changed(rebuild);
                }
                else if (ignore != s.Ignore || stiff != s.Stiffness || hold != s.Hold || gap != s.GapMm)
                {
                    bool rebuild = ignore != s.Ignore;
                    s.Ignore = ignore; s.Stiffness = stiff; s.Hold = hold; s.GapMm = gap; s.Name = w.Name;
                    store.Set(w.Slot, w.Key, s);
                    BustSquish.Plus.Garments.Changed(rebuild);
                }
            }
        }
    }
}
#endif
