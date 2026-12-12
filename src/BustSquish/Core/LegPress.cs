namespace BustSquish.Core
{
    /// <summary>Which legs press which thigh: a leg never presses its own thigh (it is that thigh); a character's other
    /// leg only with "Legs press each other"; another character's legs always.</summary>
    public static class LegPress
    {
        /// <param name="sameCharacter">The leg belongs to the character whose thigh it is.</param>
        /// <param name="legSide">0 left, 1 right leg.</param>
        /// <param name="areaSide">0 left, 1 right thigh.</param>
        public static bool Presses(bool sameCharacter, int legSide, int areaSide, bool legsPressEachOther)
            => !sameCharacter || (legsPressEachOther && legSide != areaSide);
    }
}
