using System.Collections.Generic;
using BustSquish.Core;
using UnityEngine;

namespace BustSquish.Unity
{
    /// <summary>A body area besides the breasts (butt, thighs): its own section of the character's body mesh, its own
    /// skin net solve, easing and still-scene rest. The controller gathers what presses once and hands each area the
    /// shapes in reach of it. The breasts keep their own (older, richer) path in <see cref="SquishController"/>.</summary>
    internal abstract class Area
    {
        public abstract AreaKind Kind { get; }
        /// <summary>The section of the body mesh, -1 before <see cref="Build"/>.</summary>
        public int Section { get; private set; } = -1;
        public bool Built => Section >= 0;
        public string LastError = "";
        public int Count => _pos.Length;

        /// <summary>The full net's topology (every region vertex): normals, garment gaps.</summary>
        protected RegionTopology? Topo;
        /// <summary>The skin solved coarse everywhere and fine under hands (see <see cref="TwoLevelSkin"/>).</summary>
        protected TwoLevelSkin? Skin;
        /// <summary>Dev: groups of the last fine solve (0: none ran).</summary>
        public int LastWindow => Skin?.LastWindow ?? 0;
        protected RegionResult Region = new RegionResult();
        public RegionResult AreaRegion => Region;
        protected Vector3[] _pos = new Vector3[0], _nrm = new Vector3[0], _target = new Vector3[0], _current = new Vector3[0], _outNrm = new Vector3[0];
        private Vector3[] _gRest = new Vector3[0], _gDef = new Vector3[0], _nDef = new Vector3[0];
        private readonly StillScene _still = new StillScene();
        private bool _settled, _easing;
        private float[] _shapeSig = new float[0];
        private int _shapeSigCount = -1;
        private readonly float[] _paramSig = new float[6];
        private Box3 _box = Box3.Empty;
        public readonly List<Shape> Shapes = new List<Shape>();
        /// <summary>Set before each step: how readily the area gives way as a whole (butt only).</summary>
        public float GiveWay;
        public bool Easing => _easing;
        /// <summary>Dev: Stopwatch ticks of all areas' busy steps by phase (skin, solve, ease+normals+write, garments).</summary>
        public static readonly long[] PhaseTicks = new long[4];
        private static long Now => System.Diagnostics.Stopwatch.GetTimestamp();
        /// <summary>Dev: ms of the last busy step.</summary>
        public double LastMs;

        /// <summary>Bones the area lies along: before it is built, what may press it is gathered around these.</summary>
        protected abstract string[] AnchorBones { get; }
        private Transform[] _anchors = new Transform[0];
        /// <summary>How far around the anchor bones to gather before the area is built (world units: 150 mm).</summary>
        private const float AnchorReach = 1.5f;

        public bool HasAnchors => _anchors.Length > 0;
        protected Transform? Anchor(string name) { foreach (var t in _anchors) if (t != null && t.name == name) return t; return null; }
        /// <summary>Dev: the deepest offset now (mm).</summary>
        /// <summary>The skin this tick (undented, world) and its offsets, for the debug drawing.</summary>
        public Vector3[] Positions => _pos;
        public Vector3[] Offsets => _current;
        public float MaxOffsetMm { get { float m = 0f; foreach (var o in _current) m = Mathf.Max(m, o.sqrMagnitude); return Mathf.Sqrt(m) * 100f; } }
        public string Name => Kind + (this is ThighArea t ? (t.Side == 0 ? " L" : " R") : "");

        public void FindAnchors(AIChara.ChaControl cha)
        {
            var names = new HashSet<string>(AnchorBones);
            var found = new List<Transform>();
            foreach (var t in cha.GetComponentsInChildren<Transform>(true)) if (names.Contains(t.name)) found.Add(t);
            _anchors = found.ToArray();
        }

        /// <summary>Where to look for what presses it: around the skin once built, around the anchor bones before.</summary>
        public Box3 Reach(float margin)
        {
            if (Built) return _box.Expanded(margin);
            var b = Box3.Empty;
            foreach (var t in _anchors) if (t != null) b.Encapsulate(t.position);
            return _anchors.Length == 0 ? b : b.Expanded(AnchorReach);
        }

        /// <summary>Forgets the build (the body mesh is gone); the area is built again with the next one.</summary>
        public void Unbuild()
        {
            System.Array.Clear(_current, 0, _current.Length);
            _easing = false;
            OnRelease();
            Section = -1;
            Wake();
        }

        /// <summary>Selects this area's region on the body (null with <see cref="LastError"/> when it finds none).</summary>
        protected abstract RegionResult? Select(BodyMesh body);

        public void Wake() { _settled = false; _still.Wake(); }

        /// <summary>Box around the area as last skinned, grown by <paramref name="margin"/> (world units): what may press it.</summary>
        public Box3 Bounds(float margin) => _box.Expanded(margin);

        public bool Build(BodyMesh body)
        {
            var region = Select(body);
            if (region == null || region.CoreCount == 0) { if (LastError.Length == 0) LastError = "no vertices"; Section = -1; return false; }
            Region = region;
            Section = body.AddSection(region);
            var split = body.Split;
            Skin = new TwoLevelSkin(body.RestVertices, body.Triangles, split?.FlatOriginalTriangles ?? body.Triangles, region.Vertices,
                region.Mask, region.Side, split?.OriginalCount ?? int.MaxValue, split?.Parents ?? new int[0]);
            Topo = Skin.Full;
            int c = region.Vertices.Length, g = Topo.GroupCount;
            _pos = new Vector3[c]; _nrm = new Vector3[c]; _target = new Vector3[c]; _current = new Vector3[c]; _outNrm = new Vector3[c];
            _gRest = new Vector3[g]; _gDef = new Vector3[g]; _nDef = new Vector3[g];
            _easing = false; _shapeSigCount = -1;
            Wake();
            body.Skin(Section, _pos, _nrm);
            UpdateBox();
            OnBuilt(body);
            return true;
        }

        protected virtual void OnBuilt(BodyMesh body) { }

        private void UpdateBox()
        {
            var b = Box3.Empty;
            for (int i = 0; i < Region.CoreCount; i++) b.Encapsulate(_pos[i]);
            _box = b;
        }

        /// <summary>Back to rest (switched off, nothing presses any more): the section shows the game's skin again.</summary>
        public void Release(BodyMesh? body)
        {
            if (body != null && Built && _easing) body.Restore(Section);
            Garments?.Restore(Id);
            System.Array.Clear(_current, 0, _current.Length);
            _easing = false;
            OnRelease();
            Wake();
        }

        protected virtual void OnRelease() { }

        /// <summary>Least dent (world units: 0.5 mm) for the garments over the area to follow it.</summary>
        private const float GarmentFrom = 0.005f;

        /// <summary>Whether the area shows or holds anything (a dent easing, or a bone it moved): then it must be released.</summary>
        public bool Busy => _easing || Moved || !MoveSettled;

        /// <summary>Whether the area holds a bone moved (the butt's give-way): it is not idle until that is back.</summary>
        protected virtual bool Moved => false;
        private int _idleFrames;
        private const int IdleBoxEvery = 5;

        /// <summary>Whether this area holds no bone moved (give-way) now: the garments take their rest heights anew.</summary>
        protected virtual bool Unmoved => true;

        /// <summary>One tick with the shapes in reach (<see cref="Shapes"/>). Returns whether it worked (not resting).</summary>
        /// <summary>Ticks that worked (did not rest).</summary>
        public int Steps;

        public bool Step(BodyMesh body, SquishParams p, float dt)
        {
            if (!Built) return false;
            if (Shapes.Count == 0 && !_easing && !Moved && MoveSettled)
            {
                // Idle: keep the reach box roughly current (every few frames is enough for a 50 mm margin).
                if (++_idleFrames % IdleBoxEvery == 0) { body.Skin(Section, _pos, _nrm); UpdateBox(); }
                return false;
            }
            _idleFrames = 0;
            bool poseChanged = body.PoseChanged(Section, 1e-4f);
            bool shapesChanged = ShapesChanged();
            bool paramsChanged = ParamsChanged(p);
            bool resting = _still.Update(poseChanged || shapesChanged || paramsChanged, dt);
            // Rest only with any bone move there too (a cheek springing back must finish, even in a still pose).
            if (MoveSettled && (resting || (_settled && !poseChanged && !shapesChanged && !paramsChanged))) return false;

            Steps++;
            long t0 = Now;
            body.Skin(Section, _pos, _nrm);
            UpdateBox();
            long t1 = Now; PhaseTicks[0] += t1 - t0;
            bool contact = Shapes.Count > 0 && Skin!.Solve(_pos, _nrm, Shapes, p, _target);
            if (!contact) System.Array.Clear(_target, 0, _target.Length);
            AfterSolve(body, contact, p, dt);

            long t2 = Now; PhaseTicks[1] += t2 - t1;
            _easing = Core.Easing.Step(_current, _target, Mathf.Clamp(dt, 0f, 0.1f), p.PressSpeed, p.ReleaseSpeed, out bool unchanged);
            if (!_easing)
            {
                body.Restore(Section);
                Garments?.Restore(Id);
                _settled = true;
                return contact;
            }
            _settled = unchanged;

            var topo = Topo!;
            topo.Gather(_pos, _gRest);
            topo.Gather(_current, _gDef);
            topo.NormalDelta(_gRest, _gDef, _nDef);
            var grp = topo.Group;
            float deepest = 0f;
            for (int i = 0; i < _pos.Length; i++)
            {
                var dn = _nDef[grp[i]];
                var o = _current[i];
                float m = o.sqrMagnitude;
                if (m > deepest) deepest = m;
                if (dn.x == 0f && dn.y == 0f && dn.z == 0f && o.x == 0f && o.y == 0f && o.z == 0f) { _outNrm[i] = Vector3.zero; continue; }
                var n = _nrm[i];
                float x = n.x + dn.x, y = n.y + dn.y, z = n.z + dn.z;
                float len = Mathf.Sqrt(x * x + y * y + z * z);
                _outNrm[i] = len > 1e-12f ? new Vector3(x / len, y / len, z / len) : n;
            }
            body.Write(Section, _current, _outNrm);
            long t3 = Now; PhaseTicks[2] += t3 - t2;
            // The garments only where the skin shows a dent (or a bone is moved): near-misses cost nothing there.
            if (deepest >= GarmentFrom * GarmentFrom || Moved) Garments?.Apply(Id, _current, _pos, _nrm, Shapes, Unmoved);
            else Garments?.Restore(Id);
            PhaseTicks[3] += Now - t3;
            return true;
        }

        /// <summary>This area's id for the garments (see <see cref="Clothing.Garments.AreaBind.Id"/>) and the garments
        /// that follow it; set by the controller.</summary>
        public int Id;
        public Clothing.Garments? Garments;
        private float[] _gap = new float[0];

        /// <summary>Whether a garment vertex (by its bone's name, a garment's bone copy "&lt;bone&gt;_cloth_..." included)
        /// lies on this area.</summary>
        public abstract bool GarmentBone(string bone);

        /// <summary>Least weight a garment vertex needs on the area's bones to follow it (the body's own region starts at
        /// about the same weight); a trace of weight does not pull in a vertex lying elsewhere.</summary>
        public const float GarmentMinWeight = 0.03f;

        protected static string BaseBone(string name)
        {
            int i = name.IndexOf("_cloth_", System.StringComparison.Ordinal);
            return i > 0 ? name.Substring(0, i) : name;
        }

        /// <summary>The skin at rest now, for binding the garments.</summary>
        public void RestSkin(BodyMesh body, out Vector3[] pos, out Vector3[] nrm)
        {
            pos = new Vector3[_pos.Length]; nrm = new Vector3[_pos.Length];
            body.Skin(Section, pos, nrm);
        }

        /// <summary>The garments were bound again (another garment worn, a garment setting changed): their gaps per weld
        /// group, and the area wakes so the new garments get its dent.</summary>
        public void GarmentsBound()
        {
            // Resting, the area would leave the newly bound garments undented until something moved: work again now.
            Wake();
            if (Skin == null || Topo == null || Garments == null) return;
            if (!Garments.AnyOn(Id)) { Skin.SetExtraGap(null); return; }
            if (_gap.Length != Topo.GroupCount) _gap = new float[Topo.GroupCount];
            Garments.ExtraGapPerGroup(Id, Topo, _gap);
            Skin.SetExtraGap(_gap);
        }

        /// <summary>After the skin solve, before easing: an area's give-way (the butt) works here.</summary>
        protected virtual void AfterSolve(BodyMesh body, bool contact, SquishParams p, float dt) { }
        /// <summary>Whether the area's give-way has come to rest.</summary>
        protected virtual bool MoveSettled => true;

#if DEVTOOLS
        /// <summary>Dev: shows the area by pushing its skin out along the normal, mask × <paramref name="mm"/> (0: rest).</summary>
        public void DevShow(BodyMesh body, float mm)
        {
            if (!Built) return;
            body.Skin(Section, _pos, _nrm);
            for (int i = 0; i < _pos.Length; i++) _current[i] = i < Region.CoreCount ? _nrm[i] * (mm / 100f * Region.Mask[i]) : Vector3.zero;
            body.Write(Section, _current, null);
            body.Flush();
            _easing = mm != 0f;
        }
#endif

        private bool ShapesChanged()
        {
            int n = Shapes.Count * 6;
            bool changed = _shapeSigCount != Shapes.Count;
            if (_shapeSig.Length < n) _shapeSig = new float[n];
            _shapeSigCount = Shapes.Count;
            int o = 0;
            for (int i = 0; i < Shapes.Count; i++)
            {
                var b = Shapes[i].Bounds;
                changed |= Upd(ref _shapeSig[o++], b.Min.x); changed |= Upd(ref _shapeSig[o++], b.Min.y); changed |= Upd(ref _shapeSig[o++], b.Min.z);
                changed |= Upd(ref _shapeSig[o++], b.Max.x); changed |= Upd(ref _shapeSig[o++], b.Max.y); changed |= Upd(ref _shapeSig[o++], b.Max.z);
            }
            return changed;
        }

        private bool ParamsChanged(SquishParams p)
        {
            bool changed = false;
            changed |= Upd(ref _paramSig[0], p.Softness); changed |= Upd(ref _paramSig[1], p.BulgeShare);
            changed |= Upd(ref _paramSig[2], p.Skin); changed |= Upd(ref _paramSig[3], p.MaxDepth);
            changed |= Upd(ref _paramSig[4], p.PressSpeed); changed |= Upd(ref _paramSig[5], p.ReleaseSpeed);
            return changed;
        }

        private static bool Upd(ref float slot, float v)
        {
            if (Mathf.Abs(slot - v) <= 1e-5f) return false;
            slot = v;
            return true;
        }
    }
}
