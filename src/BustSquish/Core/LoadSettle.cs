namespace BustSquish.Core
{
    /// <summary>A freshly loaded character is left alone for a few seconds. During a scene load the game and other
    /// plugins re-make garment and body meshes (copying whatever they hold, our dent included) and the character goes
    /// through states it does not keep (HS2ClothesFit applies its fit 6 s after a reload); garments bound in such a
    /// state are bound wrongly for good (cups pulled into the breast, torn fabric).</summary>
    public static class LoadSettle
    {
        public const float Seconds = 8f;

        /// <param name="now">Real time now (s).</param>
        /// <param name="sceneLoaded">Real time of the last scene load (s).</param>
        /// <param name="reloaded">Real time the character was last (re)loaded (s).</param>
        /// <param name="loading">A load is in progress.</param>
        public static bool Waiting(float now, float sceneLoaded, float reloaded, bool loading)
            => loading || now - (sceneLoaded > reloaded ? sceneLoaded : reloaded) < Seconds;
    }
}
