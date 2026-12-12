namespace BustSquish.Core
{
    /// <summary>Whether the breasts have come to rest: the breast bones (moved by the game's breast physics) stayed put
    /// for a few ticks. Garments are bound against the breasts as they are; bound while the breasts still swing (right
    /// after a load, when a crowded scene runs at a few frames per second), a garment keeps a wrong relation to the skin
    /// for good (torn fabric, skin through it). PushUpAI's copies of the breast bones that the garments hang on swing
    /// differently from the body's.</summary>
    public sealed class BreastCalm
    {
        /// <summary>Largest move of a bone between two ticks that still counts as still (mm).</summary>
        public const float StillMm = 0.3f;
        /// <summary>Ticks in a row without a larger move until the breasts count as still.</summary>
        public const int StillTicks = 10;
        /// <summary>Ticks a garment waits for still breasts before it is bound anyway (an animated scene never rests).</summary>
        public const int MaxWaitTicks = 300;

        private float[]? _last;
        private int _still;

        public bool Still => _still >= StillTicks;

        /// <param name="positionsMm">The breast bones' local positions, mm, always in the same order.</param>
        public void Update(float[] positionsMm)
        {
            bool moved = _last == null || _last.Length != positionsMm.Length;
            if (!moved)
                for (int i = 0; i < positionsMm.Length; i++)
                    if (System.Math.Abs(positionsMm[i] - _last![i]) > StillMm) { moved = true; break; }
            _still = moved ? 0 : _still + 1;
            if (_last == null || _last.Length != positionsMm.Length) _last = (float[])positionsMm.Clone();
            else System.Array.Copy(positionsMm, _last, positionsMm.Length);
        }

        /// <summary>How far a bone may rest from where it was when the garments were bound (mm).</summary>
        public const float DriftMm = 2f;

        /// <summary>The breasts rest elsewhere than when the garments were bound: bind them again. Off-screen characters
        /// keep the breast bones where a load left them (the breast physics does not run), still but far off their rest,
        /// and only move back once the camera looks at them.</summary>
        public static bool Drifted(float[] boundMm, float[] nowMm)
        {
            if (boundMm.Length != nowMm.Length) return true;
            for (int i = 0; i < nowMm.Length; i++) if (System.Math.Abs(nowMm[i] - boundMm[i]) > DriftMm) return true;
            return false;
        }

        public static bool MayBind(bool still, int pendingTicks) => still || pendingTicks >= MaxWaitTicks;
    }
}
