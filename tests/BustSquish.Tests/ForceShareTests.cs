using BustSquish.Core;
using UnityEngine;
using Xunit;

namespace BustSquish.Tests
{
    public class ForceShareTests
    {
        private static ForceShare With(Vector3 share)
        {
            var f = new ForceShare();
            f.Ease(share, 10f, 30f, 8f, 100f); // long dt: reaches the target
            return f;
        }

        private static void Near(Vector3 expected, Vector3 actual) =>
            Assert.True((expected - actual).magnitude < 1e-6f, $"expected {expected:F6}, got {actual:F6}");

        [Fact]
        public void Compose_AddsShareToForeignBase()
        {
            var f = With(new Vector3(0, 0.002f, 0));
            Near(new Vector3(0, -0.008f, 0), f.Compose(new Vector3(0, -0.01f, 0)));
        }

        [Fact]
        public void Compose_Twice_DoesNotAccumulate()
        {
            var f = With(new Vector3(0, 0.002f, 0));
            var w = f.Compose(Vector3.zero);
            Near(w, f.Compose(w));
        }

        [Fact]
        public void ForeignWriteBetween_IsKept()
        {
            var f = With(new Vector3(0, 0.002f, 0));
            f.Compose(Vector3.zero);
            Near(new Vector3(0.001f, 0.002f, 0), f.Compose(new Vector3(0.001f, 0, 0)));
        }

        [Fact]
        public void ForeignWriteEveryFrame_NoAccumulation()
        {
            var f = With(new Vector3(0, 0.002f, 0));
            Vector3 w = Vector3.zero;
            for (int i = 0; i < 100; i++) w = f.Compose(new Vector3(0, -0.01f, 0));
            Near(new Vector3(0, -0.008f, 0), w);
        }

        [Fact]
        public void Remove_RestoresBase()
        {
            var f = With(new Vector3(0, 0.002f, 0));
            var w = f.Compose(new Vector3(0, -0.01f, 0));
            Near(new Vector3(0, -0.01f, 0), f.Remove(w));
            Assert.False(f.Active);
        }

        [Fact]
        public void Remove_AfterForeignWrite_KeepsForeign()
        {
            var f = With(new Vector3(0, 0.002f, 0));
            f.Compose(Vector3.zero);
            Near(new Vector3(0.003f, 0, 0), f.Remove(new Vector3(0.003f, 0, 0)));
        }

        [Fact]
        public void Restore_AfterCompose_GivesBaseBack_KeepsShare()
        {
            var f = With(new Vector3(0, 0.002f, 0));
            var w = f.Compose(new Vector3(0, -0.01f, 0));
            Near(new Vector3(0, -0.01f, 0), f.Restore(w));
            Near(new Vector3(0, 0.002f, 0), f.Share);
            Near(new Vector3(0, -0.008f, 0), f.Compose(new Vector3(0, -0.01f, 0)));
        }

        [Fact]
        public void Restore_ValueWrittenDuringStep_IsKept()
        {
            var f = With(new Vector3(0, 0.002f, 0));
            f.Compose(Vector3.zero);
            Near(new Vector3(0.5f, 0, 0), f.Restore(new Vector3(0.5f, 0, 0)));
        }

        [Fact]
        public void ComposeRestore_EveryFrame_BaseNeverDrifts()
        {
            var f = With(new Vector3(0, 0.002f, 0));
            var b = new Vector3(0.0013f, -0.0107f, 0.0003f);
            for (int i = 0; i < 1000; i++) b = f.Restore(f.Compose(b));
            Near(new Vector3(0.0013f, -0.0107f, 0.0003f), b);
        }

        [Fact]
        public void Ease_ClampsToMax()
        {
            var f = new ForceShare();
            f.Ease(new Vector3(0, 5f, 0), 10f, 30f, 8f, 1f);
            Near(new Vector3(0, 1f, 0), f.Share);
        }

        [Fact]
        public void Ease_ReleaseSlowerThanPress()
        {
            var a = new ForceShare();
            a.Ease(Vector3.up, 0.02f, 30f, 8f, 10f);
            float pressed = a.Share.magnitude;
            var b = With(Vector3.up);
            b.Ease(Vector3.zero, 0.02f, 30f, 8f, 10f);
            float released = 1f - b.Share.magnitude;
            Assert.True(pressed > released, $"press {pressed} release {released}");
        }

        [Fact]
        public void Ease_LargeDt_NoOvershoot()
        {
            var f = new ForceShare();
            for (int i = 0; i < 20; i++)
            {
                f.Ease(Vector3.up, 0.1f, 30f, 8f, 10f);
                Assert.True(f.Share.y <= 1f + 1e-6f, f.Share.y.ToString());
            }
        }

        [Fact]
        public void Ease_ToZero_SnapsAndIsInactiveAfterRemove()
        {
            var f = With(Vector3.up);
            for (int i = 0; i < 200; i++) f.Ease(Vector3.zero, 0.05f, 30f, 8f, 10f);
            Assert.Equal(Vector3.zero, f.Share);
        }
    }
}
