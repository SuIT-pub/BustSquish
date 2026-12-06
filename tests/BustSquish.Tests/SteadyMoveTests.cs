using System;
using BustSquish.Core;
using UnityEngine;
using Xunit;

namespace BustSquish.Tests
{
    public class SteadyMoveTests
    {
        private const float Dt = 1f / 30f;
        private static readonly Vector3[] None = { Vector3.zero, Vector3.zero };

        private static Vector3 TurnDeg(float deg) => new Vector3(deg * Mathf.Deg2Rad, 0f, 0f);

        // Promo pose 1: the solver's turn shakes ±0.7° around 10° from frame to frame; the shown turn stays calm.
        [Fact]
        public void ShakingTarget_ShownStaysAtItsMiddle()
        {
            var s = new SteadyMove();
            var rnd = new System.Random(1);
            float lo = float.MaxValue, hi = float.MinValue;
            for (int f = 0; f < 300; f++)
            {
                float deg = 10f + (float)(rnd.NextDouble() * 2.0 - 1.0) * 0.7f;
                s.Follow(new[] { TurnDeg(deg), Vector3.zero }, None, Dt);
                if (f < 150) continue;
                float shown = s.Turn(0).x * Mathf.Rad2Deg;
                lo = Mathf.Min(lo, shown); hi = Mathf.Max(hi, shown);
            }
            Assert.True(hi - lo < 0.2f, $"shown swings {hi - lo:F2}°");
            Assert.InRange((lo + hi) / 2f, 9.5f, 10.5f);
        }

        // An arm sliding in: the target moves 50 mm/s; the shown slide keeps up within a few millimetres.
        [Fact]
        public void MovingTarget_ShownKeepsUp()
        {
            var s = new SteadyMove();
            float x = 0f;
            for (int f = 0; f < 30; f++)
            {
                x += 0.5f * Dt; // world units (100 mm): 50 mm/s
                s.Follow(None, new[] { Vector3.zero, new Vector3(x, 0f, 0f) }, Dt);
            }
            Assert.True(x - s.Slide(1).x < 0.04f, $"lags {(x - s.Slide(1).x) * 100f:F1} mm");
        }

        // A step to a new pose is reached within a second, up to the calm band.
        [Fact]
        public void Step_Reached()
        {
            var s = new SteadyMove();
            for (int f = 0; f < 30; f++) s.Follow(new[] { TurnDeg(8f), Vector3.zero }, None, Dt);
            Assert.InRange(s.Turn(0).x * Mathf.Rad2Deg, 8f - SteadyMove.Calm / SteadyMove.Lever * Mathf.Rad2Deg - 0.1f, 8f);
        }

        // Let go: the shown move ends exactly at zero and settles.
        [Fact]
        public void Release_EndsAtZeroAndSettles()
        {
            var s = new SteadyMove();
            for (int f = 0; f < 60; f++) s.Follow(new[] { TurnDeg(8f), TurnDeg(5f) }, None, Dt);
            for (int f = 0; f < 120; f++) s.Follow(None, None, Dt);
            Assert.Equal(Vector3.zero, s.Turn(0));
            Assert.Equal(Vector3.zero, s.Turn(1));
            Assert.False(s.Active);
            Assert.True(s.Settled);
        }

        // Promo pose 1: the press drops out for a frame now and then and the solver's turn swings 2.5° for a few
        // frames; the shown turn barely follows.
        [Fact]
        public void ShortSwing_BarelyFollowed()
        {
            var s = new SteadyMove();
            for (int f = 0; f < 150; f++) s.Follow(new[] { TurnDeg(10f), Vector3.zero }, None, Dt);
            float before = s.Turn(0).x * Mathf.Rad2Deg, lo = before;
            for (int f = 0; f < 5; f++) { s.Follow(new[] { TurnDeg(7.5f), Vector3.zero }, None, Dt); lo = Mathf.Min(lo, s.Turn(0).x * Mathf.Rad2Deg); }
            for (int f = 0; f < 30; f++) { s.Follow(new[] { TurnDeg(10f), Vector3.zero }, None, Dt); lo = Mathf.Min(lo, s.Turn(0).x * Mathf.Rad2Deg); }
            Assert.True(before - lo < 0.5f, $"shown dipped {before - lo:F2}°");
        }

        [Fact]
        public void SteadyTarget_Settles()
        {
            var s = new SteadyMove();
            for (int f = 0; f < 200; f++) s.Follow(new[] { TurnDeg(8f), Vector3.zero }, None, Dt);
            Assert.True(s.Settled);
        }

        [Fact]
        public void Clear_ResetsAtOnce()
        {
            var s = new SteadyMove();
            for (int f = 0; f < 60; f++) s.Follow(new[] { TurnDeg(8f), Vector3.zero }, None, Dt);
            s.Clear();
            Assert.Equal(Vector3.zero, s.Turn(0));
            Assert.False(s.Active);
        }
    }
}
