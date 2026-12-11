namespace BustSquish.Core
{
    /// <summary>Rest for a still scene. The skin net solves from where it was last frame and never quite stops: with the
    /// same pose and colliders it keeps creeping or circling by tenths of a millimetre. Once nothing that presses has
    /// moved for <see cref="RestAfter"/> seconds, the dent is taken as final and nothing is solved until an input
    /// changes (pose, colliders, settings) or <see cref="Wake"/> is called.</summary>
    public sealed class StillScene
    {
        public const float RestAfter = 1f;
        /// <summary>Longest frame counted: a frame stalled by a scene load is no still scene.</summary>
        public const float MaxStep = 0.1f;

        private float _still;

        /// <param name="inputsChanged">Pose, colliders or settings changed this frame.</param>
        /// <returns>True when the scene rests: skip the solve.</returns>
        public bool Update(bool inputsChanged, float dt)
        {
            if (inputsChanged) { _still = 0f; return false; }
            bool rest = _still >= RestAfter;
            _still += dt < 0f ? 0f : dt > MaxStep ? MaxStep : dt;
            return rest;
        }

        public void Wake() => _still = 0f;
    }
}
