using UnityEngine;

namespace BustSquish.Core
{
    /// <summary>Axis-aligned box (pure, no Unity engine calls).</summary>
    public struct Box3
    {
        public Vector3 Min, Max;

        public Box3(Vector3 min, Vector3 max) { Min = min; Max = max; }

        public static Box3 Empty => new Box3(new Vector3(float.MaxValue, float.MaxValue, float.MaxValue), new Vector3(float.MinValue, float.MinValue, float.MinValue));

        public bool Overlaps(Box3 o) =>
            Min.x <= o.Max.x && Max.x >= o.Min.x && Min.y <= o.Max.y && Max.y >= o.Min.y && Min.z <= o.Max.z && Max.z >= o.Min.z;

        public bool Contains(Vector3 p) =>
            p.x >= Min.x && p.x <= Max.x && p.y >= Min.y && p.y <= Max.y && p.z >= Min.z && p.z <= Max.z;

        public Box3 Expanded(float m) => new Box3(new Vector3(Min.x - m, Min.y - m, Min.z - m), new Vector3(Max.x + m, Max.y + m, Max.z + m));

        public void Encapsulate(Vector3 p)
        {
            if (p.x < Min.x) Min.x = p.x; if (p.y < Min.y) Min.y = p.y; if (p.z < Min.z) Min.z = p.z;
            if (p.x > Max.x) Max.x = p.x; if (p.y > Max.y) Max.y = p.y; if (p.z > Max.z) Max.z = p.z;
        }
    }

    /// <summary>Something that pushes skin out of itself.</summary>
    public abstract class Shape
    {
        /// <summary>Stable id of what this shape stands for (collider, finger or arm capsule); 0 = unknown.</summary>
        public int SourceId;

        public abstract Box3 Bounds { get; }

        /// <summary>Where <paramref name="p"/> (inside) leaves the shape, inflated by <paramref name="skin"/>, moving along
        /// <paramref name="dir"/> (unit). Bisection on <see cref="Push"/> as the inside test; the shapes are convex.</summary>
        public virtual Vector3 PushAlong(Vector3 p, Vector3 dir, float skin)
        {
            var b = Bounds;
            float hi = (b.Max - b.Min).magnitude + 2f * skin + 1e-4f, lo = 0f;
            if (Push(p + dir * hi, skin, out _)) return p + dir * hi;
            for (int i = 0; i < 24; i++)
            {
                float mid = (lo + hi) * 0.5f;
                if (Push(p + dir * mid, skin, out _)) lo = mid; else hi = mid;
            }
            return p + dir * hi;
        }

        /// <summary>True if <paramref name="p"/> is inside or closer than <paramref name="skin"/> to the surface;
        /// <paramref name="target"/> is then the nearest surface point moved out by <paramref name="skin"/>.</summary>
        public abstract bool Push(Vector3 p, float skin, out Vector3 target);

        protected static bool PushFromPoint(Vector3 p, Vector3 core, float radius, float skin, out Vector3 target)
        {
            float lim = radius + skin;
            float dx = p.x - core.x, dy = p.y - core.y, dz = p.z - core.z;
            float d2 = dx * dx + dy * dy + dz * dz;
            if (d2 >= lim * lim) { target = p; return false; }
            float d = Mathf.Sqrt(d2);
            if (d < 1e-9f) { target = new Vector3(core.x, core.y + lim, core.z); return true; }
            float k = lim / d;
            target = new Vector3(core.x + dx * k, core.y + dy * k, core.z + dz * k);
            return true;
        }
    }

    public sealed class SphereShape : Shape
    {
        private Vector3 _c;
        private float _r;

        public SphereShape(Vector3 center, float radius) => Set(center, radius);

        public void Set(Vector3 center, float radius) { _c = center; _r = radius; }
        public Vector3 Center => _c;
        public float Radius => _r;

        public override Box3 Bounds => new Box3(_c - new Vector3(_r, _r, _r), _c + new Vector3(_r, _r, _r));

        public override bool Push(Vector3 p, float skin, out Vector3 target) => PushFromPoint(p, _c, _r, skin, out target);
    }

    public sealed class CapsuleShape : Shape
    {
        private Vector3 _a, _b;
        private float _r;

        public CapsuleShape(Vector3 a, Vector3 b, float radius) => Set(a, b, radius);

        public void Set(Vector3 a, Vector3 b, float radius) { _a = a; _b = b; _r = radius; }
        public Vector3 A => _a;
        public Vector3 B => _b;
        public float Radius => _r;

        public override Box3 Bounds
        {
            get
            {
                var r = new Vector3(_r, _r, _r);
                return new Box3(Vector3.Min(_a, _b) - r, Vector3.Max(_a, _b) + r);
            }
        }

        public override bool Push(Vector3 p, float skin, out Vector3 target)
        {
            var ab = _b - _a;
            float len2 = ab.x * ab.x + ab.y * ab.y + ab.z * ab.z;
            float t = len2 > 1e-12f ? Mathf.Clamp01(Vector3.Dot(p - _a, ab) / len2) : 0f;
            return PushFromPoint(p, _a + ab * t, _r, skin, out target);
        }
    }

    /// <summary>Oriented box: center, three unit axes and half extents along them.</summary>
    public sealed class BoxShape : Shape
    {
        private Vector3 _c, _ax, _ay, _az, _h;

        public BoxShape(Vector3 center, Vector3 axisX, Vector3 axisY, Vector3 axisZ, Vector3 halfExtents) => Set(center, axisX, axisY, axisZ, halfExtents);

        public void Set(Vector3 center, Vector3 axisX, Vector3 axisY, Vector3 axisZ, Vector3 halfExtents)
        {
            _c = center; _ax = axisX; _ay = axisY; _az = axisZ; _h = halfExtents;
        }

        public Vector3 Center => _c;
        public Vector3 AxisX => _ax;
        public Vector3 AxisY => _ay;
        public Vector3 AxisZ => _az;
        public Vector3 HalfExtents => _h;

        /// <summary>World corner i (0..7): bit 0 → ±X, bit 1 → ±Y, bit 2 → ±Z.</summary>
        public Vector3 Corner(int i) =>
            _c + _ax * ((i & 1) != 0 ? _h.x : -_h.x) + _ay * ((i & 2) != 0 ? _h.y : -_h.y) + _az * ((i & 4) != 0 ? _h.z : -_h.z);

        public override Box3 Bounds
        {
            get
            {
                var e = new Vector3(
                    Mathf.Abs(_ax.x) * _h.x + Mathf.Abs(_ay.x) * _h.y + Mathf.Abs(_az.x) * _h.z,
                    Mathf.Abs(_ax.y) * _h.x + Mathf.Abs(_ay.y) * _h.y + Mathf.Abs(_az.y) * _h.z,
                    Mathf.Abs(_ax.z) * _h.x + Mathf.Abs(_ay.z) * _h.y + Mathf.Abs(_az.z) * _h.z);
                return new Box3(_c - e, _c + e);
            }
        }

        public override bool Push(Vector3 p, float skin, out Vector3 target)
        {
            var d = p - _c;
            float lx = Vector3.Dot(d, _ax), ly = Vector3.Dot(d, _ay), lz = Vector3.Dot(d, _az);
            float ox = Mathf.Abs(lx) - _h.x, oy = Mathf.Abs(ly) - _h.y, oz = Mathf.Abs(lz) - _h.z;
            if (ox < 0f && oy < 0f && oz < 0f)
            {
                // Inside: leave through the nearest face.
                if (ox >= oy && ox >= oz) lx = Mathf.Sign(lx) * (_h.x + skin);
                else if (oy >= oz) ly = Mathf.Sign(ly) * (_h.y + skin);
                else lz = Mathf.Sign(lz) * (_h.z + skin);
                target = _c + _ax * lx + _ay * ly + _az * lz;
                return true;
            }
            // Outside: nearest point on the box, then out by the skin along the direction to p.
            float cx = Mathf.Clamp(lx, -_h.x, _h.x), cy = Mathf.Clamp(ly, -_h.y, _h.y), cz = Mathf.Clamp(lz, -_h.z, _h.z);
            float ex = lx - cx, ey = ly - cy, ez = lz - cz;
            float dist2 = ex * ex + ey * ey + ez * ez;
            if (dist2 >= skin * skin || dist2 < 1e-18f) { target = p; return false; }
            float k = skin / Mathf.Sqrt(dist2);
            target = _c + _ax * (cx + ex * k) + _ay * (cy + ey * k) + _az * (cz + ez * k);
            return true;
        }
    }
}
