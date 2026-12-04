using KKAPI.Studio;
using KKAPI.Studio.UI;
using Studio;
using UniRx;

namespace BustSquish.Unity
{
    /// <summary>"Bust squish" switch in Studio's Chara > Current State (per character, saved with the scene).</summary>
    internal static class StudioUi
    {
        public static void Register()
        {
            if (!StudioAPI.InsideStudio) return;
            var toggle = new CurrentStateCategorySwitch("Bust squish", oci => Controller(oci)?.SquishEnabled ?? true);
            toggle.Value.Subscribe(on =>
            {
                foreach (var c in StudioAPI.GetSelectedControllers<SquishController>()) c.SquishEnabled = on;
            });
            StudioAPI.GetOrCreateCurrentStateCategory("BustSquish").AddControl(toggle);
        }

        private static SquishController? Controller(OCIChar oci)
        {
            var cha = oci?.GetChaControl();
            return cha != null ? cha.GetComponent<SquishController>() : null;
        }
    }
}
