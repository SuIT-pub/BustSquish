using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using KKAPI.Studio;
using KKAPI.Studio.UI.Toolbars;
using KKAPI.Utilities;
using UnityEngine;

namespace BustSquish.Unity
{
    /// <summary>Studio toolbar toggle "Bust squish" and its window: the selected character's settings, every config value,
    /// and extra tabs (Plus: clothing).</summary>
    internal sealed class SettingsWindow : MonoBehaviour
    {
        /// <summary>More tabs: title and the drawing (inside the window's scroll view).</summary>
        public static readonly List<(string Title, Action Draw)> ExtraTabs = new List<(string, Action)>();

        private const string WindowSection = "Window";
        private static ConfigEntry<Vector2> _position = null!;
        private static SimpleToolbarToggle? _toggle;
        private static bool _shown;
        private int _id;
        private Rect _rect;
        private int _tab;
        private Vector2 _scroll;
        private readonly Dictionary<ConfigEntryBase, string> _fieldText = new Dictionary<ConfigEntryBase, string>();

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
            _rect = new Rect(p.x, p.y, 430f, 560f);
        }

        private void OnGUI()
        {
            if (!_shown) return;
            _rect = GUILayout.Window(_id, _rect, Draw, Plugin.PluginName + " " + Plugin.Version);
            IMGUIUtils.EatInputInRect(_rect);
            var at = new Vector2(_rect.x, _rect.y);
            if ((at - _position.Value).sqrMagnitude > 0.25f && !Input.GetMouseButton(0)) _position.Value = at;
        }

        private void Draw(int id)
        {
            var titles = new List<string> { "Character", "Settings" };
            titles.AddRange(ExtraTabs.Select(t => t.Title));
            _tab = GUILayout.Toolbar(Mathf.Clamp(_tab, 0, titles.Count - 1), titles.ToArray());
            _scroll = GUILayout.BeginScrollView(_scroll);
            if (_tab == 0) DrawCharacter();
            else if (_tab == 1) DrawSettings();
            else ExtraTabs[_tab - 2].Draw();
            GUILayout.EndScrollView();
            if (GUILayout.Button("Close")) { _shown = false; _toggle?.Toggled.OnNext(false); }
            GUI.DragWindow();
        }

        /// <summary>The first selected character's controller, or null.</summary>
        public static SquishController? Selected() => StudioAPI.GetSelectedControllers<SquishController>().FirstOrDefault();

        private static void DrawCharacter()
        {
            var c = Selected();
            if (c == null) { GUILayout.Label("Select a character in the Studio workspace."); return; }
            GUILayout.Label(c.ChaControl.fileParam.fullname, GUI.skin.box);
            c.SquishEnabled = GUILayout.Toggle(c.SquishEnabled, " Bust squish on this character");
            GUILayout.Space(6f);
            GUILayout.Label("Hand gap: extra distance the skin and the clothing keep from each hand, on top of the global " +
                "skin thickness. Raise it where a hand sinks into the breast or lies under the clothing. Saved with the scene.");
            c.HandGapLeftMm = Slider("Left hand mm", c.HandGapLeftMm, 0f, SquishController.MaxHandGapMm, 0f);
            c.HandGapRightMm = Slider("Right hand mm", c.HandGapRightMm, 0f, SquishController.MaxHandGapMm, 0f);
        }

        /// <summary>A labelled slider with its value and a reset button; returns the new value (unchanged if untouched).</summary>
        public static float Slider(string label, float value, float min, float max, float reset)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, GUILayout.Width(150f));
            float v = GUILayout.HorizontalSlider(value, min, max, GUILayout.ExpandWidth(true));
            GUILayout.Label(v.ToString("0.0"), GUILayout.Width(36f));
            if (GUILayout.Button("↺", GUILayout.Width(24f))) v = reset;
            GUILayout.EndHorizontal();
            return Mathf.Abs(v - value) > 1e-4f ? v : value;
        }

        private void DrawSettings()
        {
            var cfg = Plugin.Instance.Config;
            foreach (var section in cfg.Keys.Select(k => k.Section).Distinct().Where(s => s != WindowSection))
            {
                GUILayout.Label(section, GUI.skin.box);
                foreach (var kv in cfg.Where(kv => kv.Key.Section == section))
                    DrawEntry(kv.Value);
            }
        }

        private void DrawEntry(ConfigEntryBase e)
        {
            string tip = e.Description?.Description ?? "";
            if (e is ConfigEntry<bool> b)
            {
                bool v = GUILayout.Toggle(b.Value, new GUIContent(" " + e.Definition.Key, tip));
                if (v != b.Value) b.Value = v;
                return;
            }
            if (e is ConfigEntry<float> f && e.Description?.AcceptableValues is AcceptableValueRange<float> fr)
            {
                float v = Slider(e.Definition.Key, f.Value, fr.MinValue, fr.MaxValue, (float)e.DefaultValue);
                if (v != f.Value) f.Value = v;
                return;
            }
            if (e is ConfigEntry<int> i)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label(new GUIContent(e.Definition.Key, tip), GUILayout.Width(150f));
                if (!_fieldText.TryGetValue(e, out var text)) text = i.Value.ToString();
                text = GUILayout.TextField(text);
                _fieldText[e] = text;
                if (int.TryParse(text, out int n) && n != i.Value) i.Value = n;
                GUILayout.EndHorizontal();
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
