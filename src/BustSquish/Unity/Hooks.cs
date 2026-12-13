using AIChara;
using HarmonyLib;
using UnityEngine;

namespace BustSquish.Unity
{
    internal static class Hooks
    {
        public static void Apply() => Harmony.CreateAndPatchAll(typeof(Hooks), Plugin.GUID);

        /// <summary>HS2 rewrites all body normals on a bust size change, into whatever mesh the renderer holds (our clone).</summary>
        [HarmonyPostfix, HarmonyPatch(typeof(BustNormal), nameof(BustNormal.Blend))]
        private static void AfterBlend()
        {
            foreach (var c in Object.FindObjectsOfType<SquishController>()) c.OnGameWroteNormals();
        }

        /// <summary>A pose loaded onto a character thaws her (Freeze): the arms and legs are somewhere else now.</summary>
        [HarmonyPostfix, HarmonyPatch(typeof(Studio.PauseCtrl), nameof(Studio.PauseCtrl.Load))]
        private static void AfterPoseLoad(Studio.OCIChar __0)
        {
            var c = __0?.charInfo != null ? __0.charInfo.GetComponent<SquishController>() : null;
            if (c != null) c.Frozen = false;
        }
    }
}
