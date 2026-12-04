using AIChara;
using BustSquish.Core;
using HarmonyLib;
using UnityEngine;

namespace BustSquish.Unity
{
    /// <summary>Feeds the contact push of each breast into its own physics (<c>DynamicBone_Ver02.Force</c>), so the
    /// whole breast gives way; the dent takes what is left. Our share is layered on top of any force another plugin
    /// (HS2PE) set, and removed again when nothing pushes.</summary>
    internal sealed class BreastForce
    {
        private static readonly AccessTools.FieldRef<DynamicBone_Ver02, float> WeightRef =
            AccessTools.FieldRefAccess<DynamicBone_Ver02, float>("Weight");

        private readonly ForceShare[] _share = { new ForceShare(), new ForceShare() };
        private readonly DynamicBone_Ver02?[] _db = new DynamicBone_Ver02?[2];

        public Vector3 ShareL => _share[0].Share;
        public Vector3 ShareR => _share[1].Share;
        public bool Active => _share[0].Active || _share[1].Active;
        /// <summary>Settled: the shares no longer change.</summary>
        public bool Settled { get; private set; } = true;

        public static DynamicBone_Ver02? Physics(ChaControl cha, int side) =>
            cha.GetDynamicBoneBustAndHip(side == 0 ? ChaControlDefine.DynamicBoneKind.BreastL : ChaControlDefine.DynamicBoneKind.BreastR);

        public static bool Runs(DynamicBone_Ver02? db) =>
            db != null && db.enabled && db.gameObject.activeInHierarchy && WeightRef(db) > 0f;

        /// <summary>Shares to apply, per physics component, during its next step (see <see cref="StepPatch"/>).</summary>
        internal static readonly System.Collections.Generic.Dictionary<DynamicBone_Ver02, ForceShare> Live =
            new System.Collections.Generic.Dictionary<DynamicBone_Ver02, ForceShare>();

        /// <param name="pushL">Area-weighted contact push of the left breast (see <see cref="BreastPush"/>).</param>
        /// <param name="extraL">Further force for the left breast (grip), already in force units.</param>
        /// <param name="maxL">Largest force share allowed for the left breast.</param>
        public void Update(ChaControl cha, Vector3 pushL, Vector3 pushR, Vector3 extraL, Vector3 extraR,
            float maxL, float maxR, float dt, Settings cfg, SquishParams p)
        {
            Settled = true;
            for (int side = 0; side < 2; side++)
            {
                var db = Physics(cha, side);
                if (_db[side] != null && _db[side] != db) Remove(side); // physics replaced (reload)
                _db[side] = db;
                var share = _share[side];
                if (!Runs(db))
                {
                    if (share.Active) Remove(side);
                    continue;
                }
                var target = (side == 0 ? pushL : pushR) * (cfg.GiveWay * cfg.ForceGain) + (side == 0 ? extraL : extraR);
                var before = share.Share;
                share.Ease(target, dt, p.PressSpeed, p.ReleaseSpeed, side == 0 ? maxL : maxR);
                if (share.Share != before) Settled = false;
                if (share.Share == Vector3.zero) { Remove(side); continue; }
                Live[db!] = share;
            }
        }

        /// <summary>Takes our share out of both breasts at once.</summary>
        public void Release()
        {
            Remove(0);
            Remove(1);
            Settled = true;
        }

        private void Remove(int side)
        {
            var db = _db[side];
            if (db != null) Live.Remove(db);
            _share[side].Remove(Vector3.zero);
        }

        /// <summary>Our share is in <c>Force</c> only while the breast's own physics step runs: added right before it,
        /// taken out right after. Everyone else, HS2PE included, only ever sees and writes their own value.</summary>
        [HarmonyPatch(typeof(DynamicBone_Ver02), "LateUpdate")]
        internal static class StepPatch
        {
            private static void Prefix(DynamicBone_Ver02 __instance, out ForceShare? __state)
            {
                __state = null;
                if (Live.Count == 0 || !Live.TryGetValue(__instance, out var share)) return;
                __instance.Force = share.Compose(__instance.Force);
                __state = share;
            }

            private static void Postfix(DynamicBone_Ver02 __instance, ForceShare? __state)
            {
                if (__state != null) __instance.Force = __state.Restore(__instance.Force);
            }
        }
    }
}
