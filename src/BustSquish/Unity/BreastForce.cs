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
        /// <summary>Dev: last target per side and the chest forward used.</summary>
        public readonly Vector3[] LastTarget = new Vector3[2];
        public Vector3 LastChestForward;
        /// <summary>Share of a push away from the chest wall that moves the breast (its attachment holds the rest).</summary>
        public const float OffTheWall = 0.3f;
        /// <summary>How far contacts pressing into a breast may move it (world units: 30 mm).</summary>
        public const float MaxMove = 0.3f;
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

        /// <param name="extraL">Further force for the left breast (grip), already in force units.</param>
        /// <param name="depthL">How deep the contacts sit in the left breast (see <see cref="BreastPush.Depth"/>).</param>
        /// <param name="wallL">Chest wall normal at the left breast's base: the breast slides along the wall (see
        /// <see cref="BreastPush.AlongChestWall"/>).</param>
        /// <param name="inwardL">Unit way from the left breast towards the right one along the chest wall (zero: not
        /// known): the breasts meet along these ways (see <see cref="BreastPush.BreastsMeet"/>).</param>
        /// <param name="room">Gap between the breasts at rest, without our shares (world units).</param>
        public void Update(ChaControl cha, Vector3 depthL, Vector3 depthR, Vector3 extraL, Vector3 extraR,
            Vector3 wallL, Vector3 wallR, Vector3 inwardL, Vector3 inwardR, float room, float dt, Settings cfg, SquishParams p, float giveWay)
        {
            float k = cfg.BreastSpring;
            float max = k * 2f * p.MaxDepth;
            Settled = true;
            var targets = new Vector3[2];
            var runs = new bool[2];
            for (int side = 0; side < 2; side++)
            {
                var db = Physics(cha, side);
                if (_db[side] != null && _db[side] != db) Remove(side); // physics replaced (reload)
                _db[side] = db;
                runs[side] = Runs(db);
                if (!runs[side]) continue;
                // Up to twice MaxMove before the breasts meet: a push into the other breast moves both, each its half.
                var press = Vector3.ClampMagnitude(BreastPush.TargetForce(side == 0 ? depthL : depthR, giveWay, k), 2f * k * MaxMove);
                targets[side] = BreastPush.AlongChestWall(press, side == 0 ? wallL : wallR, OffTheWall);
            }
            // The breasts cannot pass into each other: one pushed into the other takes it along, two pushed together meet.
            if (runs[0] && runs[1]) BreastPush.BreastsMeet(ref targets[0], ref targets[1], inwardL, inwardR, k * room);
            for (int side = 0; side < 2; side++)
            {
                if (!runs[side]) continue;
                // Pressed in, the breast moves at most MaxMove (a forearm posed 56 mm deep under it lifted it to the collar
                // bone); the dent takes the rest. A grip's pull comes on top.
                targets[side] = Vector3.ClampMagnitude(targets[side], k * MaxMove)
                    + BreastPush.AlongChestWall(side == 0 ? extraL : extraR, side == 0 ? wallL : wallR, OffTheWall);
            }
            LastChestForward = wallR;
            for (int side = 0; side < 2; side++)
            {
                var share = _share[side];
                if (!runs[side])
                {
                    if (share.Active) Remove(side);
                    continue;
                }
                var target = targets[side];
                LastTarget[side] = target;
                var before = share.Share;
                // Symmetric and calm while in contact (a lagging loop must not ring); faster release once nothing touches.
                float speed = target == Vector3.zero ? p.ReleaseSpeed : BreastPush.LoopSpeed(cfg.ForceSpeed, giveWay);
                share.Ease(target, dt, speed, speed, max);
                if (share.Share != before) Settled = false;
                if (share.Share == Vector3.zero) { Remove(side); continue; }
                Live[_db[side]!] = share;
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
        /// <summary>Dev: called right before a breast physics step.</summary>
        internal static System.Action<DynamicBone_Ver02>? PreStep;

        [HarmonyPatch(typeof(DynamicBone_Ver02), "LateUpdate")]
        internal static class StepPatch
        {
            private static void Prefix(DynamicBone_Ver02 __instance, out ForceShare? __state)
            {
                __state = null;
                PreStep?.Invoke(__instance);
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
