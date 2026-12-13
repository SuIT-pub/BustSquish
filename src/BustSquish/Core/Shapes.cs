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

        /// <summary>Which of its source's shapes this is (the capsules of a hand), stable while others of the source
        /// come and go; -1 = unknown (then their order in the frame's list).</summary>
        public int Part = -1;

        /// <summary>A hand or finger: the skin under it is solved at the finer resolution (see FineWindow).</summary>
        public bool Fine;

        public abstract Box3 Bounds { get; }

        /// <summary>True if <see cref="PushAlong"/> also works from a point outside: where the ray, if it hits, leaves.</summary>
        public virtual bool RaysFromOutside => false;

        /// <summary>Half its thinnest width (a sphere's or capsule's radius): how deep it can lie in the skin before the
        /// nearest way out of it leads around it.</summary>
        public virtual float Thickness
        {
            get { var b = Bounds; return 0.5f * Mathf.Min(b.Max.x - b.Min.x, Mathf.Min(b.Max.y - b.Min.y, b.Max.z - b.Min.z)); }
        }

        /// <summary>Where <paramref name="p"/> (inside) leaves the shape, inflated by <paramref name="skin"/>, moving along
        /// <paramref name="dir"/> (unit). Sphere and capsule solve it exactly; others bisect.</summary>
        public virtual Vector3 PushAlong(Vector3 p, Vector3 dir, float skin) => PushAlongByBisection(p, dir, skin);

        /// <summary><see cref="PushAlong"/> by bisection on <see cref="Push"/> as the inside test (the shapes are convex).</summary>
        public Vector3 PushAlongByBisection(Vector3 p, Vector3 dir, float skin)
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

        /// <summary>Where the ray p + t·dir (dir unit) is inside the ball around c of radius r: t in [t0, t1].</summary>
        protected static bool RayBall(Vector3 p, Vector3 dir, Vector3 c, float r, out float t0, out float t1)
        {
            float wx = p.x - c.x, wy = p.y - c.y, wz = p.z - c.z;
            float b = wx * dir.x + wy * dir.y + wz * dir.z;
            float disc = b * b - (wx * wx + wy * wy + wz * wz - r * r);
            if (disc < 0f) { t0 = t1 = 0f; return false; }
            float q = Mathf.Sqrt(disc);
            t0 = -b - q; t1 = -b + q;
            return true;
        }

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

    /// <summary>Another shape acting larger by a margin (a hand's gap to the skin): the skin and the fabric keep that much
    /// farther from it.</summary>
    public sealed class GrownShape : Shape
    {
        private Shape _in = null!;
        private float _by;
        private Box3 _b;

        public Shape Inner => _in;

        public void Set(Shape inner, float by)
        {
            _in = inner; _by = by; SourceId = inner.SourceId; Part = inner.Part;
            var b = inner.Bounds; var m = new Vector3(by, by, by);
            _b = new Box3(b.Min - m, b.Max + m);
        }

        public override Box3 Bounds => _b;
        public override float Thickness => _in.Thickness + _by;
        public override bool RaysFromOutside => _in.RaysFromOutside;
        public override bool Push(Vector3 p, float skin, out Vector3 target) => _in.Push(p, skin + _by, out target);
        public override Vector3 PushAlong(Vector3 p, Vector3 dir, float skin) => _in.PushAlong(p, dir, skin + _by);
    }

    /// <summary>Another soft body pressing: it gives way too, so this one only goes as far as the other's surface moved
    /// in by <see cref="Inset"/> (half the overlap of the two bodies' fitted shapes), and the skins meet halfway.
    /// Idempotent: a point already at the inset surface is not pushed again, however often the solver asks.</summary>
    public sealed class SharedShape : Shape
    {
        private Shape _in = null!; private float _inset;
        public Shape Inner => _in; public float Inset => _inset;
        public void Set(Shape inner, float inset) { _in = inner; _inset = Mathf.Max(0f, inset); SourceId = inner.SourceId; Part = inner.Part; Fine = inner.Fine; }
        public override Box3 Bounds => _in.Bounds;
        public override float Thickness => _in.Thickness;
        public override bool RaysFromOutside => _in.RaysFromOutside;
        public override bool Push(Vector3 p, float skin, out Vector3 target)
        {
            if (!_in.Push(p, skin, out var t)) { target = p; return false; }
            float depth = (t - p).magnitude;
            if (depth <= _inset) { target = p; return false; }
            target = p + (t - p) * (1f - _inset / depth);
            return true;
        }
        public override Vector3 PushAlong(Vector3 p, Vector3 dir, float skin)
        {
            var e = _in.PushAlong(p, dir, skin);
            float d = Vector3.Dot(e - p, dir);
            return d <= _inset ? p : e - dir * _inset;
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
        public override float Thickness => _r;
        public override bool RaysFromOutside => true;

        public override bool Push(Vector3 p, float skin, out Vector3 target) => PushFromPoint(p, _c, _r, skin, out target);

        public override Vector3 PushAlong(Vector3 p, Vector3 dir, float skin) =>
            RayBall(p, dir, _c, _r + skin, out _, out float t1) && t1 > 0f ? p + dir * t1 : p;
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
        public override float Thickness => _r;
        public override bool RaysFromOutside => true;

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
            // Scalar arithmetic (Unity's Mono calls every Vector3 operator): the same operations in the same order.
            float abx = _b.x - _a.x, aby = _b.y - _a.y, abz = _b.z - _a.z;
            float len2 = abx * abx + aby * aby + abz * abz;
            float t = 0f;
            if (len2 > 1e-12f)
            {
                t = ((p.x - _a.x) * abx + (p.y - _a.y) * aby + (p.z - _a.z) * abz) / len2;
                if (t < 0f) t = 0f; else if (t > 1f) t = 1f;
            }
            float cx = _a.x + abx * t, cy = _a.y + aby * t, cz = _a.z + abz * t;
            float lim = _r + skin;
            float dx = p.x - cx, dy = p.y - cy, dz = p.z - cz;
            float d2 = dx * dx + dy * dy + dz * dz;
            if (d2 >= lim * lim) { target = p; return false; }
            float d = Mathf.Sqrt(d2);
            if (d < 1e-9f) { target = new Vector3(cx, cy + lim, cz); return true; }
            float k = lim / d;
            target = new Vector3(cx + dx * k, cy + dy * k, cz + dz * k);
            return true;
        }

        /// <summary>The capsule is the union of the cylinder between its end planes and the two end balls; it is convex,
        /// so the ray's stretch inside it is one interval, the union of the parts' intervals: it leaves at the latest of
        /// their ends.</summary>
        public override Vector3 PushAlong(Vector3 p, Vector3 dir, float skin)
        {
            float r = _r + skin;
            float best = float.NegativeInfinity;
            if (RayBall(p, dir, _a, r, out _, out float ta)) best = ta;
            if (RayBall(p, dir, _b, r, out _, out float tb) && tb > best) best = tb;
            var ab = _b - _a;
            float len = ab.magnitude;
            if (len > 1e-9f)
            {
                var u = ab / len;
                var w = p - _a;
                float wu = Vector3.Dot(w, u), du = Vector3.Dot(dir, u);
                // Infinite cylinder: |w + t·dir − ((w + t·dir)·u)u|² ≤ r².
                var wp = w - u * wu; var dp = dir - u * du;
                float A = dp.sqrMagnitude, B = 2f * Vector3.Dot(wp, dp), C = wp.sqrMagnitude - r * r;
                float c0, c1;
                bool inCyl;
                if (A < 1e-12f) { inCyl = C <= 0f; c0 = float.NegativeInfinity; c1 = float.PositiveInfinity; }
                else
                {
                    float disc = B * B - 4f * A * C;
                    inCyl = disc >= 0f;
                    float q = inCyl ? Mathf.Sqrt(disc) : 0f;
                    c0 = (-B - q) / (2f * A); c1 = (-B + q) / (2f * A);
                }
                if (inCyl)
                {
                    // Between the end planes: 0 ≤ wu + t·du ≤ len.
                    float s0, s1;
                    if (Mathf.Abs(du) < 1e-9f) { bool between = wu >= 0f && wu <= len; s0 = between ? float.NegativeInfinity : 1f; s1 = between ? float.PositiveInfinity : 0f; }
                    else { s0 = -wu / du; s1 = (len - wu) / du; if (s0 > s1) { float x = s0; s0 = s1; s1 = x; } }
                    float lo = Mathf.Max(c0, s0), hi = Mathf.Min(c1, s1);
                    if (lo <= hi && hi > best) best = hi;
                }
            }
            return best > 0f && !float.IsInfinity(best) ? p + dir * best : p;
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
        public override float Thickness => Mathf.Min(_h.x, Mathf.Min(_h.y, _h.z));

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
