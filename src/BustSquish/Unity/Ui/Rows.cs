using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace BustSquish.Unity.Ui
{
    /// <summary>Top-to-bottom layout for a tab: rows of the Glass controls, grouped in cards. Each row takes the full width;
    /// <see cref="Y"/> ends below the last one (the content height for the scroll area).</summary>
    internal sealed class Rows
    {
        public const float LabelW = 150f, ValueW = 40f, ResetW = 24f;

        public float X, W, Y;
        private readonly Stack<(string id, float top, float x, float w)> _cards = new Stack<(string, float, float, float)>();
        private static readonly Dictionary<string, float> _cardH = new Dictionary<string, float>();

        public Rows(float x, float y, float w) { X = x; Y = y; W = w; }

        public Rect Next(float h)
        {
            var r = new Rect(X, Y, W, h);
            Y += h + Glass.Gap;
            return r;
        }

        public void Space(float h) => Y += h;

        /// <summary>A card (rounded panel) around the rows up to <see cref="EndCard"/>, with an optional title. Its
        /// background is drawn first at the height the card had last frame.</summary>
        public void BeginCard(string id, string? title = null)
        {
            float h = _cardH.TryGetValue(id, out var last) ? last : 0f;
            Glass.Rect(new Rect(X, Y, W, h), Glass.PanelBg, Glass.RadiusPanel);
            Glass.Outline(new Rect(X, Y, W, h), Glass.Border, Glass.RadiusPanel);
            _cards.Push((id, Y, X, W));
            X += Glass.Pad + 2f; W -= 2f * (Glass.Pad + 2f); Y += Glass.Pad;
            if (title != null) { Glass.Write(Next(18f), title, Glass.Title, Glass.Text); }
        }

        public void EndCard()
        {
            var (id, top, x, w) = _cards.Pop();
            Y += Glass.Pad - Glass.Gap;
            _cardH[id] = Y - top;
            X = x; W = w;
            Y += Glass.Gap + 2f;
        }

        /// <summary>Wrapped explanatory text.</summary>
        public void Paragraph(string text, bool dim = true)
        {
            var st = Glass.Style(Glass.FontSize - 1f, false, TextAnchor.UpperLeft, wrap: true);
            float h = Glass.TextHeight(text, st, W);
            Glass.Write(Next(h), text, st, dim ? Glass.TextDim : Glass.Text);
        }

        public void Label(string text, string? tooltip = null, bool bold = false)
        {
            var r = Next(Glass.RowH - 4f);
            Glass.Write(r, text, bold ? Glass.Title : Glass.Body, Glass.Text);
            if (Glass.Hover(r)) Tooltip.Set(r, tooltip);
        }

        public bool Switch(string label, bool value, string? tooltip) => Widgets.Switch(Next(Glass.RowH), label, value, tooltip);

        public bool Button(string label, string? tooltip = null, bool primary = false) =>
            Widgets.Button(Next(Glass.RowH), label, tooltip, primary);

        /// <summary>Label, slider, value and a reset button; returns the new value (unchanged if untouched).</summary>
        public float Slider(string label, float value, float min, float max, float reset, string? tooltip, string format = "0.0")
        {
            var r = Next(Glass.RowH);
            var lab = new Rect(r.x, r.y, LabelW, r.height);
            var res = new Rect(r.xMax - ResetW, r.y + 2f, ResetW, r.height - 4f);
            var val = new Rect(res.x - 4f - ValueW, r.y, ValueW, r.height);
            var sl = new Rect(lab.xMax + 4f, r.y, val.x - 8f - lab.xMax - 4f, r.height);
            Glass.Write(lab, label, Glass.Body, Glass.Text);
            float v = Widgets.Slider(sl, value, min, max);
            Glass.Write(val, v.ToString(format, CultureInfo.InvariantCulture), Glass.Style(Glass.FontSize, false, TextAnchor.MiddleRight), Glass.TextDim);
            if (Widgets.Button(res, "↺", "Back to " + reset.ToString(format, CultureInfo.InvariantCulture), ghost: true)) v = reset;
            if (Glass.Hover(new Rect(r.x, r.y, res.x - r.x, r.height))) Tooltip.Set(r, tooltip);
            return Mathf.Abs(v - value) > 1e-4f ? v : value;
        }

        /// <summary>The picker whose list is open (one at a time), or null.</summary>
        public static string? OpenPicker;

        /// <summary>Label and the current choice; a click opens the list of <paramref name="options"/> below it, picking one
        /// closes it. Returns the picked index (<paramref name="selected"/> while nothing is picked).</summary>
        public int Picker(string label, string id, string[] options, int selected, string? tooltip) =>
            Picker(label, id, options, selected, tooltip, 0, out _);

        /// <summary>A picker that leaves room for <paramref name="icons"/> icon buttons at the right of its row
        /// (<see cref="IconAt"/> places them).</summary>
        public int Picker(string label, string id, string[] options, int selected, string? tooltip, int icons, out Rect row)
        {
            var r = Next(Glass.RowH);
            row = r;
            float right = r.xMax - IconsWidth(icons);
            var lab = new Rect(r.x, r.y, LabelW, r.height);
            Glass.Write(lab, label, Glass.Body, Glass.Text);
            if (Glass.Hover(lab)) Tooltip.Set(r, tooltip);
            bool open = OpenPicker == id;
            string shown = selected >= 0 && selected < options.Length ? options[selected] : "";
            if (Widgets.Button(new Rect(lab.xMax + 4f, r.y + 1f, right - lab.xMax - 4f, r.height - 2f), shown + (open ? "  ▴" : "  ▾"), tooltip))
                OpenPicker = open ? null : id;
            if (!open) return selected;
            int result = selected;
            for (int i = 0; i < options.Length; i++)
            {
                var o = Next(Glass.RowH - 4f);
                var b = new Rect(lab.xMax + 4f, o.y, right - lab.xMax - 4f, o.height);
                if (i == selected && Event.current.type == EventType.Repaint) Glass.Rect(b, Glass.CardHover, Glass.RadiusChip);
                if (Widgets.Button(b, options[i], null, ghost: i != selected)) { result = i; OpenPicker = null; }
            }
            return result;
        }

        /// <summary>Buttons side by side in one row; returns the index of the one clicked, or -1.</summary>
        public int Buttons(params string[] labels)
        {
            var r = Next(Glass.RowH);
            float w = (r.width - Glass.Gap * (labels.Length - 1)) / labels.Length;
            int hit = -1;
            for (int i = 0; i < labels.Length; i++)
                if (Widgets.Button(new Rect(r.x + i * (w + Glass.Gap), r.y, w, r.height), labels[i])) hit = i;
            return hit;
        }

        /// <summary>Label and a text field; returns the field's text.</summary>
        public string Field(string label, string id, string text, string? tooltip) => Field(label, id, text, tooltip, 0f, out _);

        /// <summary>A text field that leaves <paramref name="rightW"/> free at the right of its row.</summary>
        public string Field(string label, string id, string text, string? tooltip, float rightW, out Rect row)
        {
            var r = Next(Glass.RowH);
            row = r;
            var lab = new Rect(r.x, r.y, LabelW, r.height);
            Glass.Write(lab, label, Glass.Body, Glass.Text);
            if (Glass.Hover(lab)) Tooltip.Set(r, tooltip);
            float right = rightW > 0f ? r.xMax - rightW - 4f : r.xMax;
            return Widgets.TextField(new Rect(lab.xMax + 4f, r.y + 1f, right - lab.xMax - 4f, r.height - 2f), id, text, tooltip);
        }

        public const float IconW = 24f;

        /// <summary>Room <paramref name="n"/> icon buttons take at a row's right (with the gap before them).</summary>
        public static float IconsWidth(int n) => n <= 0 ? 0f : n * IconW + n * 4f;

        /// <summary>Icon button <paramref name="i"/> of <paramref name="n"/> at the right of a row.</summary>
        public static Rect IconAt(Rect row, int i, int n) =>
            new Rect(row.xMax - IconsWidth(n) + 4f + i * (IconW + 4f), row.y + 1f, IconW, row.height - 2f);
    }
}
