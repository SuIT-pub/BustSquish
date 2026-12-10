using BustSquish.Core;
using UnityEngine;
using Xunit;

namespace BustSquish.Tests
{
    /// <summary>MeetOverlap was rewritten for speed (per-point terms out of the pair loop, scalar arithmetic): it must give
    /// bit for bit what the straightforward version gives.</summary>
    public class MeetOverlapExactTests
    {
        [Theory]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(3)]
        [InlineData(7)]
        [InlineData(5)]
        public void FastMeetOverlap_MatchesTheReference(int seed)
        {
            var rnd = new System.Random(seed);
            float R(double lo, double hi) => (float)(lo + rnd.NextDouble() * (hi - lo));
            int n = 600;
            var pos = new Vector3[n]; var nrm = new Vector3[n]; var side = new byte[n]; var follow = new float[n];
            for (int i = 0; i < n; i++)
            {
                side[i] = (byte)(i % 2);
                float sx = side[i] == 0 ? -1f : 1f;
                pos[i] = new Vector3(sx * R(0.02, 0.9), R(-0.6, 0.6), R(-0.3, 0.6));
                nrm[i] = new Vector3(R(-1, 1), R(-1, 1), R(-1, 1)).normalized;
                follow[i] = R(0, 1);
            }
            var across = new Vector3(1f, R(-0.1, 0.1), R(-0.1, 0.1)).normalized;
            var tL = new Vector3(R(-0.3, 0.3), R(-0.3, 0.3), R(-0.3, 0.3)); var sL = new Vector3(R(-0.1, 0.3), R(-0.1, 0.1), R(-0.1, 0.1));
            var tR = new Vector3(R(-0.3, 0.3), R(-0.3, 0.3), R(-0.3, 0.3)); var sR = new Vector3(R(-0.3, 0.1), R(-0.1, 0.1), R(-0.1, 0.1));
            var pL = new Vector3(-0.8f, 0f, -0.2f); var pR = new Vector3(0.8f, 0f, -0.2f);

            float fast = BreastMove.MeetOverlap(pos, nrm, side, follow, across, tL, sL, pL, tR, sR, pR, out int fl, out int fr);
            float slow = Reference(pos, nrm, side, follow, across, tL, sL, pL, tR, sR, pR, out int rl, out int rr);
            Assert.True(slow > 0f, "the case must have an overlap");
            Assert.Equal(slow, fast);
            Assert.Equal(rl, fl);
            Assert.Equal(rr, fr);
        }

        /// <summary>The version before the speed-up, kept as the reference.</summary>
        private static float Reference(Vector3[] restPos, Vector3[] restNrm, byte[] side, float[] follow, Vector3 across,
            Vector3 turnL, Vector3 slideL, Vector3 pivotL, Vector3 turnR, Vector3 slideR, Vector3 pivotR, out int pairL, out int pairR)
        {
            pairL = pairR = -1;
            var l = Inner(restPos, restNrm, side, follow, across, 0);
            var r = Inner(restPos, restNrm, side, follow, across, 1);
            float worst = 0f, reach2 = BreastMove.FacingReach * BreastMove.FacingReach;
            foreach (int q in r)
            {
                var pq = restPos[q];
                float dq = Vector3.Dot(Vector3.Cross(turnR, pq - pivotR) + slideR, across);
                foreach (int p in l)
                {
                    var pp = restPos[p];
                    var d = pq - pp;
                    float gap = Vector3.Dot(d, across);
                    if ((d - across * gap).sqrMagnitude > reach2) continue;
                    float w = Mathf.Clamp01((BreastMove.MaxFacingDot + BreastMove.FacingFade - Vector3.Dot(restNrm[p], restNrm[q])) / (2f * BreastMove.FacingFade))
                        * FacingWeight(restNrm[p], across) * FacingWeight(restNrm[q], -across);
                    if (w <= 0f) continue;
                    float dp = Vector3.Dot(Vector3.Cross(turnL, pp - pivotL) + slideL, across);
                    float closer = dp - dq;
                    float over = (closer - Mathf.Max(gap, 0f)) * w;
                    if (over > worst) { worst = over; pairL = p; pairR = q; }
                }
            }
            return worst;
        }

        private static float FacingWeight(Vector3 normal, Vector3 towardsOther) =>
            Mathf.Clamp01((Vector3.Dot(normal, towardsOther) - (BreastMove.MinFacing - 0.5f * BreastMove.FacingFade)) / BreastMove.FacingFade);

        private static System.Collections.Generic.List<int> Inner(Vector3[] pos, Vector3[] nrm, byte[] side, float[] follow, Vector3 across, int which)
        {
            var idx = new System.Collections.Generic.List<int>();
            for (int g = 0; g < pos.Length; g++) if ((side[g] == 0 ? 0 : 1) == which && follow[g] >= 0.5f) idx.Add(g);
            if (idx.Count == 0) return idx;
            float sign = which == 0 ? 1f : -1f;
            var d = new float[idx.Count];
            for (int i = 0; i < idx.Count; i++) d[i] = sign * Vector3.Dot(pos[idx[i]], across);
            var sorted = (float[])d.Clone();
            System.Array.Sort(sorted);
            float cut = sorted[(int)((1f - BreastMove.InnerShare) * (sorted.Length - 1))];
            var inner = new System.Collections.Generic.List<int>();
            for (int i = 0; i < idx.Count; i++) if (d[i] >= cut && sign * Vector3.Dot(nrm[idx[i]], across) > BreastMove.MinFacing - 0.5f * BreastMove.FacingFade) inner.Add(idx[i]);
            return inner;
        }
    }
}
