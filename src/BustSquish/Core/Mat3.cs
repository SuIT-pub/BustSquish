using UnityEngine;

namespace BustSquish.Core
{
    /// <summary>Row-major 3×3 matrix. Pure C#: never calls Unity engine code, so it works in tests and on worker data.</summary>
    public struct Mat3
    {
        public float M00, M01, M02, M10, M11, M12, M20, M21, M22;

        public Mat3(float m00, float m01, float m02, float m10, float m11, float m12, float m20, float m21, float m22)
        {
            M00 = m00; M01 = m01; M02 = m02;
            M10 = m10; M11 = m11; M12 = m12;
            M20 = m20; M21 = m21; M22 = m22;
        }

        public static Mat3 Zero => default;

        public Vector3 Mul(Vector3 v) => new Vector3(
            M00 * v.x + M01 * v.y + M02 * v.z,
            M10 * v.x + M11 * v.y + M12 * v.z,
            M20 * v.x + M21 * v.y + M22 * v.z);

        public bool TryInverse(out Mat3 inv)
        {
            float c00 = M11 * M22 - M12 * M21;
            float c01 = M12 * M20 - M10 * M22;
            float c02 = M10 * M21 - M11 * M20;
            float det = M00 * c00 + M01 * c01 + M02 * c02;
            if (det > -1e-12f && det < 1e-12f) { inv = default; return false; }
            float d = 1f / det;
            inv = new Mat3(
                c00 * d, (M02 * M21 - M01 * M22) * d, (M01 * M12 - M02 * M11) * d,
                c01 * d, (M00 * M22 - M02 * M20) * d, (M02 * M10 - M00 * M12) * d,
                c02 * d, (M01 * M20 - M00 * M21) * d, (M00 * M11 - M01 * M10) * d);
            return true;
        }

        public static Mat3 operator +(Mat3 a, Mat3 b) => new Mat3(
            a.M00 + b.M00, a.M01 + b.M01, a.M02 + b.M02,
            a.M10 + b.M10, a.M11 + b.M11, a.M12 + b.M12,
            a.M20 + b.M20, a.M21 + b.M21, a.M22 + b.M22);

        public static Mat3 operator *(Mat3 a, float s) => new Mat3(
            a.M00 * s, a.M01 * s, a.M02 * s,
            a.M10 * s, a.M11 * s, a.M12 * s,
            a.M20 * s, a.M21 * s, a.M22 * s);
    }

    /// <summary>Affine transform: linear part plus translation (the top three rows of a 4×4 matrix).</summary>
    public struct Affine3
    {
        public Mat3 L;
        public Vector3 T;

        public static Affine3 Zero => default;

        public Vector3 Apply(Vector3 p) => L.Mul(p) + T;

        public void AddScaled(in Affine3 m, float w)
        {
            L.M00 += m.L.M00 * w; L.M01 += m.L.M01 * w; L.M02 += m.L.M02 * w;
            L.M10 += m.L.M10 * w; L.M11 += m.L.M11 * w; L.M12 += m.L.M12 * w;
            L.M20 += m.L.M20 * w; L.M21 += m.L.M21 * w; L.M22 += m.L.M22 * w;
            T.x += m.T.x * w; T.y += m.T.y * w; T.z += m.T.z * w;
        }

        public static Affine3 FromRows(Vector4 r0, Vector4 r1, Vector4 r2) => new Affine3
        {
            L = new Mat3(r0.x, r0.y, r0.z, r1.x, r1.y, r1.z, r2.x, r2.y, r2.z),
            T = new Vector3(r0.w, r1.w, r2.w),
        };
    }
}
