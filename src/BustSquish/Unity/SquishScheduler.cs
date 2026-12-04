using System.Diagnostics;
using UnityEngine;

namespace BustSquish.Unity
{
    /// <summary>Ticks every <see cref="SquishController"/> in LateUpdate after DynamicBone, within a per-frame time
    /// budget: visible characters first, the starting point rotates each frame, nobody waits more than
    /// <see cref="MaxWaitFrames"/>. A character that waits keeps its dent (stored in bind space, it moves with the bones).</summary>
    [DefaultExecutionOrder(30000)]
    internal sealed class SquishScheduler : MonoBehaviour
    {
        public const int MaxWaitFrames = 15;
        private readonly Stopwatch _sw = new Stopwatch();
        private int _rotate;

        private void LateUpdate()
        {
            var all = SquishController.All;
            int n = all.Count;
            if (n == 0) return;
            float budget = Plugin.Cfg.FrameBudgetMs;
            _rotate = (_rotate + 1) % n;
            _sw.Reset(); _sw.Start();
            for (int pass = 0; pass < 2; pass++)
                for (int k = 0; k < n; k++)
                {
                    var c = all[(_rotate + k) % n];
                    if (c == null || !c.isActiveAndEnabled || c.LastTickFrame == Time.frameCount) continue;
                    bool visible = c.Visible;
                    if (pass == 0 != visible) continue;
                    bool overdue = visible && Time.frameCount - c.LastTickFrame > MaxWaitFrames;
                    if (_sw.Elapsed.TotalMilliseconds >= budget && !overdue) continue;
                    c.Tick();
                }
        }
    }
}
