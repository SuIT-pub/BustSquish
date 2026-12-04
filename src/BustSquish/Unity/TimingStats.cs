namespace BustSquish.Unity
{
    /// <summary>Frame cost of one controller, kept separately for frames with and without work.</summary>
    internal sealed class TimingStats
    {
        private const int N = 120;
        private readonly double[] _busy = new double[N], _idle = new double[N];
        private int _busyN, _idleN, _busyI, _idleI;

        public void Add(double ms, bool busy)
        {
            if (busy) { _busy[_busyI] = ms; _busyI = (_busyI + 1) % N; if (_busyN < N) _busyN++; }
            else { _idle[_idleI] = ms; _idleI = (_idleI + 1) % N; if (_idleN < N) _idleN++; }
        }

        public void Clear() { _busyN = _idleN = _busyI = _idleI = 0; }

        public override string ToString() => $"contact {Fmt(_busy, _busyN)}, idle {Fmt(_idle, _idleN)}";

        private static string Fmt(double[] a, int n)
        {
            if (n == 0) return "n/a";
            double sum = 0, max = 0;
            for (int i = 0; i < n; i++) { sum += a[i]; if (a[i] > max) max = a[i]; }
            return $"mean {sum / n:F3} ms max {max:F3} ms (n {n})";
        }
    }
}
