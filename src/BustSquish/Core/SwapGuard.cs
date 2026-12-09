using System.Collections.Generic;

namespace BustSquish.Core
{
    /// <summary>Stops a character from rebuilding forever when something keeps replacing its body mesh (another plugin
    /// fighting over it): more than <c>maxSwaps</c> swaps within <c>windowSeconds</c> → stand down until reset.</summary>
    public sealed class SwapGuard
    {
        private readonly int _max;
        private readonly float _window;
        private readonly Queue<float> _times = new Queue<float>();

        public SwapGuard(int maxSwaps = 3, float windowSeconds = 10f) { _max = maxSwaps; _window = windowSeconds; }

        public bool StoodDown { get; private set; }

        /// <returns>False once the guard stands down.</returns>
        public bool OnSwap(float now)
        {
            if (StoodDown) return false;
            while (_times.Count > 0 && now - _times.Peek() > _window) _times.Dequeue();
            _times.Enqueue(now);
            if (_times.Count > _max) StoodDown = true;
            return !StoodDown;
        }

        public void Reset() { _times.Clear(); StoodDown = false; _last = float.NegativeInfinity; }

        private float _last = float.NegativeInfinity;

        /// <summary>While stood down: the mesh was replaced again.</summary>
        public void StillSwapping(float now) => _last = now;

        /// <summary>A plugin that swaps the mesh a few times while loading and then stops is no war: once stood down and the
        /// mesh stayed put for the whole window, the guard is armed again.</summary>
        /// <returns>True when it re-armed.</returns>
        public bool Rearm(float now)
        {
            if (!StoodDown) return false;
            float since = _last > float.NegativeInfinity ? _last : (_times.Count > 0 ? LastSwap() : now);
            if (now - since <= _window) return false;
            Reset();
            return true;
        }

        private float LastSwap() { float t = float.NegativeInfinity; foreach (var x in _times) t = x; return t; }
    }
}
