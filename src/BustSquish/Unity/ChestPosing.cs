using HarmonyLib;
using Studio;

namespace BustSquish.Unity
{
    /// <summary>Optionally takes Studio's breast posing (FK on the breast group) out of effect: the toggle stays as the
    /// user set it, but the breasts keep their physics and give way, and the FK bones stay off.</summary>
    internal static class ChestPosing
    {
        public static void Apply()
        {
            Harmony.CreateAndPatchAll(typeof(ChestPosing), Plugin.GUID);
            Plugin.Cfg.IgnoreChestPosingChanged += Refresh;
        }

        /// <summary>Breast FK as the user set it (whether or not it takes effect).</summary>
        public static bool SetByUser(OCIChar oci)
        {
            var info = oci.oiCharInfo;
            int i = System.Array.IndexOf(FKCtrl.parts, OIBoneInfo.BoneGroup.Breast);
            return info != null && info.enableFK && i >= 0 && i < info.activeFK.Length && info.activeFK[i];
        }

        /// <summary>Whether breast FK takes effect.</summary>
        public static bool InEffect(OCIChar oci) => !Plugin.Cfg.IgnoreChestPosing && SetByUser(oci);

        [HarmonyPostfix, HarmonyPatch(typeof(OCIChar), nameof(OCIChar.ActiveFK))]
        private static void AfterActiveFK(OCIChar __instance, OIBoneInfo.BoneGroup _group)
        {
            if ((_group & OIBoneInfo.BoneGroup.Breast) != 0 && Plugin.Cfg.IgnoreChestPosing) Suppress(__instance);
        }

        private static void Suppress(OCIChar oci)
        {
            oci.DynamicFKBustL = true;
            oci.DynamicFKBustR = true;
            oci.fkCtrl?.SetEnable(OIBoneInfo.BoneGroup.Breast, false);
            foreach (var b in oci.listBones)
                if ((b.boneGroup & OIBoneInfo.BoneGroup.Breast) != 0) b.active = false;
        }

        /// <summary>The setting changed: suppress or give back the breast posing of every character in the scene.</summary>
        private static void Refresh()
        {
            var studio = Studio.Studio.Instance;
            if (studio == null) return;
            foreach (var o in studio.dicObjectCtrl.Values)
            {
                if (!(o is OCIChar oci)) continue;
                if (Plugin.Cfg.IgnoreChestPosing) Suppress(oci);
                else if (SetByUser(oci)) oci.ActiveFK(OIBoneInfo.BoneGroup.Breast, true, true);
            }
        }
    }
}
