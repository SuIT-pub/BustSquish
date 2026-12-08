using UnityEngine;

namespace BustSquish.Unity.Ui
{
    /// <summary>Hover tooltip (as the Pose Browser's): controls call <see cref="Set"/> while hovered; the window draws it
    /// last, after a short delay.</summary>
    internal static class Tooltip
    {
        private static string? _text, _pending;
        private static Rect _target, _pendingTarget;
        private static float _since;
        private static readonly GUIContent _content = new GUIContent();

        public static void Set(Rect target, string? text)
        {
            if (Event.current.type != EventType.Repaint || string.IsNullOrEmpty(text)) return;
            _pending = text;
            _pendingTarget = target;
        }

        /// <param name="clip">The window, in its coordinates.</param>
        public static void DrawActive(Rect clip)
        {
            var e = Event.current;
            if (e.type != EventType.Repaint) return;
            if (_pending == null) { _text = null; return; }
            if (_text != _pending || _target != _pendingTarget)
            {
                _text = _pending;
                _target = _pendingTarget;
                _since = Time.realtimeSinceStartup;
            }
            _pending = null;
            if (Time.realtimeSinceStartup - _since < 0.45f) return;
            var st = Glass.Style(Glass.FontSizeSmall + 1f, false, TextAnchor.UpperLeft, wrap: true);
            float w = Mathf.Min(280f, Glass.TextWidth(_text!, st) + 16f);
            _content.text = _text;
            float h = st.CalcHeight(_content, w - 14f) + 10f;
            float x = Mathf.Clamp(e.mousePosition.x + 12f, clip.x + 2f, clip.xMax - w - 2f);
            float y = e.mousePosition.y + 18f;
            if (y + h > clip.yMax - 2f) y = e.mousePosition.y - h - 6f;
            var r = new Rect(x, y, w, h);
            Glass.Rect(r, new Color(0.06f, 0.065f, 0.08f, 0.96f), 6f);
            Glass.Write(new Rect(r.x + 7f, r.y + 5f, r.width - 14f, r.height - 10f), _text!, st, new Color(0.92f, 0.93f, 0.95f, 1f));
        }
    }
}
