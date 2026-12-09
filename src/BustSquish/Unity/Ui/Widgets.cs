using UnityEngine;

namespace BustSquish.Unity.Ui
{
    /// <summary>Controls in the Glass look (after the Pose Browser's kit). Rect based.</summary>
    internal static class Widgets
    {
        private static readonly int ButtonHash = "bs_btn".GetHashCode();
        private static readonly int SliderHash = "bs_slider".GetHashCode();

        /// <summary>Press and release inside <paramref name="r"/>.</summary>
        public static bool Clicked(Rect r)
        {
            int id = GUIUtility.GetControlID(ButtonHash, FocusType.Passive, r);
            var e = Event.current;
            switch (e.GetTypeForControl(id))
            {
                case EventType.MouseDown:
                    if (e.button == 0 && r.Contains(e.mousePosition) && Glass.Clip.Contains(e.mousePosition)) { GUIUtility.hotControl = id; e.Use(); }
                    break;
                case EventType.MouseUp:
                    if (GUIUtility.hotControl == id && e.button == 0) { GUIUtility.hotControl = 0; e.Use(); return r.Contains(e.mousePosition); }
                    break;
            }
            return false;
        }

        public static bool Button(Rect r, string label, string? tooltip = null, bool primary = false, bool ghost = false)
        {
            bool hover = Glass.Hover(r);
            if (Event.current.type == EventType.Repaint)
            {
                Color bg = primary ? Glass.Accent : ghost ? (hover ? Glass.CardBg : Color.clear) : hover ? Glass.CardHover : Glass.CardBg;
                if (primary && hover) bg = Color.Lerp(bg, Color.white, 0.12f);
                Glass.Rect(r, bg, Glass.RadiusChip);
                var st = Glass.Style(Glass.FontSize, primary, TextAnchor.MiddleCenter);
                Glass.Write(r, label, st, primary ? Glass.AccentText : hover || !ghost ? Glass.Text : Glass.TextDim);
            }
            if (hover) Tooltip.Set(r, tooltip);
            return Clicked(r);
        }

        /// <summary>On/off pill switch with a label after it; returns the new value.</summary>
        public static bool Switch(Rect r, string label, bool value, string? tooltip = null)
        {
            bool hover = Glass.Hover(r);
            if (Event.current.type == EventType.Repaint)
            {
                var track = new Rect(r.x, r.center.y - 8f, 28f, 16f);
                Glass.Rect(track, value ? Glass.Accent : hover ? Glass.CardHover : Glass.CardBg, 8f);
                const float k = 12f;
                var knob = new Rect(value ? track.xMax - k - 2f : track.x + 2f, track.center.y - k * 0.5f, k, k);
                Glass.Rect(knob, value ? Glass.AccentText : Glass.Text, k * 0.5f);
                Glass.Write(new Rect(track.xMax + 8f, r.y, r.width - track.width - 8f, r.height), label, Glass.Body, Glass.Text);
            }
            if (hover) Tooltip.Set(r, tooltip);
            return Clicked(r) ? !value : value;
        }

        public static float Slider(Rect r, float value, float min, float max)
        {
            int id = GUIUtility.GetControlID(SliderHash, FocusType.Passive, r);
            var e = Event.current;
            float t = max > min ? Mathf.Clamp01((value - min) / (max - min)) : 0f;
            switch (e.GetTypeForControl(id))
            {
                case EventType.MouseDown:
                    if (e.button == 0 && r.Contains(e.mousePosition) && Glass.Clip.Contains(e.mousePosition))
                    {
                        GUIUtility.hotControl = id; e.Use();
                        value = Pick(r, e.mousePosition.x, min, max); GUI.changed = true;
                    }
                    break;
                case EventType.MouseDrag:
                    if (GUIUtility.hotControl == id) { e.Use(); value = Pick(r, e.mousePosition.x, min, max); GUI.changed = true; }
                    break;
                case EventType.MouseUp:
                    if (GUIUtility.hotControl == id) { GUIUtility.hotControl = 0; e.Use(); }
                    break;
                case EventType.Repaint:
                    const float h = 4f;
                    var track = new Rect(r.x, r.center.y - h * 0.5f, r.width, h);
                    Glass.Rect(track, Glass.CardBg, h * 0.5f);
                    Glass.Rect(new Rect(track.x, track.y, track.width * t, h), Glass.Accent, h * 0.5f);
                    const float k = 12f;
                    bool hot = GUIUtility.hotControl == id || Glass.Hover(r);
                    Glass.Rect(new Rect(track.x + track.width * t - k * 0.5f, r.center.y - k * 0.5f, k, k), hot ? Color.white : Glass.Text, k * 0.5f);
                    break;
            }
            return value;
        }

        private static float Pick(Rect r, float x, float min, float max) =>
            min + Mathf.Clamp01((x - r.x) / Mathf.Max(1f, r.width)) * (max - min);

        /// <summary>Segmented control; returns the selected index.</summary>
        public static int Tabs(Rect r, string[] labels, int selected)
        {
            if (labels.Length == 0) return selected;
            Glass.Rect(r, Glass.FieldBg, Glass.RadiusChip);
            float w = r.width / labels.Length;
            int result = selected;
            for (int i = 0; i < labels.Length; i++)
            {
                var c = new Rect(r.x + i * w, r.y, w, r.height);
                bool on = i == selected, hover = Glass.Hover(c);
                if (Event.current.type == EventType.Repaint)
                {
                    if (on) Glass.Rect(new Rect(c.x + 2f, c.y + 2f, c.width - 4f, c.height - 4f), Glass.CardHover, Glass.RadiusChip);
                    var st = Glass.Style(Glass.FontSize, on, TextAnchor.MiddleCenter);
                    Glass.Write(c, labels[i], st, on || hover ? Glass.Text : Glass.TextDim);
                }
                if (Clicked(c)) result = i;
            }
            return result;
        }

        public static string TextField(Rect r, string id, string value, string? tooltip = null)
        {
            bool focused = GUI.GetNameOfFocusedControl() == id;
            if (Event.current.type == EventType.Repaint)
            {
                Glass.Rect(r, Glass.FieldBg, 8f);
                if (focused) Glass.Outline(r, Glass.Accent, 8f);
            }
            if (Glass.Hover(r)) Tooltip.Set(r, tooltip);
            GUI.SetNextControlName(id);
            return GUI.TextField(r, value ?? "", Glass.FieldStyle);
        }
    }
}
