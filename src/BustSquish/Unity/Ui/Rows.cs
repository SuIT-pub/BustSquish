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

        /// <summary>Label and a text field; returns the field's text.</summary>
        public string Field(string label, string id, string text, string? tooltip)
        {
            var r = Next(Glass.RowH);
            var lab = new Rect(r.x, r.y, LabelW, r.height);
            Glass.Write(lab, label, Glass.Body, Glass.Text);
            if (Glass.Hover(lab)) Tooltip.Set(r, tooltip);
            return Widgets.TextField(new Rect(lab.xMax + 4f, r.y + 1f, r.xMax - lab.xMax - 4f, r.height - 2f), id, text, tooltip);
        }
    }
}
