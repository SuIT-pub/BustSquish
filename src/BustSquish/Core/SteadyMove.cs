using UnityEngine;

namespace BustSquish.Core
{
    /// <summary>What the breasts show of their give-way (<see cref="BreastMove"/>): the solver's turn and slide, calmed.
    /// Pressed hard, the solver's move shakes from frame to frame (the breast gives way, the press measures less, it comes
    /// back); shown as is, the breast trembles. This follows it like a one-euro filter: small differences are smoothed
    /// heavily and the last millimetre is left alone, large ones (an arm moving, a new pose, letting go) go through
    /// almost at once. The solver itself keeps running underneath. Arrays: left, right.</summary>
    public sealed class SteadyMove
    {
        /// <summary>Lever turning into movement: a turn counts as the movement 100 mm (1 world unit) out from the root.</summary>
        public const float Lever = 1f;
        /// <summary>Smoothing when the difference is small (Hz).</summary>
        public const float MinCutoff = 0.3f;
        /// <summary>How fast the smoothing opens with the difference (Hz per world unit: 20 mm off → 1.9 Hz).</summary>
        public const float Beta = 80f;
        /// <summary>Smoothing of the difference that drives the opening (Hz): slow, so only a difference that lasts
        /// opens it, not the solver jumping for a few frames (a press dropping out for one frame swings the turn 2-3°).</summary>
        public const float DiffCutoff = 0.5f;
        /// <summary>A difference this small is left alone (world units: 2 mm): the breast stands still at its middle.</summary>
        public const float Calm = 0.02f;
        /// <summary>Letting go, the shown move snaps to zero once this close (world units: 0.2 mm).</summary>
        public const float SnapZero = 0.002f;
        private const float Still = 1e-6f;
        /// <summary>Dev: show the solver's move as is.</summary>
        public static bool Off;

        private readonly Vector3[] _turn = new Vector3[2], _slide = new Vector3[2];
        private readonly Vector3[] _diffTurn = new Vector3[2], _diffSlide = new Vector3[2];

        /// <summary>Shown rotation vector of a side's root (axis × radians), in the caller's frame.</summary>
        public Vector3 Turn(int side) => _turn[side];
        /// <summary>Shown slide of a side's root, in the caller's frame.</summary>
        public Vector3 Slide(int side) => _slide[side];
        public bool Active => _turn[0] != Vector3.zero || _turn[1] != Vector3.zero || _slide[0] != Vector3.zero || _slide[1] != Vector3.zero;
        /// <summary>The last Follow changed nothing.</summary>
        public bool Settled { get; private set; } = true;

        /// <summary>Follows the solver's turn and slide for one frame of <paramref name="dt"/> seconds.</summary>
        public void Follow(Vector3[] turn, Vector3[] slide, float dt)
        {
            bool changed = false;
            if (Off)
            {
                for (int s = 0; s < 2; s++) { changed |= _turn[s] != turn[s] || _slide[s] != slide[s]; _turn[s] = turn[s]; _slide[s] = slide[s]; }
                Settled = !changed;
                return;
            }
            for (int s = 0; s < 2; s++)
            {
                var et = (turn[s] - _turn[s]) * Lever;
                var es = slide[s] - _slide[s];
                if (et == Vector3.zero && es == Vector3.zero) { _diffTurn[s] = _diffSlide[s] = Vector3.zero; continue; }
                bool release = turn[s] == Vector3.zero && slide[s] == Vector3.zero;
                float ad = Alpha(DiffCutoff, dt);
                _diffTurn[s] += (et - _diffTurn[s]) * ad;
                _diffSlide[s] += (es - _diffSlide[s]) * ad;
                float diff = Mathf.Sqrt(_diffTurn[s].sqrMagnitude + _diffSlide[s].sqrMagnitude);
                float a = Alpha(MinCutoff + Beta * diff, dt);
                float m = Mathf.Sqrt(et.sqrMagnitude + es.sqrMagnitude);
                // Calm band: the last millimetre is not followed (soft: only what lies beyond it), except letting go.
                float k = release ? a : a * Mathf.Max(m - Calm, 0f) / m;
                var nt = _turn[s] + et * (k / Lever);
                var ns = _slide[s] + es * k;
                if (release && Mathf.Sqrt((nt * Lever).sqrMagnitude + ns.sqrMagnitude) < SnapZero) { nt = ns = Vector3.zero; }
                if ((nt - _turn[s]).sqrMagnitude * Lever * Lever + (ns - _slide[s]).sqrMagnitude > Still * Still) changed = true;
                else if (!(release && nt == Vector3.zero && ns == Vector3.zero)) { nt = _turn[s]; ns = _slide[s]; }
                if (nt != _turn[s] || ns != _slide[s]) changed = true;
                _turn[s] = nt; _slide[s] = ns;
            }
            Settled = !changed;
        }

        private static float Alpha(float cutoff, float dt)
        {
            if (dt <= 0f) return 0f;
            float tau = 1f / (2f * Mathf.PI * cutoff);
            return 1f / (1f + tau / dt);
        }

        public void Clear()
        {
            for (int s = 0; s < 2; s++) _turn[s] = _slide[s] = _diffTurn[s] = _diffSlide[s] = Vector3.zero;
            Settled = true;
        }
    }
}
