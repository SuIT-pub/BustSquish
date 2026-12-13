using System.Collections.Generic;
using UnityEngine;

namespace BustSquish.Core
{
    /// <summary>The sphere that best fits a set of skin points (algebraic least squares), for a body part seen only from
    /// one side (a butt cheek, a breast).</summary>
    public static class SphereFit
    {
        public const int MinPoints = 8;

        /// <returns>False with fewer than <see cref="MinPoints"/> points or when they lie in a plane (no sphere).</returns>
        public static bool Fit(IReadOnlyList<Vector3> pts, out Vector3 center, out float radius)
        {
            center = Vector3.zero; radius = 0f;
            int n = pts.Count;
            if (n < MinPoints) return false;
            // Around the centroid, for conditioning: |p|² = 2c·p + d, unknowns (cx, cy, cz, d).
            double mx = 0, my = 0, mz = 0;
            for (int i = 0; i < n; i++) { mx += pts[i].x; my += pts[i].y; mz += pts[i].z; }
            mx /= n; my /= n; mz /= n;
            var a = new double[4, 5];
            for (int i = 0; i < n; i++)
            {
                double x = pts[i].x - mx, y = pts[i].y - my, z = pts[i].z - mz;
                double[] row = { 2 * x, 2 * y, 2 * z, 1 };
                double rhs = x * x + y * y + z * z;
                for (int r = 0; r < 4; r++)
                {
                    for (int c = 0; c < 4; c++) a[r, c] += row[r] * row[c];
                    a[r, 4] += row[r] * rhs;
                }
            }
            for (int col = 0; col < 4; col++)
            {
                int piv = col;
                for (int r = col + 1; r < 4; r++) if (System.Math.Abs(a[r, col]) > System.Math.Abs(a[piv, col])) piv = r;
                if (System.Math.Abs(a[piv, col]) < 1e-12) return false;
                if (piv != col) for (int c = 0; c < 5; c++) { var t = a[col, c]; a[col, c] = a[piv, c]; a[piv, c] = t; }
                for (int r = 0; r < 4; r++)
                {
                    if (r == col) continue;
                    double f = a[r, col] / a[col, col];
                    for (int c = col; c < 5; c++) a[r, c] -= f * a[col, c];
                }
            }
            double cx = a[0, 4] / a[0, 0], cy = a[1, 4] / a[1, 1], cz = a[2, 4] / a[2, 2], d = a[3, 4] / a[3, 3];
            double r2 = d + cx * cx + cy * cy + cz * cz;
            if (r2 <= 0) return false;
            center = new Vector3((float)(cx + mx), (float)(cy + my), (float)(cz + mz));
            radius = (float)System.Math.Sqrt(r2);
            return true;
        }
    }
}
