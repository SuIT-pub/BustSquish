using System.Collections.Generic;
using UnityEngine;

namespace BustSquish.Unity.Ui
{
    /// <summary>The window's look: the Pose Browser's "Glass" style (its StylePresets tokens), drawn with Unity's
    /// border-radius DrawTexture (one draw call per rounded rect, no textures). Rect based, no GUILayout.</summary>
    internal static class Glass
    {
        public static readonly Color WindowBg = Hex(0x1E2433, 0.72f);
        public static readonly Color PanelBg = new Color(1f, 1f, 1f, 0.06f);
        public static readonly Color CardBg = new Color(1f, 1f, 1f, 0.09f);
        public static readonly Color CardHover = new Color(1f, 1f, 1f, 0.15f);
        public static readonly Color FieldBg = new Color(1f, 1f, 1f, 0.08f);
        public static readonly Color Border = new Color(1f, 1f, 1f, 0.12f);
        public static readonly Color Text = Hex(0xEEF1F7);
        public static readonly Color TextDim = Hex(0xAEB6C6);
        public static readonly Color Accent = Hex(0xE0A040);
        public static readonly Color AccentText = Hex(0x15161A);
        public static readonly Color Shadow = new Color(0f, 0f, 0f, 0.35f);
        public const float PanelAlpha = 0.78f;

        public const float RadiusWindow = 16f, RadiusPanel = 14f, RadiusCard = 12f, RadiusChip = 12f;
        public const float Gap = 6f, Pad = 8f, RowH = 24f, HeaderH = 34f;
        public const float FontSize = 12f, FontSizeSmall = 10f, FontSizeTitle = 13f;

        /// <summary>Where the pointer counts (the visible part of a scroll area, in its coordinates); controls outside it
        /// are scrolled away and must not react.</summary>
        public static Rect Clip = new Rect(-1e5f, -1e5f, 2e5f, 2e5f);

        private static Color Hex(int rgb, float a = 1f) =>
            new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, a);

        public static void Rect(Rect r, Color c, float radius)
        {
            if (Event.current.type != EventType.Repaint || c.a <= 0f || r.width <= 0f || r.height <= 0f) return;
            GUI.DrawTexture(r, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, c, 0f, Mathf.Min(radius, Mathf.Min(r.width, r.height) * 0.5f));
        }

        public static void Outline(Rect r, Color c, float radius, float width = 1f)
        {
            if (Event.current.type != EventType.Repaint || c.a <= 0f) return;
            GUI.DrawTexture(r, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, c, width, Mathf.Min(radius, Mathf.Min(r.width, r.height) * 0.5f));
        }

        public static void Line(Rect r, Color c)
        {
            if (Event.current.type != EventType.Repaint || c.a <= 0f) return;
            GUI.DrawTexture(r, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, c, 0f, 0f);
        }

        public static void Write(Rect r, string s, GUIStyle st, Color c)
        {
            if (Event.current.type != EventType.Repaint || string.IsNullOrEmpty(s)) return;
            st.normal.textColor = c;
            GUI.Label(r, s, st);
        }

        private static readonly Dictionary<int, GUIStyle> _styles = new Dictionary<int, GUIStyle>();
        private static readonly GUIContent _content = new GUIContent();

        /// <summary>Label style by size, bold, alignment and wrapping; created once per combination.</summary>
        public static GUIStyle Style(float size, bool bold = false, TextAnchor align = TextAnchor.MiddleLeft, bool wrap = false)
        {
            int px = Mathf.Max(6, Mathf.RoundToInt(size));
            int key = px * 1000 + (bold ? 100 : 0) + (int)align * 2 + (wrap ? 1 : 0);
            if (_styles.TryGetValue(key, out var st)) return st;
            st = new GUIStyle(GUI.skin.label)
            {
                fontSize = px, fontStyle = bold ? FontStyle.Bold : FontStyle.Normal, alignment = align, wordWrap = wrap,
                clipping = TextClipping.Clip, padding = new RectOffset(0, 0, 0, 0), margin = new RectOffset(0, 0, 0, 0), richText = false
            };
            _styles[key] = st;
            return st;
        }

        public static GUIStyle Body => Style(FontSize);
        public static GUIStyle Small => Style(FontSizeSmall);
        public static GUIStyle Title => Style(FontSizeTitle, true);

        public static float TextWidth(string s, GUIStyle st) { _content.text = s; return st.CalcSize(_content).x; }
        public static float TextHeight(string s, GUIStyle st, float width) { _content.text = s; return st.CalcHeight(_content, width); }

        private static GUIStyle? _field;

        public static GUIStyle FieldStyle
        {
            get
            {
                if (_field != null) return _field;
                _field = new GUIStyle(GUI.skin.textField)
                {
                    fontSize = Mathf.RoundToInt(FontSize), alignment = TextAnchor.MiddleLeft,
                    padding = new RectOffset(6, 6, 0, 0), border = new RectOffset(0, 0, 0, 0)
                };
                foreach (var s in new[] { _field.normal, _field.hover, _field.focused, _field.active, _field.onNormal, _field.onFocused })
                {
                    s.background = null;
                    s.textColor = Text;
                }
                return _field;
            }
        }

        /// <summary>Pointer over <paramref name="r"/>, inside the visible area, and no other control dragged.</summary>
        public static bool Hover(Rect r)
        {
            var m = Event.current.mousePosition;
            return r.Contains(m) && Clip.Contains(m) && (GUIUtility.hotControl == 0 || !Input.GetMouseButton(0));
        }
    }
}
