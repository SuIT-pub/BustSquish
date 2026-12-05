using System.Collections.Generic;
using System.Diagnostics;
using BustSquish.Core;
using ExtensibleSaveFormat;
using KKAPI;
using KKAPI.Chara;
using UnityEngine;

namespace BustSquish.Unity
{
    /// <summary>Per character: finds what presses the breasts and dents the body mesh. Ticked by
    /// <see cref="SquishScheduler"/> after DynamicBone, so it sees the final jiggled pose.</summary>
    internal sealed class SquishController : CharaCustomFunctionController
    {
        /// <summary>Every live controller; <see cref="SquishScheduler"/> ticks them.</summary>
        public static readonly List<SquishController> All = new List<SquishController>();
        public int LastTickFrame;
        private float _lastTickTime = -1f;
        /// <summary>Margin around the bust bones before the body is measured (world units, ≈ 20 cm).</summary>
        private const float UnbuiltMargin = 2f;

        private bool _enabled = true;
        private BodyMesh? _body;
        private RegionTopology? _topo;
        private SquishSolver? _solver;
        private SkinSolver? _net;
        public SkinSolver? Net => _net;
        private Transform[] _bustBones = new Transform[0];
        private float _margin = UnbuiltMargin;
        private bool _needsBuild = true;
        private string _lastError = "";

        private Vector3[] _pos = new Vector3[0], _nrm = new Vector3[0], _target = new Vector3[0], _current = new Vector3[0];
        private Vector3[] _deformed = new Vector3[0], _outNrm = new Vector3[0];
        private Vector3[] _gRest = new Vector3[0], _gDef = new Vector3[0], _nRest = new Vector3[0], _nDef = new Vector3[0];
        private bool _easing;
        private bool _settled;
        private float[] _shapeSig = new float[0];
        private int _shapeSigCount = -1;
        private readonly float[] _paramSig = new float[8];

        private readonly ColliderGather _gather = new ColliderGather();
        private readonly BreastForce _force = new BreastForce();
        private readonly BreastGrip _grip = new BreastGrip();
        public BreastGrip Grip => _grip;
        private byte[] _groupSide = new byte[0];
        private float[] _groupFollow = new float[0];
        private float _room;
        /// <summary>Dev: gap between the breasts at rest, last solve.</summary>
        public float Room => _room;
        private Vector3[] _groupPos = new Vector3[0], _giveWay = new Vector3[0];
        private Vector3 _pushL, _pushR, _extraL, _extraR;
        public BreastForce Force => _force;
        public Vector3 PushL => _pushL;
        public Vector3 PushR => _pushR;
        private readonly List<Shape> _shapes = new List<Shape>();
        private readonly Stopwatch _sw = new Stopwatch();

        public readonly TimingStats Timing = new TimingStats();
        /// <summary>Dev: accumulated ms per phase (gather, skin, solve, ease, normals, write) and frame count.</summary>
        public readonly double[] Phase = new double[6];
        public int PhaseFrames;
        private void Mark(int i) { Phase[i] += _sw.Elapsed.TotalMilliseconds - _phaseT; _phaseT = _sw.Elapsed.TotalMilliseconds; }
        private double _phaseT;
        public IReadOnlyList<Shape> LastShapes => _shapes;

        /// <summary>Dev: called after every frame the solver ran (to record a transition frame by frame).</summary>
        public static System.Action<SquishController>? AfterSolve;
        public BodyMesh? Body => _body;
        public SquishSolver? Solver => _solver;
        public RegionTopology? Topology => _topo;
        public float[] GroupFollow => _groupFollow;
        public byte[] GroupSide => _groupSide;
        public IReadOnlyList<Shape> LastShapeList => _shapes;
        internal GripSources GatherSources => _gather.Sources;
        public Vector3[] CurrentOffsets => _current;
        /// <summary>Region world positions of the last update (without offsets), for the debug view.</summary>
        public Vector3[] LastPositions => _pos;
        public Vector3[] LastNormals => _nrm;
        public Vector3[] LastTargets => _target;
        public bool StoodDown => _stoodDown;
        public string LastError => _lastError;

        /// <summary>Per-character switch (Task 7 persists it).</summary>
        public bool SquishEnabled
        {
            get => _enabled;
            set
            {
                if (_enabled == value) return;
                _enabled = value;
                if (!value) Release();
            }
        }

        private const string EnabledKey = "enabled";
        private readonly SwapGuard _guard = new SwapGuard();
        private bool _stoodDown;

        /// <summary>Saved only when switched off, so cards and scenes stay clean.</summary>
        protected override void OnCardBeingSaved(GameMode currentGameMode)
        {
            if (_enabled) { SetExtendedData(null); return; }
            var data = new PluginData { version = 1 };
            data.data[EnabledKey] = false;
            SetExtendedData(data);
        }

        protected override void OnReload(GameMode currentGameMode, bool maintainState)
        {
            ArmCapsules.Forget(ChaControl);
            if (!maintainState)
            {
                var data = GetExtendedData();
                _enabled = !(data != null && data.data.TryGetValue(EnabledKey, out var v) && v is bool b && !b);
            }
            Release();
            _needsBuild = true;
            _stoodDown = false;
            _guard.Reset(); // a reload legitimately swaps the body mesh twice
            ColliderGather.ForceRescan();
        }

        /// <summary>Give the game its mesh back and stop for this character until its next reload.</summary>
        private void StandDown(string why)
        {
            if (_stoodDown) return;
            _stoodDown = true;
            Plugin.Log.LogWarning($"{(ChaControl != null ? ChaControl.fileParam.fullname : "?")}: BustSquish stands down for this character: {why}");
            Release();
        }

        protected override void Start()
        {
            base.Start();
            if (!All.Contains(this)) All.Add(this);
        }

        protected override void OnDestroy()
        {
            All.Remove(this);
            Release();
            base.OnDestroy();
        }

        /// <summary>Whether the body is drawn by any camera this frame.</summary>
        public bool Visible
        {
            get
            {
                var cha = ChaControl;
                var r = cha != null && cha.cmpBody != null ? cha.cmpBody.targetCustom.rendBody : null;
                return r != null && r.isVisible;
            }
        }

        /// <summary>A top or bra is worn over the breasts (state "on").</summary>
        private static bool Covered(AIChara.ChaControl cha)
        {
            var st = cha.fileStatus.clothesState;
            return (cha.IsClothesStateKind(0) && st[0] == 0) || (cha.IsClothesStateKind(2) && st[2] == 0);
        }

        /// <summary>Puts the game's own mesh back and forgets the build.</summary>
        public void Release()
        {
            _force.Release();
            _grip.Clear();
            _pushL = _pushR = _extraL = _extraR = Vector3.zero;
            _body?.Dispose();
            _body = null;
            _topo = null;
            _solver = null;
            _easing = false;
            _margin = UnbuiltMargin;
            _bustBones = new Transform[0];
            _needsBuild = true;
        }

        /// <summary>One update (called by <see cref="SquishScheduler"/>, possibly not every frame).</summary>
        public void Tick()
        {
            LastTickFrame = Time.frameCount;
            float now = Time.unscaledTime;
            _dt = _lastTickTime < 0f ? Time.unscaledDeltaTime : now - _lastTickTime;
            _lastTickTime = now;
            var cha = ChaControl;
            if (cha == null || cha.sex != 1) return;
            var cfg = Plugin.Cfg;
            if (_stoodDown) return;
            if (!cfg.Enabled || !_enabled || !cha.visibleAll || (cfg.SkipCovered && Covered(cha)))
            {
                if (_body != null && _easing) { _body.Restore(); _easing = false; _settled = false; }
                if (_force.Active) _force.Release();
                _grip.Clear();
                return;
            }

            _sw.Reset(); _sw.Start();
            bool busy;
            try { busy = Step(cha, cfg); }
            catch (System.Exception e)
            {
                StandDown("unexpected error " + e);
                return;
            }
            _sw.Stop();
            Timing.Add(_sw.Elapsed.TotalMilliseconds, busy);
        }

        private float _dt;

        private bool Step(AIChara.ChaControl cha, Settings cfg)
        {
            if (_bustBones.Length == 0 && !FindBustBones(cha)) return false;

            // The game swaps the body mesh (load, clothing state, body edits): follow it.
            if (_body != null && !_body.IsCurrent) { Rebind(cha); if (_stoodDown) return false; }

            _phaseT = _sw.Elapsed.TotalMilliseconds;
            _shapes.Clear();
            var area = BustArea();
            _gather.Collect(cha, area, _shapes);
            Mark(0);
            if (_shapes.Count == 0 && !_easing)
            {
                _pushL = _pushR = _extraL = _extraR = Vector3.zero;
                _grip.Clear();
                if (_force.Active) UpdateForce(cha, cfg, cfg.Params);
                return _force.Active;
            }

            if (_needsBuild) Build(cha);
            var body = _body;
            if (body == null) return false;
            var p = cfg.Params;

            // Still scene: same pose, same colliders, same settings and the dent already eased in → the mesh is right.
            bool poseChanged = body.PoseChanged(1e-4f); // 0.01 mm: DynamicBone jitter below that is invisible
            bool shapesChanged = ShapesChanged();
            bool paramsChanged = ParamsChanged(p, cfg);
            bool useNet = cfg.SkinNet;
            if (_settled && _force.Settled && (useNet || !_solver!.EasingIn) && !poseChanged && !shapesChanged && !paramsChanged)
            {
                if (_force.Active) UpdateForce(cha, cfg, p); // keep our share on top of a force someone rewrites
                return false;
            }

            PhaseFrames++;
            _phaseT = _sw.Elapsed.TotalMilliseconds;
            body.Skin(_pos, _nrm);
            Mark(1);
            bool contact = _shapes.Count > 0 && (useNet ? _net!.Solve(_pos, _nrm, _shapes, p, _target) : _solver!.Solve(_pos, _nrm, _shapes, p, _target));
            var rawPush = useNet ? _net!.RawPush : _solver!.RawPush;
            var rawShape = useNet ? _net!.RawShape : _solver!.RawShape;
            if (!contact) System.Array.Clear(_target, 0, _target.Length);
            AfterSolve?.Invoke(this);
            if (contact)
            {
                if (_groupPos.Length != _topo!.GroupCount) { _groupPos = new Vector3[_topo.GroupCount]; _giveWay = new Vector3[_topo.GroupCount]; }
                _topo.Gather(_pos, _groupPos);
                BreastPush.GiveWay(rawPush, rawShape, _shapes, _groupPos, _topo.Area, _groupSide, _giveWay, _groupFollow);
                BreastPush.Depth(_giveWay, _topo.Area, _groupSide, _groupFollow, out _pushL, out _pushR);
                _room = RoomAtRest(cfg);
                _grip.Update(rawPush, rawShape, _shapes, _pos, _topo, _groupFollow, _groupSide, _gather.Sources,
                    cfg.GiveWay, cfg.BreastSpring, cfg.Grip, out _extraL, out _extraR);
            }
            else
            {
                _pushL = _pushR = _extraL = _extraR = Vector3.zero;
                _grip.Clear();
            }
            UpdateForce(cha, cfg, p);
            Mark(2);

            float dt = Mathf.Clamp(_dt, 0f, 0.1f);
            _easing = Easing.Step(_current, _target, dt, p.PressSpeed, p.ReleaseSpeed, out bool unchanged);
            Mark(3);
            if (!_easing)
            {
                body.Restore();
                _settled = true;
                return contact;
            }
            // Settled once a frame changed nothing; this frame still writes (the pose may have moved).
            _settled = unchanged;

            // Normals: keep each vertex's own normal (seams stay split) and add the change of the welded surface
            // normal caused by the dent. Zero marks "untouched" for Write.
            var topo = _topo!;
            topo.Gather(_pos, _gRest);
            topo.Gather(_current, _gDef);
            topo.NormalDelta(_gRest, _gDef, _nDef);
            var grp = topo.Group;
            for (int i = 0; i < _pos.Length; i++)
            {
                var dn = _nDef[grp[i]];
                var o = _current[i];
                if (dn.x == 0f && dn.y == 0f && dn.z == 0f && o.x == 0f && o.y == 0f && o.z == 0f) { _outNrm[i] = Vector3.zero; continue; }
                var n = _nrm[i];
                float x = n.x + dn.x, y = n.y + dn.y, z = n.z + dn.z;
                float len = Mathf.Sqrt(x * x + y * y + z * z);
                _outNrm[i] = len > 1e-12f ? new Vector3(x / len, y / len, z / len) : n;
            }
            Mark(4);
            body.Write(_current, _outNrm);
            Mark(5);
            return true;
        }

        /// <summary>The body renderer no longer shows our clone. Either the game copied the body object (the new
        /// renderer still points at our clone: give it the original back) or it assigned a new mesh.</summary>
        private void Rebind(AIChara.ChaControl cha)
        {
            var old = _body!;
            if (!_guard.OnSwap(Time.realtimeSinceStartup))
            {
                StandDown("its body mesh keeps being replaced (more than 3 times in 10 s; another plugin?)");
                return;
            }
            var smr = cha.cmpBody != null ? cha.cmpBody.targetCustom.rendBody as SkinnedMeshRenderer : null;
            var now = smr != null ? smr.sharedMesh : null;
            string what;
            if (now != null && now == old.Target)
            {
                if (!old.InPlace) smr!.sharedMesh = old.Original;
                what = "renderer replaced";
            }
            else
            {
                // Another plugin or the game (BustNormal.Init) may have copied our mesh while dented: keep the dent out of the new rest shape.
                int stripped = old.IsDirty && now != null ? old.StripDentFrom(now) : 0;
                what = "new mesh '" + (now != null ? now.name : "null") + "'" + (stripped > 0 ? $", removed our dent from it ({stripped})" : "");
            }
            old.Dispose();
            _body = null;
            _needsBuild = true;
            _easing = false;
            _bustBones = new Transform[0];
            FindBustBones(cha);
            Plugin.Log.LogInfo($"{cha.fileParam.fullname}: body mesh swapped ({what}), rebuilding");
        }

        /// <summary>After the game rewrote the body normals (bust size change).</summary>
        public void OnGameWroteNormals()
        {
            if (_body != null && _body.IsCurrent) { _body.RefreshRestNormals(); _settled = false; }
        }

        private bool ShapesChanged()
        {
            int n = _shapes.Count * 6;
            bool changed = _shapeSigCount != _shapes.Count;
            if (_shapeSig.Length < n) _shapeSig = new float[n];
            _shapeSigCount = _shapes.Count;
            int o = 0;
            for (int i = 0; i < _shapes.Count; i++)
            {
                var b = _shapes[i].Bounds;
                changed |= Upd(ref _shapeSig[o++], b.Min.x); changed |= Upd(ref _shapeSig[o++], b.Min.y); changed |= Upd(ref _shapeSig[o++], b.Min.z);
                changed |= Upd(ref _shapeSig[o++], b.Max.x); changed |= Upd(ref _shapeSig[o++], b.Max.y); changed |= Upd(ref _shapeSig[o++], b.Max.z);
            }
            return changed;
        }

        /// <summary>Every setting the solve, the force or the grip reads: a change must wake a still scene.</summary>
        private bool ParamsChanged(SquishParams p, Settings cfg)
        {
            bool changed = false;
            changed |= Upd(ref _paramSig[0], p.Softness); changed |= Upd(ref _paramSig[1], p.BulgeShare);
            changed |= Upd(ref _paramSig[2], p.Skin); changed |= Upd(ref _paramSig[3], p.MaxDepth);
            changed |= Upd(ref _paramSig[4], cfg.GiveWay); changed |= Upd(ref _paramSig[5], cfg.Grip);
            changed |= Upd(ref _paramSig[6], cfg.BreastSpring); changed |= Upd(ref _paramSig[7], cfg.ForceSpeed);
            return changed;
        }

        private static bool Upd(ref float slot, float v)
        {
            if (Mathf.Abs(slot - v) <= 1e-5f) return false;
            slot = v;
            return true;
        }

        private bool FindBustBones(AIChara.ChaControl cha)
        {
            var smr = cha.cmpBody != null ? cha.cmpBody.targetCustom.rendBody as SkinnedMeshRenderer : null;
            if (smr == null) return false;
            var list = new List<Transform>();
            foreach (var b in smr.bones)
                if (b != null && BodyMesh.IsBustBone(b.name)) list.Add(b);
            _bustBones = list.ToArray();
            return _bustBones.Length > 0;
        }

        private Box3 BustArea()
        {
            var box = Box3.Empty;
            foreach (var b in _bustBones) if (b != null) box.Encapsulate(b.position);
            return box.Expanded(_margin);
        }

        /// <summary>Gap between the breasts as they would lie without our shares: measured on the skin as it is (our
        /// shares already moved the breasts), plus how far the shares moved them towards each other.</summary>
        private float RoomAtRest(Settings cfg)
        {
            if (_grip.Base[0] == null || _grip.Base[1] == null) return 0f;
            var across = (_grip.Base[1]!.position - _grip.Base[0]!.position).normalized;
            float now = BreastPush.Room(_groupPos, _groupSide, _groupFollow, across);
            float k = cfg.BreastSpring;
            float moved = k > 0f ? (Vector3.Dot(_force.ShareL, across) - Vector3.Dot(_force.ShareR, across)) / k : 0f;
            return Mathf.Max(now + moved, 0f);
        }

        private void UpdateForce(AIChara.ChaControl cha, Settings cfg, SquishParams p)
        {
            var fwd = _grip.Chest != null ? _grip.Chest.forward : cha.transform.forward;
            var wallL = _grip.Base[0] != null ? _grip.Base[0]!.forward : fwd;
            var wallR = _grip.Base[1] != null ? _grip.Base[1]!.forward : fwd;
            // Towards the other breast, along the chest wall.
            Vector3 inL = Vector3.zero, inR = Vector3.zero;
            if (_grip.Base[0] != null && _grip.Base[1] != null)
            {
                var across = _grip.Base[1]!.position - _grip.Base[0]!.position;
                inL = (across - wallL * Vector3.Dot(across, wallL)).normalized;
                inR = -(across - wallR * Vector3.Dot(across, wallR)).normalized;
            }
            _force.Update(cha, _pushL, _pushR, _extraL, _extraR, wallL, wallR, inL, inR, _room, Mathf.Clamp(_dt, 0f, 0.1f), cfg, p);
        }

        private bool Build(AIChara.ChaControl cha)
        {
            _needsBuild = false;
            var smr = cha.cmpBody.targetCustom.rendBody as SkinnedMeshRenderer;
            if (smr == null || smr.sharedMesh == null) { _lastError = "no body renderer"; return false; }
            _body = BodyMesh.TryCreate(smr, out _lastError);
            if (_body == null)
            {
                Plugin.Log.LogWarning($"{cha.fileParam.fullname}: {_lastError}");
                return false;
            }
            _topo = RegionTopology.Build(_body.RestVertices, _body.Triangles, _body.Region.Vertices);
            _solver = new SquishSolver(_topo, _body.Region.Mask);
            _groupSide = BreastPush.GroupSides(_topo, _body.Region.Side);
            _solver.GroupSide = _groupSide; // a collider between the breasts presses each into itself
            _net = new SkinSolver(_topo, _body.Region.Mask) { GroupSide = _groupSide };
            _groupFollow = BreastPush.GroupValues(_topo, _body.Region.BustWeight);
            int c = _body.Count, g = _topo.GroupCount;
            _pos = new Vector3[c]; _nrm = new Vector3[c]; _target = new Vector3[c]; _current = new Vector3[c];
            _deformed = new Vector3[c]; _outNrm = new Vector3[c];
            _gRest = new Vector3[g]; _gDef = new Vector3[g]; _nRest = new Vector3[g]; _nDef = new Vector3[g];
            _easing = false;
            _settled = false;
            _shapeSigCount = -1;
            FindBustBones(cha);
            _grip.Clear();
            _grip.Find(cha);

            // Measure how far the skin reaches beyond the bone box, for the cheap pre-check.
            _body.Skin(_pos, _nrm);
            var bones = Box3.Empty;
            foreach (var b in _bustBones) bones.Encapsulate(b.position);
            float m = 0f;
            foreach (var v in _pos)
            {
                float dx = Mathf.Max(bones.Min.x - v.x, 0f, v.x - bones.Max.x);
                float dy = Mathf.Max(bones.Min.y - v.y, 0f, v.y - bones.Max.y);
                float dz = Mathf.Max(bones.Min.z - v.z, 0f, v.z - bones.Max.z);
                m = Mathf.Max(m, Mathf.Sqrt(dx * dx + dy * dy + dz * dz));
            }
            _margin = m + 0.2f;
            Plugin.Log.LogInfo($"{cha.fileParam.fullname}: squish region {c} vertices, {g} weld groups, margin {_margin:F2}");
            return true;
        }
    }
}
