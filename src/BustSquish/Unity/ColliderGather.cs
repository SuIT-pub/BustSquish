using System.Collections.Generic;
using System.Linq;
using AIChara;
using BustSquish.Core;
using UnityEngine;

namespace BustSquish.Unity
{
    /// <summary>Reusable shape instances: no allocation per frame once warmed up.</summary>
    internal sealed class ShapePool
    {
        private readonly List<SphereShape> _spheres = new List<SphereShape>();
        private readonly List<CapsuleShape> _capsules = new List<CapsuleShape>();
        private readonly List<BoxShape> _boxes = new List<BoxShape>();
        private readonly List<MeshColliderShape> _meshes = new List<MeshColliderShape>();
        private readonly List<SharedShape> _shared = new List<SharedShape>();
        private int _sh;
        private int _s, _c, _b, _m;

        public void Reset() { _s = _c = _b = _m = _sh = 0; }

        public SharedShape Shared(Shape inner, float inset)
        {
            if (_sh == _shared.Count) _shared.Add(new SharedShape());
            var s = _shared[_sh++]; s.Set(inner, inset); return s;
        }

        public SphereShape Sphere(Vector3 c, float r)
        {
            if (_s == _spheres.Count) _spheres.Add(new SphereShape(c, r));
            var s = _spheres[_s++]; s.Set(c, r); s.SourceId = 0; s.Part = -1; s.Fine = false; return s;
        }

        public CapsuleShape Capsule(Vector3 a, Vector3 b, float r)
        {
            if (_c == _capsules.Count) _capsules.Add(new CapsuleShape(a, b, r));
            var s = _capsules[_c++]; s.Set(a, b, r); s.SourceId = 0; s.Part = -1; s.Fine = false; return s;
        }

        public BoxShape Box(Vector3 c, Vector3 x, Vector3 y, Vector3 z, Vector3 h)
        {
            if (_b == _boxes.Count) _boxes.Add(new BoxShape(c, x, y, z, h));
            var s = _boxes[_b++]; s.Set(c, x, y, z, h); s.SourceId = 0; s.Part = -1; s.Fine = false; return s;
        }

        public MeshColliderShape Mesh(MeshCollider mc, int budget)
        {
            if (_m == _meshes.Count) _meshes.Add(new MeshColliderShape());
            var s = _meshes[_m++]; s.Set(mc, budget); s.SourceId = 0; s.Part = -1; s.Fine = false; return s;
        }
    }

    /// <summary>Everything that may press a character's breasts this frame: DynamicBone colliders, Unity colliders
    /// and finger capsules. On the owner itself only limb colliders count (<see cref="ColliderFilter"/>).</summary>
    internal sealed class ColliderGather
    {
        private static DynamicBoneCollider[] _dbcs = new DynamicBoneCollider[0];
        private static float[] _dbcReach = new float[0]; // generous reach from the collider's transform, per scan
        private static ChaControl[] _charas = new ChaControl[0];
        private static float _nextScan;
        /// <summary>Scene sweep interval; character loads force one at once.</summary>
        private const float RescanSeconds = 10f;

        private readonly ShapePool _pool = new ShapePool();
        public readonly GripSources Sources = new GripSources();
        private readonly Collider[] _overlap = new Collider[64];
        private readonly Dictionary<int, bool> _ownVerdict = new Dictionary<int, bool>();
        private readonly List<string> _names = new List<string>();

        /// <summary>Dev: when set, the next Collect records where each shape came from.</summary>
        public static bool Trace;
        /// <summary>Dev: accumulated ms of the DynamicBone, Unity and finger parts.</summary>
        public static readonly double[] PartMs = new double[3];
        private static readonly System.Diagnostics.Stopwatch PartSw = new System.Diagnostics.Stopwatch();
        public static readonly List<string> TraceLines = new List<string>();

        private static void Note(string what) { if (Trace) TraceLines.Add(what); }

        public static IReadOnlyList<ChaControl> Characters { get { Rescan(); return _charas; } }

        private static void Rescan()
        {
            if (Time.realtimeSinceStartup < _nextScan) return;
            _nextScan = Time.realtimeSinceStartup + RescanSeconds;
            _dbcs = Object.FindObjectsOfType<DynamicBoneCollider>();
            _dbcReach = new float[_dbcs.Length];
            for (int i = 0; i < _dbcs.Length; i++)
            {
                var d = _dbcs[i];
                var sc = d.transform.lossyScale;
                float scale = Mathf.Max(Mathf.Abs(sc.x), Mathf.Abs(sc.y), Mathf.Abs(sc.z));
                _dbcReach[i] = 1.5f * scale * (d.m_Center.magnitude + Mathf.Max(d.m_Height * 0.5f, d.m_Radius)) + 0.1f;
            }
            _charas = Object.FindObjectsOfType<ChaControl>();
            _hips.Clear();
            _charaArm.Clear();
        }

        public static void ForceRescan() => _nextScan = 0f;

        /// <summary>True if anything at all may reach the area (cheap; used to skip the frame).</summary>
        public void Collect(ChaControl owner, Box3 area, List<Shape> into)
        {
            Rescan();
            _pool.Reset();
            Sources.Clear();
            if (Trace) TraceLines.Add($"area {area.Min} .. {area.Max}");
            var cfg = Plugin.Cfg;
            var ownRoot = owner.transform;
            FindCoincident(owner);
            PartSw.Reset(); PartSw.Start();

            if (cfg.UseDynamicBoneColliders)
            {
                for (int i = 0; i < _dbcs.Length; i++)
                {
                    var dbc = _dbcs[i];
                    if (dbc == null || dbc.m_Bound == DynamicBoneColliderBase.Bound.Inside) continue;
                    var at = dbc.transform.position;
                    float r = _dbcReach[i];
                    if (at.x + r < area.Min.x || at.x - r > area.Max.x || at.y + r < area.Min.y || at.y - r > area.Max.y
                        || at.z + r < area.Min.z || at.z - r > area.Max.z) continue;
                    if (!dbc.isActiveAndEnabled) continue;
                    var shape = FromDynamicBone(dbc);
                    if (shape == null || !shape.Bounds.Overlaps(area)) continue;
                    if (dbc.transform.IsChildOf(ownRoot) && !CountsOnOwner(dbc.transform, ownRoot)) continue;
                    if (cfg.UseFittedArms && IsCharacterArm(dbc.transform)) continue;
                    if (cfg.UseFittedArms && ColliderFilter.IsBodyHit(dbc.name) && !dbc.transform.IsChildOf(ownRoot) && FittedFor(dbc.transform, dbc.name)) continue;
                    if (InCoincident(dbc.transform)) continue;
                    into.Add(Sources.Tag(shape, dbc.transform));
                    Note("db " + dbc.name);
                }
            }

            PartMs[0] += PartSw.Elapsed.TotalMilliseconds; PartSw.Reset(); PartSw.Start();
            if (cfg.UseUnityColliders)
            {
                var c = (area.Min + area.Max) * 0.5f;
                var h = (area.Max - area.Min) * 0.5f;
                int n = Physics.OverlapBoxNonAlloc(c, h, _overlap, Quaternion.identity, ~0, QueryTriggerInteraction.Collide);
                for (int i = 0; i < n; i++)
                {
                    var col = _overlap[i];
                    if (col == null || col == MeshColliderShape.Probe || IsCameraRig(col) || IsStudioHandle(col)) continue;
                    if (col.transform.IsChildOf(ownRoot) && !CountsOnOwner(col.transform, ownRoot)) continue;
                    if (cfg.UseFittedArms && IsCharacterArm(col.transform)) continue;
                    if (cfg.UseFittedArms && ColliderFilter.IsBodyHit(col.name) && !col.transform.IsChildOf(ownRoot) && FittedFor(col.transform, col.name)) continue;
                    if (InCoincident(col.transform)) continue;
                    var shape = FromUnity(col, cfg.MeshColliderBudget);
                    if (shape != null && ColliderFilter.Encloses(shape, area)) { Note("encloses " + col.name); continue; }
                    if (shape != null) { into.Add(Sources.Tag(shape, col.transform)); Note(col.GetType().Name + " " + col.name); }
                }
            }

            PartMs[1] += PartSw.Elapsed.TotalMilliseconds; PartSw.Reset(); PartSw.Start();
            if (cfg.UseFingerCapsules)
                foreach (var chara in _charas)
                    if (chara != null && chara.isActiveAndEnabled && !_coincident.Contains(chara.transform))
                    {
                        int before = into.Count;
                        FingerCapsules.Collect(chara, cfg.FingerRadius, area, _pool, into, Sources, palm: !cfg.UseFittedArms);
                        if (into.Count > before) Note($"fingers {chara.fileParam.fullname} x{into.Count - before}");
                    }
            if (cfg.UseFittedArms)
                foreach (var chara in _charas)
                    if (chara != null && chara.isActiveAndEnabled && !_coincident.Contains(chara.transform))
                    {
                        int before = into.Count;
                        ArmCapsules.Collect(chara, area, _pool, into, Sources);
                        if (into.Count > before) Note($"arms {chara.fileParam.fullname} x{into.Count - before}");
                    }
            if (cfg.UseFittedArms)
                foreach (var chara in _charas)
                    if (chara != null && chara != owner && chara.isActiveAndEnabled && !_coincident.Contains(chara.transform))
                    {
                        int before = into.Count;
                        BodyShapes.Collect(chara, area, _pool, into, Sources, ShiftFor(chara));
                        var c = Controller(chara);
                        for (int i = before; i < into.Count; i++)
                            if (c != null && c.Dents(BodyShapes.AreaOf(into[i].Part))) into[i] = Soft(owner, into[i]);
                        if (into.Count > before) Note($"body {chara.fileParam.fullname} x{into.Count - before}");
                    }
            PartMs[2] += PartSw.Elapsed.TotalMilliseconds;
        }

        /// <summary>A soft body gives way by this share of the overlap against another soft body.</summary>
        public const float SoftShare = 0.5f;
        private readonly List<Shape> _ownSoft = new List<Shape>();
        private ChaControl? _ownSoftOf;
        private int _ownSoftFrame = -1;

        /// <summary><paramref name="shape"/> (another character's soft body) as a <see cref="SharedShape"/>, set in by
        /// her share of its overlap with the owner's fitted shapes where the owner dents: both skins meet halfway.</summary>
        private Shape Soft(ChaControl owner, Shape shape)
        {
            if (_ownSoftOf != owner || _ownSoftFrame != Time.frameCount)
            {
                // The owner's own fitted shapes where she dents: her breast and cheek spheres, her thigh capsules.
                _ownSoft.Clear(); _ownSoftOf = owner; _ownSoftFrame = Time.frameCount;
                var me = Controller(owner);
                if (me != null)
                {
                    var all = new Box3(Vector3.one * -1e6f, Vector3.one * 1e6f);
                    int before = _ownSoft.Count;
                    BodyShapes.Collect(owner, all, _ownPool, _ownSoft, _ownSources, ShiftFor(owner), fresh: true);
                    for (int i = _ownSoft.Count - 1; i >= before; i--) if (!me.Dents(BodyShapes.AreaOf(_ownSoft[i].Part))) _ownSoft.RemoveAt(i);
                    if (me.Dents(AreaKind.Thighs))
                    {
                        int at = _ownSoft.Count;
                        LegCapsules.Collect(owner, all, _ownPool, _ownSoft, _ownSources);
                        for (int i = _ownSoft.Count - 1; i >= at; i--) if (!LegCapsules.IsThighPart(_ownSoft[i].Part)) _ownSoft.RemoveAt(i);
                    }
                }
            }
            float o = 0f;
            foreach (var m in _ownSoft) o = Mathf.Max(o, ShapeOverlap.Of(shape, m));
            return _pool.Shared(shape, o * SoftShare);
        }

        private readonly ShapePool _ownPool = new ShapePool();
        private readonly GripSources _ownSources = new GripSources();

        private readonly Vector3[] _shift = new Vector3[4];

        /// <summary>Per body sphere of <paramref name="chara"/>: how far her cheeks' skin moved with their give-way.</summary>
        private Vector3[] ShiftFor(ChaControl chara)
        {
            for (int i = 0; i < 4; i++) _shift[i] = Vector3.zero;
            var c = Controller(chara);
            if (c != null) foreach (var a in c.Areas) if (a is ButtArea b) { _shift[2] = b.SkinShift(0); _shift[3] = b.SkinShift(1); }
            return _shift;
        }

        /// <summary>Whether another character's game hit collider <paramref name="name"/> has a fitted shape standing for
        /// it (else it keeps pressing: a failed fit must not leave her body pressing nothing).</summary>
        private static bool FittedFor(Transform t, string name)
        {
            var chara = t.GetComponentInParent<ChaControl>();
            return chara != null && BodyShapes.Covers(chara, name);
        }

        private static SquishController? Controller(ChaControl chara)
        {
            foreach (var c in SquishController.All) if (c != null && c.ChaControl == chara) return c;
            return null;
        }

        /// <summary>After <see cref="Collect"/>: every character's leg capsules in <paramref name="area"/> (for the butt and
        /// thigh areas only; the breasts keep what <see cref="Collect"/> gives).</summary>
        public void CollectLegs(ChaControl owner, Box3 area, List<Shape> into)
        {
            foreach (var chara in _charas)
                if (chara != null && chara.isActiveAndEnabled && !_coincident.Contains(chara.transform))
                {
                    int before = into.Count;
                    LegCapsules.Collect(chara, area, _pool, into, Sources);
                    // Another character's thighs dent too: they meet hers halfway (her own other leg: see LegPress).
                    if (chara == owner || !Plugin.Cfg.UseFittedArms) continue;
                    var c = Controller(chara);
                    if (c == null || !c.Dents(AreaKind.Thighs)) continue;
                    for (int i = before; i < into.Count; i++)
                        if (LegCapsules.IsThighPart(into[i].Part)) into[i] = Soft(owner, into[i]);
                }
        }

        private readonly List<Transform> _coincident = new List<Transform>();
        private static readonly Dictionary<int, Transform?> _hips = new Dictionary<int, Transform?>();

        private static Transform? Hips(ChaControl c)
        {
            int id = c.GetInstanceID();
            if (!_hips.TryGetValue(id, out var h) || h == null)
            {
                h = null;
                foreach (var t in c.GetComponentsInChildren<Transform>(true)) if (t.name == "cf_J_Hips") { h = t; break; }
                _hips[id] = h;
            }
            return h;
        }

        /// <summary>Characters standing inside the owner (see <see cref="ColliderFilter.Coincident"/>).</summary>
        private void FindCoincident(ChaControl owner)
        {
            _coincident.Clear();
            var own = Hips(owner);
            if (own == null) return;
            foreach (var c in _charas)
            {
                if (c == null || c == owner || !c.isActiveAndEnabled) continue;
                var h = Hips(c);
                if (h != null && ColliderFilter.Coincident(own.position, h.position))
                {
                    _coincident.Add(c.transform);
                    Note("ignoring " + c.fileParam.fullname + " (stands inside this character)");
                }
            }
        }

        private bool InCoincident(Transform t)
        {
            for (int i = 0; i < _coincident.Count; i++) if (t.IsChildOf(_coincident[i])) return true;
            return false;
        }

        private readonly Dictionary<int, bool> _camera = new Dictionary<int, bool>();
        private readonly Dictionary<int, bool> _handle = new Dictionary<int, bool>();

        /// <summary>Studio's FK/IK handles (GuideObject) carry colliders for picking with the mouse: they sit on the
        /// bones, the breast's own among them, and must not dent the skin.</summary>
        private bool IsStudioHandle(Collider col)
        {
            int id = col.GetInstanceID();
            if (!_handle.TryGetValue(id, out bool v))
            {
                v = col.GetComponentInParent<Studio.GuideObject>() != null;
                _handle[id] = v;
            }
            return v;
        }

        /// <summary>Studio's camera carries a collider (StudioCameraColliderController): it must not dent anything.</summary>
        private bool IsCameraRig(Collider col)
        {
            int id = col.GetInstanceID();
            if (!_camera.TryGetValue(id, out bool v))
            {
                v = col.GetComponentInParent<Camera>() != null || col.GetComponentInChildren<Camera>() != null
                    || col.name.IndexOf("Camera", System.StringComparison.OrdinalIgnoreCase) >= 0;
                _camera[id] = v;
            }
            return v;
        }

        private bool CountsOnOwner(Transform t, Transform ownRoot)
        {
            int id = t.GetInstanceID();
            if (_ownVerdict.TryGetValue(id, out bool v)) return v;
            _names.Clear();
            for (var x = t; x != null && x != ownRoot; x = x.parent) _names.Add(x.name);
            v = ColliderFilter.CountsOnOwnCharacter(_names);
            _ownVerdict[id] = v;
            return v;
        }

        private static readonly Dictionary<int, bool> _charaArm = new Dictionary<int, bool>();

        /// <summary>A collider on any character's arm or hand bones: replaced by that character's fitted capsules.</summary>
        private bool IsCharacterArm(Transform t)
        {
            int id = t.GetInstanceID();
            if (_charaArm.TryGetValue(id, out bool v)) return v;
            _names.Clear();
            v = false;
            for (var x = t; x != null; x = x.parent)
            {
                if (x.GetComponent<ChaControl>() != null) { v = ColliderFilter.IsOwnArmOrHand(_names); break; }
                _names.Add(x.name);
            }
            _charaArm[id] = v;
            return v;
        }

        private Shape? FromDynamicBone(DynamicBoneCollider dbc)
        {
            var t = dbc.transform;
            float radius = dbc.m_Radius * Mathf.Abs(t.lossyScale.x);
            float half = dbc.m_Height * 0.5f - dbc.m_Radius;
            if (half <= 0f) return _pool.Sphere(t.TransformPoint(dbc.m_Center), radius);
            Vector3 a = dbc.m_Center, b = dbc.m_Center;
            switch (dbc.m_Direction)
            {
                case DynamicBoneColliderBase.Direction.X: a.x -= half; b.x += half; break;
                case DynamicBoneColliderBase.Direction.Y: a.y -= half; b.y += half; break;
                default: a.z -= half; b.z += half; break;
            }
            return _pool.Capsule(t.TransformPoint(a), t.TransformPoint(b), radius);
        }

        private Shape? FromUnity(Collider col, int meshBudget)
        {
            var t = col.transform;
            var s = t.lossyScale;
            switch (col)
            {
                case SphereCollider sc:
                    return _pool.Sphere(t.TransformPoint(sc.center), sc.radius * Mathf.Max(Mathf.Abs(s.x), Mathf.Abs(s.y), Mathf.Abs(s.z)));
                case CapsuleCollider cc:
                {
                    var axis = cc.direction == 0 ? Vector3.right : cc.direction == 1 ? Vector3.up : Vector3.forward;
                    float axisScale = Mathf.Abs(cc.direction == 0 ? s.x : cc.direction == 1 ? s.y : s.z);
                    float radScale = cc.direction == 0 ? Mathf.Max(Mathf.Abs(s.y), Mathf.Abs(s.z))
                        : cc.direction == 1 ? Mathf.Max(Mathf.Abs(s.x), Mathf.Abs(s.z)) : Mathf.Max(Mathf.Abs(s.x), Mathf.Abs(s.y));
                    float r = cc.radius * radScale;
                    float half = Mathf.Max(0f, cc.height * 0.5f * axisScale - r);
                    var c = t.TransformPoint(cc.center);
                    var dir = t.TransformDirection(axis).normalized;
                    return _pool.Capsule(c - dir * half, c + dir * half, r);
                }
                case BoxCollider bc:
                    return _pool.Box(t.TransformPoint(bc.center), t.right, t.up, t.forward,
                        new Vector3(Mathf.Abs(bc.size.x * s.x), Mathf.Abs(bc.size.y * s.y), Mathf.Abs(bc.size.z * s.z)) * 0.5f);
                // Only convex meshes: PhysX finds no penetration for a point inside a non-convex (triangle) mesh.
                case MeshCollider mc when meshBudget > 0 && mc.convex && mc.sharedMesh != null:
                    return _pool.Mesh(mc, meshBudget);
                default:
                    return null;
            }
        }
    }
}
