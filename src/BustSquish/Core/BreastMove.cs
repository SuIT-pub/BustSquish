using UnityEngine;

namespace BustSquish.Core
{
    /// <summary>Each breast as a whole giving way to what presses it, by its root bone (cf_J_Mune00_L/R): mostly turning
    /// about the root, partly sliding over the chest wall; pressed near the base more sliding, near the tip more turning.
    /// The bone moves exactly the skin that belongs to the breast (its weights), the chest stays. The dent is solved on
    /// the moved breast, so Give way is the share of a push the breast moves and the rest is dent.</summary>
    public sealed class BreastMove
    {
        /// <summary>How far the pressed point moves at most (world units: 40 mm); the dent takes the rest.</summary>
        public const float MaxShift = 0.4f;
        /// <summary>Share of a push away from the chest wall that moves the breast (its attachment holds the rest).</summary>
        public const float OffTheWall = 0.3f;
        /// <summary>How far a breast turns at most (radians, 20°); beyond, it slides.</summary>
        public const float MaxTurn = 20f * Mathf.Deg2Rad;
        /// <summary>Share of the movement done by turning, pressed at the base / at the tip (in between by where along
        /// the breast the press sits); the rest slides.</summary>
        public const float RotateAtBase = 0.3f, RotateAtTip = 1f;
        private const float Snap = 1e-5f;

        private readonly Vector3[] _turn = new Vector3[2], _slide = new Vector3[2], _moved = new Vector3[2];
        private readonly float[] _gone = new float[2];

        /// <summary>How long (seconds) a side's contact must be gone before the breast lets go: a lifted breast resting
        /// on a hand touches it only just, and the contact drops out for single frames.</summary>
        public const float ReleaseDelay = 0.2f;

        /// <summary>Rotation vector of the left (0) / right (1) breast's root (axis × radians), in the caller's frame.</summary>
        public Vector3 Turn(int side) => _turn[side];
        /// <summary>Slide of the breast's root, in the caller's frame (world units).</summary>
        public Vector3 Slide(int side) => _slide[side];
        /// <summary>How far the pressed point has moved, in the caller's frame.</summary>
        public Vector3 Moved(int side) => _moved[side];
        public bool Active => _turn[0] != Vector3.zero || _turn[1] != Vector3.zero || _slide[0] != Vector3.zero || _slide[1] != Vector3.zero;
        /// <summary>The last Ease changed nothing.</summary>
        public bool Settled { get; private set; } = true;

        /// <summary>How far the pressed point of each breast is to move: Give way of the contact depth still left on the
        /// moved breast (at rest the breast has moved Give way of the push, the dent holds the rest), along the chest wall,
        /// at most <see cref="MaxShift"/>; a grip's pull (<paramref name="extraL"/>, world units) on top. Where the two
        /// breasts then meet is measured on their shapes (<see cref="MeetOverlap"/>).</summary>
        public static void Targets(Vector3 depthL, Vector3 depthR, Vector3 extraL, Vector3 extraR, Vector3 wallL, Vector3 wallR,
            float giveWay, out Vector3 left, out Vector3 right) =>
            Targets(depthL, depthR, extraL, extraR, wallL, wallR, giveWay, giveWay, out left, out right);

        /// <summary>As above, each breast with its own give way (a garment holds one breast more than the other).</summary>
        public static void Targets(Vector3 depthL, Vector3 depthR, Vector3 extraL, Vector3 extraR, Vector3 wallL, Vector3 wallR,
            float giveWayL, float giveWayR, out Vector3 left, out Vector3 right)
        {
            left = Vector3.ClampMagnitude(BreastPush.AlongChestWall(BreastPush.TargetForce(Held(depthL, wallL), giveWayL, 1f), wallL, OffTheWall), MaxShift)
                + BreastPush.AlongChestWall(extraL, wallL, OffTheWall);
            right = Vector3.ClampMagnitude(BreastPush.AlongChestWall(BreastPush.TargetForce(Held(depthR, wallR), giveWayR, 1f), wallR, OffTheWall), MaxShift)
                + BreastPush.AlongChestWall(extraR, wallR, OffTheWall);
        }

        /// <summary>Friction of a breast pressed onto the chest: the share of the push into the chest holds it, the push
        /// along the chest wall moves it only by what is beyond <see cref="Friction"/> times that.</summary>
        public const float Friction = 0.6f;

        /// <summary>The contact depth with its part along the chest wall cut by the friction of its part into the chest
        /// (<see cref="Friction"/>): an arm pressing the breast flat onto the chest, a little slanted, does not make it
        /// slide out from under the arm.</summary>
        public static Vector3 Held(Vector3 depth, Vector3 wall)
        {
            float d = Vector3.Dot(depth, wall);
            if (d >= 0f) return depth;
            var along = depth - wall * d;
            float t = along.magnitude;
            if (t <= 1e-9f) return depth;
            float keep = Mathf.Max(0f, t - Friction * -d);
            return along * (keep / t) + wall * d;
        }

        /// <summary>Share of each breast's tissue, innermost along the way across, that can meet the other breast.</summary>
        public const float InnerShare = 0.2f;
        /// <summary>Two inner points face each other when they lie this close across the way between the breasts (world
        /// units: 15 mm).</summary>
        public const float FacingReach = 0.15f;

        /// <summary>How far the two breasts would pass into each other when moved as given (turn = rotation vector about
        /// the root, slide), measured on their shapes: their inner sides (<see cref="InnerShare"/> of the tissue, groups
        /// following the breast at least half), point against facing point (within <see cref="FacingReach"/> across
        /// <paramref name="across"/>, the unit way from the left breast to the right), each moved by its own breast's
        /// turn and slide. A gap the breasts already close at rest (meshes touching) does not count, only coming closer.
        /// <paramref name="restPos"/>: the groups where they lie unmoved, <paramref name="restNrm"/> their normals; only
        /// skin facing the other breast (<see cref="MinFacing"/>) meets it, not the skin on the breastbone where both
        /// breasts' tissue joins.</summary>
        public static float MeetOverlap(Vector3[] restPos, Vector3[] restNrm, byte[] side, float[] follow, Vector3 across,
            Vector3 turnL, Vector3 slideL, Vector3 pivotL, Vector3 turnR, Vector3 slideR, Vector3 pivotR) =>
            MeetOverlap(restPos, restNrm, side, follow, across, turnL, slideL, pivotL, turnR, slideR, pivotR, out _, out _);

        /// <param name="pairL">The left group of the deepest overlap (−1 none), <paramref name="pairR"/> the right one.</param>
        public static float MeetOverlap(Vector3[] restPos, Vector3[] restNrm, byte[] side, float[] follow, Vector3 across,
            Vector3 turnL, Vector3 slideL, Vector3 pivotL, Vector3 turnR, Vector3 slideR, Vector3 pivotR, out int pairL, out int pairR)
        {
            pairL = pairR = -1;
            var l = Inner(restPos, restNrm, side, follow, across, 0);
            var r = Inner(restPos, restNrm, side, follow, across, 1);
            float worst = 0f, reach2 = FacingReach * FacingReach;
            // Per left point once (not per pair): where it lies, its normal, how it faces the right breast, how far its
            // breast's move carries it across. Scalar arithmetic in the pair loop (Unity's Mono calls every Vector3
            // operator); the same operations in the same order as the plain Vector3 form.
            int nl = l.Count;
            if (_mfw == null || _mfw.Length < nl) { _mp = new float[nl * 3]; _mn = new float[nl * 3]; _mfw = new float[nl]; _mdp = new float[nl]; }
            var mp = _mp!; var mn = _mn!; var mfw = _mfw; var mdp = _mdp!;
            for (int i = 0; i < nl; i++)
            {
                int p = l[i]; var pp = restPos[p]; var np = restNrm[p];
                mp[i * 3] = pp.x; mp[i * 3 + 1] = pp.y; mp[i * 3 + 2] = pp.z;
                mn[i * 3] = np.x; mn[i * 3 + 1] = np.y; mn[i * 3 + 2] = np.z;
                mfw[i] = FacingWeight(np, across);
                mdp[i] = Vector3.Dot(Vector3.Cross(turnL, pp - pivotL) + slideL, across);
            }
            float ax = across.x, ay = across.y, az = across.z;
            foreach (int q in r)
            {
                var pq = restPos[q];
                var nq = restNrm[q];
                float dq = Vector3.Dot(Vector3.Cross(turnR, pq - pivotR) + slideR, across); // + away from the left breast
                float fwq = -1f; // FacingWeight(nq, -across), once a pair needs it
                for (int i = 0; i < nl; i++)
                {
                    float dx = pq.x - mp[i * 3], dy = pq.y - mp[i * 3 + 1], dz = pq.z - mp[i * 3 + 2];
                    float gap = dx * ax + dy * ay + dz * az;
                    float ex = dx - ax * gap, ey = dy - ay * gap, ez = dz - az * gap;
                    if (ex * ex + ey * ey + ez * ez > reach2) continue;
                    // Two surfaces facing each other, not one skin running through the cleavage from breast to breast;
                    // faded in around the edge so a pair near it does not switch on and off from frame to frame.
                    float nd = mn[i * 3] * nq.x + mn[i * 3 + 1] * nq.y + mn[i * 3 + 2] * nq.z;
                    if (fwq < 0f) fwq = FacingWeight(nq, -across);
                    float w = Mathf.Clamp01((MaxFacingDot + FacingFade - nd) / (2f * FacingFade)) * mfw[i] * fwq;
                    if (w <= 0f) continue;
                    float closer = mdp[i] - dq; // how much nearer the two come
                    float over = (closer - Mathf.Max(gap, 0f)) * w;
                    if (over > worst) { worst = over; pairL = l[i]; pairR = q; }
                }
            }
            return worst;
        }

        /// <summary>A pair meets only with normals at least this much opposed (cosine between them): the two breasts'
        /// surfaces face each other.</summary>
        public const float MaxFacingDot = 0f;
        /// <summary>Scratch for MeetOverlap, per thread (tests run in parallel).</summary>
        [System.ThreadStatic] private static float[]? _mp, _mn, _mfw, _mdp;
        /// <summary>Half the width (cosine) over which the facing limits fade in.</summary>
        public const float FacingFade = 0.2f;

        private static float FacingWeight(Vector3 normal, Vector3 towardsOther) =>
            Mathf.Clamp01((Vector3.Dot(normal, towardsOther) - (MinFacing - 0.5f * FacingFade)) / FacingFade);

        /// <summary>How much an inner point's normal must face the other breast (cosine) to meet it.</summary>
        public const float MinFacing = 0.3f;

        private static System.Collections.Generic.List<int> Inner(Vector3[] pos, Vector3[] nrm, byte[] side, float[] follow, Vector3 across, int which)
        {
            var idx = new System.Collections.Generic.List<int>();
            for (int g = 0; g < pos.Length; g++) if ((side[g] == 0 ? 0 : 1) == which && follow[g] >= 0.5f) idx.Add(g);
            if (idx.Count == 0) return idx;
            float sign = which == 0 ? 1f : -1f; // inner: towards the other breast
            var d = new float[idx.Count];
            for (int i = 0; i < idx.Count; i++) d[i] = sign * Vector3.Dot(pos[idx[i]], across);
            var sorted = (float[])d.Clone();
            System.Array.Sort(sorted);
            float cut = sorted[(int)((1f - InnerShare) * (sorted.Length - 1))];
            var inner = new System.Collections.Generic.List<int>();
            for (int i = 0; i < idx.Count; i++) if (d[i] >= cut && sign * Vector3.Dot(nrm[idx[i]], across) > MinFacing - 0.5f * FacingFade) inner.Add(idx[i]);
            return inner;
        }

        /// <summary>Where along the breast <paramref name="contact"/> presses: 0 at the root, 1 at the tip.</summary>
        public static float Lever(Vector3 contact, Vector3 pivot, Vector3 tip)
        {
            var axis = tip - pivot;
            float l2 = axis.sqrMagnitude;
            return l2 > 1e-12f ? Mathf.Clamp01(Vector3.Dot(contact - pivot, axis) / l2) : 0.5f;
        }

        /// <summary>Splits moving the pressed point <paramref name="contact"/> by <paramref name="moved"/> into a turn of
        /// the breast about its root <paramref name="pivot"/> (rotation vector) and a slide: the turn takes its share
        /// (<see cref="RotateAtBase"/>..<see cref="RotateAtTip"/> by the lever) of the way across the lever arm, at most
        /// <see cref="MaxTurn"/>; the slide the rest, so the pressed point moves exactly <paramref name="moved"/>.</summary>
        public static void Split(Vector3 moved, Vector3 contact, Vector3 pivot, Vector3 tip, out Vector3 turn, out Vector3 slide)
        {
            var r = contact - pivot;
            float r2 = r.sqrMagnitude;
            turn = Vector3.zero;
            if (r2 > 1e-10f)
            {
                float share = Mathf.Lerp(RotateAtBase, RotateAtTip, Lever(contact, pivot, tip));
                var across = moved - r * (Vector3.Dot(moved, r) / r2); // a turn moves the point only across its arm
                turn = Vector3.ClampMagnitude(Vector3.Cross(r, across * share) / r2, MaxTurn);
            }
            slide = moved - Vector3.Cross(turn, r);
        }

        /// <summary>How fast the contact point used for the turn/slide share follows the measured one, per second.</summary>
        public const float ContactSpeed = 4f;

        /// <summary>Follows the measured contact point smoothly (it jumps from frame to frame between fingers and palm, and
        /// the share of turning with it); a fresh contact is taken as it is, none (zero) resets.</summary>
        public static Vector3 FollowContact(Vector3 current, Vector3 measured, float dt)
        {
            if (measured == Vector3.zero) return current; // gone for a frame: keep it (reset by the caller once let go)
            if (current == Vector3.zero) return measured;
            return Vector3.Lerp(current, measured, 1f - Mathf.Exp(-ContactSpeed * dt));
        }

        /// <summary>Pushes a breast's planned move (turn about <paramref name="pivot"/>, slide) back at the point
        /// <paramref name="at"/> by <paramref name="back"/>, as any push there would move it (<see cref="Split"/>: near the
        /// tip mostly by turning, near the base by sliding). Past <see cref="MaxTurn"/> the rest slides.</summary>
        public static void GiveBack(ref Vector3 turn, ref Vector3 slide, Vector3 back, Vector3 at, Vector3 pivot, Vector3 tip)
        {
            Split(back, at, pivot, tip, out var dTurn, out var dSlide);
            var want = turn + dTurn;
            var kept = Vector3.ClampMagnitude(want, MaxTurn);
            slide += dSlide + Vector3.Cross(want - kept, at - pivot);
            turn = kept;
        }

        /// <summary>Moves turn, slide and moved point towards the targets (per second: <paramref name="speed"/> while
        /// pressed, <paramref name="releaseSpeed"/> once a side's target is zero). Arrays: left, right.</summary>
        public void Ease(Vector3[] turn, Vector3[] slide, Vector3[] moved, float dt, float speed, float releaseSpeed)
        {
            bool changed = false;
            LastStep = 0f;
            for (int s = 0; s < 2; s++)
            {
                bool release = turn[s] == Vector3.zero && slide[s] == Vector3.zero && moved[s] == Vector3.zero;
                if (!release) _gone[s] = 0f;
                else if (_moved[s] != Vector3.zero || _turn[s] != Vector3.zero || _slide[s] != Vector3.zero)
                {
                    _gone[s] += dt;
                    if (_gone[s] < ReleaseDelay) { changed = true; continue; } // hold
                }
                float k = 1f - Mathf.Exp(-(release ? releaseSpeed : speed) * dt);
                changed |= Step(ref _turn[s], turn[s], k);
                changed |= Step(ref _slide[s], slide[s], k);
                changed |= Step(ref _moved[s], moved[s], k);
            }
            Settled = !changed;
        }

        /// <summary>Largest change of turn, slide or moved point in the last <see cref="Ease"/> (diagnosis).</summary>
        public static float LastStep;

        private static bool Step(ref Vector3 v, Vector3 target, float k)
        {
            var next = v + (target - v) * k;
            if ((next - target).magnitude < Snap) next = target;
            bool changed = next != v;
#if DEVTOOLS
            float d = (next - v).magnitude; if (d > LastStep) LastStep = d;
#endif
            v = next;
            return changed;
        }

        public void Clear()
        {
            for (int s = 0; s < 2; s++) { _turn[s] = _slide[s] = _moved[s] = Vector3.zero; _gone[s] = 0f; }
            Settled = true;
        }
    }
}
