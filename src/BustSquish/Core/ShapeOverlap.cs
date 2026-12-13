using UnityEngine;

namespace BustSquish.Core
{
    /// <summary>How deep two fitted shapes (spheres, capsules) overlap: the sum of their radii minus the distance of
    /// their axes; 0 when apart, and for any other shape.</summary>
    public static class ShapeOverlap
    {
        public static float Of(Shape a, Shape b)
        {
            if (!Axis(a, out var a0, out var a1, out float ra) || !Axis(b, out var b0, out var b1, out float rb)) return 0f;
            return Mathf.Max(0f, ra + rb - Mathf.Sqrt(LegPress.SegmentDistanceSq(a0, a1, b0, b1)));
        }

        private static bool Axis(Shape s, out Vector3 p, out Vector3 q, out float r)
        {
            switch (s)
            {
                case SphereShape sp: p = q = sp.Center; r = sp.Radius; return true;
                case CapsuleShape c: p = c.A; q = c.B; r = c.Radius; return true;
                default: p = q = Vector3.zero; r = 0f; return false;
            }
        }
    }
}
