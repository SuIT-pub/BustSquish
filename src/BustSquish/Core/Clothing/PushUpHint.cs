namespace BustSquish.Clothing
{
    /// <summary>Whether to suggest the "Push-up" garment preset for a worn garment: PushUpAI pushes it up (its bra data for
    /// the bra slot 2, its top data for the top slot 0) and the user has set nothing of their own for it.</summary>
    public static class PushUpHint
    {
        public const int TopSlot = 0, BraSlot = 2;

        public static bool Suggest(int slot, bool braPushUp, bool topPushUp, bool ownSetting)
            => !ownSetting && ((slot == BraSlot && braPushUp) || (slot == TopSlot && topPushUp));
    }
}
