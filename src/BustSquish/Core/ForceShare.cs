using UnityEngine;

namespace BustSquish.Core
{
    /// <summary>Our share of a breast physics' <c>Force</c>: eased toward a target, limited, and layered on top of
    /// whatever force someone else (HS2PE) set. We never take the value over: if it is not what we wrote last time,
    /// it is the other plugin's new base.</summary>
    public sealed class ForceShare
    {
        private const float Snap = 1e-6f;
        private Vector3 _share, _lastBase, _lastWritten;
        private bool _written;

        public Vector3 Share => _share;
        public bool Active => _written || _share != Vector3.zero;

        public void Ease(Vector3 target, float dt, float pressSpeed, float releaseSpeed, float maxMagnitude)
        {
            float tm = target.magnitude;
            if (tm > maxMagnitude && tm > 0f) target *= maxMagnitude / tm;
            float speed = target.sqrMagnitude > _share.sqrMagnitude ? pressSpeed : releaseSpeed;
            float k = 1f - Mathf.Exp(-speed * dt);
            var next = _share + (target - _share) * k;
            if ((next - target).magnitude < Snap) next = target;
            _share = next;
        }

        /// <returns>The value to write: the current base plus our share.</returns>
        public Vector3 Compose(Vector3 current)
        {
            var b = Base(current);
            var w = b + _share;
            _lastBase = b;
            _lastWritten = w;
            _written = true;
            return w;
        }

        /// <returns>The base again after a physics step that ran with our share; the share is kept for the next step.
        /// A value someone wrote meanwhile is theirs and stays.</returns>
        public Vector3 Restore(Vector3 current)
        {
            var b = Base(current);
            _written = false;
            return b;
        }

        /// <returns>The value to write so that only the base is left; our share is gone.</returns>
        public Vector3 Remove(Vector3 current)
        {
            var b = Base(current);
            _written = false;
            _share = _lastBase = _lastWritten = Vector3.zero;
            return b;
        }

        private Vector3 Base(Vector3 current) =>
            _written && current.x == _lastWritten.x && current.y == _lastWritten.y && current.z == _lastWritten.z
                ? _lastBase
                : current;
    }
}
