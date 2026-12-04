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
    }
}
