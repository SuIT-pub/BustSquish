using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using KKAPI.Studio;
using KKAPI.Studio.UI.Toolbars;
using KKAPI.Utilities;
using BustSquish.Unity.Ui;
using UnityEngine;

namespace BustSquish.Unity
{
    /// <summary>Studio toolbar toggle "Bust squish" and its window: the selected character's settings, every config value,
    /// and extra tabs (clothing).</summary>
    internal sealed class SettingsWindow : MonoBehaviour
    {
        /// <summary>More tabs: title and the drawing (rows inside the window's scroll area).</summary>
        public static readonly List<(string Title, Action<Rows> Draw)> ExtraTabs = new List<(string, Action<Rows>)>();

        private const string WindowSection = "Window";
        private const float Width = 440f, Height = 580f;
        private static ConfigEntry<Vector2> _position = null!;
        private static SimpleToolbarToggle? _toggle;
        private static bool _shown;
        private int _id;
        private Rect _rect;
        private int _tab;
        private readonly Dictionary<int, float> _contentH = new Dictionary<int, float>();
        private readonly Dictionary<ConfigEntryBase, (string Text, int Value)> _fieldText = new Dictionary<ConfigEntryBase, (string, int)>();

        public static void Register(Plugin plugin)
        {
            _position = plugin.Config.Bind(WindowSection, "Position", new Vector2(80f, 120f), "Where the window was last.");
            if (!StudioAPI.InsideStudio) return;
            plugin.gameObject.AddComponent<SettingsWindow>();
            _toggle = new SimpleToolbarToggle("BustSquish", "Bust squish", Icon, false, plugin, on => _shown = on);
            ToolbarManager.AddLeftToolbarControl(_toggle);
        }

        private void Awake()
        {
            _id = Plugin.GUID.GetHashCode();
            var p = _position.Value;
            _rect = new Rect(p.x, p.y, Width, Height);
        }

        private void OnGUI()
        {
            if (!_shown) return;
            _rect = GUI.Window(_id, _rect, Draw, GUIContent.none, GUIStyle.none);
            IMGUIUtils.EatInputInRect(_rect);
            var at = new Vector2(_rect.x, _rect.y);
            if ((at - _position.Value).sqrMagnitude > 0.25f && !Input.GetMouseButton(0)) _position.Value = at;
        }

        private void Draw(int id)
        {
            var all = new Rect(0f, 0f, _rect.width, _rect.height);
            if (Event.current.type == EventType.Repaint)
            {
                Glass.Rect(new Rect(2f, 4f, all.width, all.height), Glass.Shadow * new Color(1f, 1f, 1f, 0.6f), Glass.RadiusWindow);
                Glass.Rect(all, Glass.WindowBg * new Color(1f, 1f, 1f, Glass.PanelAlpha), Glass.RadiusWindow);
                Glass.Outline(all, Glass.Border, Glass.RadiusWindow);
            }
            // Header: title and close.
            var header = new Rect(0f, 0f, all.width, Glass.HeaderH);
            Glass.Write(new Rect(Glass.Pad + 6f, 0f, all.width - 60f, Glass.HeaderH), Plugin.PluginName + "  " + Plugin.Version, Glass.Title, Glass.Text);
            if (Widgets.Button(new Rect(all.width - Glass.Pad - 24f, (Glass.HeaderH - 24f) * 0.5f, 24f, 24f), "×", "Close", ghost: true))
            {
                _shown = false; _toggle?.Toggled.OnNext(false);
            }
            var titles = new List<string> { "Character", "Settings" };
            titles.AddRange(ExtraTabs.Select(t => t.Title));
            _tab = Widgets.Tabs(new Rect(Glass.Pad, Glass.HeaderH, all.width - 2f * Glass.Pad, 26f), titles.ToArray(), Mathf.Clamp(_tab, 0, titles.Count - 1));

            var view = new Rect(Glass.Pad, Glass.HeaderH + 26f + Glass.Gap + 2f, all.width - 2f * Glass.Pad, 0f);
            view.height = all.height - view.y - Glass.Pad;
            float contentH = _contentH.TryGetValue(_tab, out var h) ? h : 0f;
            float off = Scroll.Begin(view, "bs_tab" + _tab, contentH);
            var rows = new Rows(0f, 2f - off, Scroll.ContentWidth(view, contentH));
            if (_tab == 0) DrawCharacter(rows);
            else if (_tab == 1) DrawSettings(rows);
            else ExtraTabs[_tab - 2].Draw(rows);
            _contentH[_tab] = rows.Y + off;
            Scroll.End();
            Tooltip.DrawActive(all);
            GUI.DragWindow(header);
        }

        /// <summary>Dev: show or hide the window, on a tab.</summary>
        public static void DevShow(bool on, int tab)
        {
            _shown = on;
            _toggle?.Toggled.OnNext(on);
            var w = FindObjectOfType<SettingsWindow>();
            if (w != null && tab >= 0) w._tab = tab;
        }

        /// <summary>The first selected character's controller, or null.</summary>
        public static SquishController? Selected() => StudioAPI.GetSelectedControllers<SquishController>().FirstOrDefault();

        private static void DrawCharacter(Rows rows)
        {
            var c = Selected();
            if (c == null) { rows.Paragraph("Select a character in the Studio workspace."); return; }
            rows.BeginCard("char", c.ChaControl.fileParam.fullname);
            c.SquishEnabled = rows.Switch("Bust squish on this character", c.SquishEnabled,
                "Off: this character's breasts are left exactly as the game draws them. Saved with the scene.");
            if (c.SquishEnabled)
            {
                c.SetAreaOn(Core.AreaKind.Breasts, rows.Switch("Breasts", c.AreaOn(Core.AreaKind.Breasts),
                    "Off: nothing dents her breasts or moves them; the clothing over them stays as the game draws it. Saved with the scene."));
                c.SetAreaOn(Core.AreaKind.Butt, rows.Switch("Butt", c.AreaOn(Core.AreaKind.Butt),
                    "Off: nothing dents her butt; the clothing over it stays as the game draws it. Saved with the scene."));
                c.SetAreaOn(Core.AreaKind.Thighs, rows.Switch("Thighs", c.AreaOn(Core.AreaKind.Thighs),
                    "Off: nothing dents her thighs; the clothing over them stays as the game draws it. Saved with the scene."));
                if (c.AreaOn(Core.AreaKind.Butt) || c.AreaOn(Core.AreaKind.Thighs))
                    c.FinerMesh = rows.Switch("Finer mesh on butt and thighs", c.FinerMesh,
                        "On: her body mesh is split finer over the butt and thighs when something first touches them, so the " +
                        "skin can bulge between spread fingers (the game's mesh is about twice as coarse there as on the breasts). " +
                        "Costs more while something presses there; a still pose costs little either way. Off: the game's mesh, " +
                        "the split is taken back at once. Saved with the scene.");
                c.Frozen = rows.Switch("Freeze", c.Frozen,
                    "On: her breasts, butt and thighs keep the shape they have now and nothing is computed for this character, " +
                    "for heavy scenes or animations. Hands, arms or legs that move go through the frozen skin. Not saved; " +
                    "loading a pose thaws her. A still pose costs little anyway: after a second without movement BustSquish rests " +
                    "on its own.");
                if (c.Frozen) rows.Paragraph("Frozen: breasts, butt and thighs do not react until you switch this off.");
                if (rows.Button("Reset", "Puts this character's breasts, butt, thighs and clothing back as the game draws them " +
                    "and builds the squish anew from how she is now: for skin or clothing that looks wrong (torn fabric, skin " +
                    "through it, a dent that stays). Also thaws a frozen character."))
                    c.ResetSquish();
            }
            rows.EndCard();
            AreaPresetCard.For(Core.AreaKind.Breasts).Draw(rows, c);
            AreaPresetCard.For(Core.AreaKind.Butt).Draw(rows, c);
            AreaPresetCard.For(Core.AreaKind.Thighs).Draw(rows, c);
            rows.BeginCard("hands", "Hand gap");
            rows.Paragraph("Extra distance the skin and the clothing keep from each of this character's hands, on top of the " +
                "global skin thickness. Raise it where a hand sinks into the breast or lies under the clothing. Saved with the scene.");
            const string tip = "0 mm: the hand touches the skin or the fabric. Up to {0} mm: the skin and the fabric stay that far " +
                "from the hand, as if it were that much thicker.";
            c.HandGapLeftMm = rows.Slider("Left hand mm", c.HandGapLeftMm, 0f, SquishController.MaxHandGapMm, 0f, string.Format(tip, SquishController.MaxHandGapMm));
            c.HandGapRightMm = rows.Slider("Right hand mm", c.HandGapRightMm, 0f, SquishController.MaxHandGapMm, 0f, string.Format(tip, SquishController.MaxHandGapMm));
            rows.EndCard();
        }

        private void DrawSettings(Rows rows)
        {
            var cfg = Plugin.Instance.Config;
            rows.Paragraph("For all characters; saved in the BepInEx config. Point at an option to see what it does.");
            if (rows.Button("Reset all characters", "Puts every character's breasts, butt, thighs and clothing back as the game " +
                "draws them and builds the squish anew from how they are now, as the Character tab's reset does for one: for skin " +
                "or clothing that looks wrong. Also thaws frozen characters."))
                foreach (var c in UnityEngine.Object.FindObjectsOfType<SquishController>()) c.ResetSquish();
            SettingsPresetCard.Draw(rows, cfg, WindowSection);
            // One card per body area, in body order; the config's own sections stay as they are (renaming them would reset
            // what users set), the cards only group and title them.
            var sections = cfg.Keys.Select(k => k.Section).Distinct().Where(s => s != WindowSection).ToList();
            var shown = new HashSet<string>();
            void Card(string title, string? note, params string[] secs) => CardWith(title, note, null, secs);
            void CardWith(string title, string? note, Action<Rows>? top, params string[] secs)
            {
                var present = secs.Where(sections.Contains).ToArray();
                if (present.Length == 0) return;
                rows.BeginCard("sec_" + title, title);
                if (note != null) rows.Paragraph(note);
                top?.Invoke(rows);
                foreach (var sec in present)
                {
                    shown.Add(sec);
                    if (present.Length > 1) rows.Label(sec, bold: true);
                    foreach (var kv in cfg.Where(kv => kv.Key.Section == sec)) DrawEntry(rows, kv.Value);
                }
                rows.EndCard();
            }
            Card("General", null, "General");
            CardWith("Breasts", "For characters without a breast preset of their own (Character tab).",
                AreaPresetCard.GlobalFor(Core.AreaKind.Breasts).DrawGlobal, Settings.BreastSection);
            CardWith("Butt", "For characters without a butt preset of their own (Character tab).",
                AreaPresetCard.GlobalFor(Core.AreaKind.Butt).DrawGlobal, "Butt");
            CardWith("Thighs", "For characters without a thigh preset of their own (Character tab).",
                AreaPresetCard.GlobalFor(Core.AreaKind.Thighs).DrawGlobal, "Thighs");
            Card("What presses", "Which colliders dent the skin, for breasts, butt and thighs alike.", "Colliders");
            foreach (var sec in sections.Where(x => x != "Debug" && !shown.Contains(x)).ToList()) Card(sec, null, sec);
            Card("Debug", "For checking and fine tuning; leave these unless asked.", "Debug");
        }

        private void DrawEntry(Rows rows, ConfigEntryBase e)
        {
            string tip = e.Description?.Description ?? "";
            if (e is ConfigEntry<bool> b)
            {
                bool v = rows.Switch(e.Definition.Key, b.Value, tip);
                if (v != b.Value) b.Value = v;
                return;
            }
            if (e is ConfigEntry<float> f && e.Description?.AcceptableValues is AcceptableValueRange<float> fr)
            {
                string fmt = fr.MinValue > 0f && fr.MinValue < 0.01f ? "0.000" : fr.MaxValue - fr.MinValue <= 2f ? "0.00" : fr.MaxValue >= 100f ? "0" : "0.0";
                float v = rows.Slider(e.Definition.Key, f.Value, fr.MinValue, fr.MaxValue, (float)e.DefaultValue, tip, fmt);
                if (v != f.Value) f.Value = v;
                return;
            }
            if (e is ConfigEntry<string> str && e.Definition.Key == Settings.PresetForNewKey)
            {
                var kind = e.Definition.Section == "Butt" ? Core.AreaKind.Butt : e.Definition.Section == "Thighs" ? Core.AreaKind.Thighs : Core.AreaKind.Breasts;
                var names = Plugin.Cfg.Presets.Names(kind);
                var options = new[] { "None (global settings)" }.Concat(names).ToArray();
                int sel = str.Value.Length == 0 ? 0 : Math.Max(0, names.ToList().IndexOf(str.Value) + 1);
                int pick = rows.Picker(e.Definition.Key, "bs_new_preset_" + kind, options, sel, tip);
                if (pick != sel) str.Value = pick == 0 ? "" : names[pick - 1];
                return;
            }
            if (e is ConfigEntry<int> i)
            {
                // The typed text is kept while it does not parse; a value changed elsewhere replaces it.
                if (!_fieldText.TryGetValue(e, out var f2) || f2.Value != i.Value) f2 = (i.Value.ToString(), i.Value);
                string text = rows.Field(e.Definition.Key, "bs_" + e.Definition.Key, f2.Text, tip);
                if (text != f2.Text && int.TryParse(text, out int n) && n != i.Value) i.Value = n;
                _fieldText[e] = (text, i.Value);
            }
        }

        private static Texture2D? _icon;

        /// <summary>32×32 "BS" drawn at runtime (no image files in the plugin).</summary>
        private static Texture2D Icon()
        {
            if (_icon != null) return _icon;
            var t = new Texture2D(32, 32, TextureFormat.ARGB32, false);
            var bg = new Color(0.85f, 0.45f, 0.55f, 1f);
            var fg = Color.white;
            for (int y = 0; y < 32; y++)
                for (int x = 0; x < 32; x++)
                {
                    bool corner = (x < 3 || x > 28) && (y < 3 || y > 28);
                    t.SetPixel(x, y, corner ? Color.clear : bg);
                }
            // 5×7 glyphs, rows top to bottom, scaled ×2, at x 5 and 17, y from the top 9.
            string[] glyphB = { "1111.", "1...1", "1...1", "1111.", "1...1", "1...1", "1111." };
            string[] glyphS = { ".1111", "1....", "1....", ".111.", "....1", "....1", "1111." };
            void Glyph(string[] g, int ox)
            {
                for (int r = 0; r < 7; r++)
                    for (int col = 0; col < 5; col++)
                        if (g[r][col] == '1')
                            for (int dy = 0; dy < 2; dy++)
                                for (int dx = 0; dx < 2; dx++)
                                    t.SetPixel(ox + col * 2 + dx, 32 - 9 - r * 2 - dy, fg);
            }
            Glyph(glyphB, 5); Glyph(glyphS, 17);
            t.Apply();
            _icon = t;
            return t;
        }
    }
}
