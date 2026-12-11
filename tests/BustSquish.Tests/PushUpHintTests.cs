using BustSquish.Clothing;
using Xunit;

namespace BustSquish.Tests
{
    public class PushUpHintTests
    {
        private const int Top = 0, Bra = 2, Bottom = 1;

        [Fact] public void Bra_WithPushUpOnTheBra_IsSuggested() => Assert.True(PushUpHint.Suggest(Bra, true, false, false));
        [Fact] public void Top_WithPushUpOnTheTop_IsSuggested() => Assert.True(PushUpHint.Suggest(Top, false, true, false));
        [Fact] public void Bra_WithPushUpOnlyOnTheTop_IsNot() => Assert.False(PushUpHint.Suggest(Bra, false, true, false));
        [Fact] public void OtherSlots_NeverAre() => Assert.False(PushUpHint.Suggest(Bottom, true, true, false));
        [Fact] public void AGarmentWithASettingOfTheUsersOwn_IsNot() => Assert.False(PushUpHint.Suggest(Bra, true, true, true));
    }
}
