using System.Collections.Generic;
using UnityEngine;

namespace BustSquish.Unity.Ui
{
    /// <summary>Scroll area (as the Pose Browser's VirtualScroll): wheel and a draggable thumb, content in a clipped group
    /// whose coordinates start at 0,0; the caller draws at y − offset.</summary>
    internal static class Scroll
    {
        private sealed class State { public float Y, DragOffset; }

        private static readonly Dictionary<string, State> _states = new Dictionary<string, State>();
        private static readonly int ThumbHash = "bs_vscroll".GetHashCode();
        private static (string id, Rect view, float content, int cid) _open;
        public const float BarW = 6f;

        /// <summary>Width left for content (minus the bar when it is needed).</summary>
        public static float ContentWidth(Rect view, float contentHeight) => contentHeight > view.height ? view.width - BarW - 4f : view.width;

        /// <summary>Starts the clipped area; returns the scroll offset.</summary>
        public static float Begin(Rect view, string id, float contentHeight)
        {
            if (!_states.TryGetValue(id, out var s)) _states[id] = s = new State();
            float max = Mathf.Max(0f, contentHeight - view.height);
            var e = Event.current;
            if (e.type == EventType.ScrollWheel && view.Contains(e.mousePosition)) { s.Y += e.delta.y * 30f; e.Use(); }
            s.Y = Mathf.Clamp(s.Y, 0f, max);
            int cid = GUIUtility.GetControlID(ThumbHash, FocusType.Passive, view);
            _open = (id, view, contentHeight, cid);
            GUI.BeginGroup(view);
            Glass.Clip = new Rect(0f, 0f, view.width, view.height);
            return s.Y;
        }

        public static void End()
        {
            GUI.EndGroup();
            Glass.Clip = new Rect(-1e5f, -1e5f, 2e5f, 2e5f);
            var (id, view, content, cid) = _open;
            if (content <= view.height) return;
            var s = _states[id];
            float max = content - view.height;
            var track = new Rect(view.xMax - BarW, view.y + 2f, BarW, view.height - 4f);
            float thumbH = Mathf.Max(28f, track.height * view.height / content);
            float thumbY = track.y + (track.height - thumbH) * (max > 0 ? s.Y / max : 0f);
            var thumb = new Rect(track.x, thumbY, BarW, thumbH);
            var e = Event.current;
            switch (e.GetTypeForControl(cid))
            {
                case EventType.MouseDown:
                    if (e.button == 0 && track.Contains(e.mousePosition))
                    {
                        GUIUtility.hotControl = cid;
                        s.DragOffset = thumb.Contains(e.mousePosition) ? e.mousePosition.y - thumbY : thumbH * 0.5f;
                        FromThumb(s, e.mousePosition.y - s.DragOffset, track, thumbH, max);
                        e.Use();
                    }
                    break;
                case EventType.MouseDrag:
                    if (GUIUtility.hotControl == cid) { FromThumb(s, e.mousePosition.y - s.DragOffset, track, thumbH, max); e.Use(); }
                    break;
                case EventType.MouseUp:
                    if (GUIUtility.hotControl == cid) { GUIUtility.hotControl = 0; e.Use(); }
                    break;
                case EventType.Repaint:
                    bool hot = GUIUtility.hotControl == cid || track.Contains(e.mousePosition);
                    Glass.Rect(thumb, hot ? Glass.TextDim : Glass.CardHover, BarW * 0.5f);
                    break;
            }
        }

        private static void FromThumb(State s, float top, Rect track, float thumbH, float max) =>
            s.Y = Mathf.Clamp01((top - track.y) / Mathf.Max(1f, track.height - thumbH)) * max;
    }
}
