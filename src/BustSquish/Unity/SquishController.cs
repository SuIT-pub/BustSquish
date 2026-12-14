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
        /// <summary>Per region vertex: how deep it may dent (see <see cref="ChestLimit"/>).</summary>
        private float[] _chestLimit = new float[0];
        private bool _chestWallKnown; // the chest walls are measured once per build
        private float[] _chestHeight = new float[0];
        private float _chestWallL = float.NaN, _chestWallR = float.NaN;
        private Vector3[] _deformed = new Vector3[0], _outNrm = new Vector3[0];
        private Vector3[] _gRest = new Vector3[0], _gDef = new Vector3[0], _nRest = new Vector3[0], _nDef = new Vector3[0];
        private bool _easing;
        private bool _settled;
        private readonly Core.StillScene _still = new Core.StillScene();
        /// <summary>Something changed that the still-scene checks do not see: solve again (and wait anew before resting).</summary>
        private void Wake() { _settled = false; _still.Wake(); }

        private float _reloadTime = -1000f;

        /// <summary>Freshly loaded: leave the character alone for a while (see <see cref="Core.LoadSettle"/>).</summary>
        private bool Settling => Core.LoadSettle.Waiting(Time.realtimeSinceStartup, Plugin.LastSceneLoadTime, _reloadTime,
            KKAPI.Studio.SaveLoad.StudioSaveLoadApi.LoadInProgress || KKAPI.Studio.SaveLoad.StudioSaveLoadApi.ImportInProgress);

        private bool _frozen;
        /// <summary>Freeze (Character tab): keep the current shape and compute nothing for this character until
        /// thawed. Not saved; a loaded pose or a new body mesh thaws it.</summary>
        public bool Frozen { get => _frozen; set { if (value == _frozen) return; _frozen = value; if (!value) Wake(); } }
        private float[] _shapeSig = new float[0];
        private int _shapeSigCount = -1;
        private readonly float[] _paramSig = new float[9];

        private readonly ColliderGather _gather = new ColliderGather();
        private readonly BreastForce _force = new BreastForce();
        private readonly BreastGrip _grip = new BreastGrip();
        public BreastGrip Grip => _grip;
        private byte[] _groupSide = new byte[0];
        private float[] _groupFollow = new float[0];
        private float _room;
        private readonly BreastMove _move = new BreastMove();
        /// <summary>What the root bones show of <see cref="_move"/>: calmed, so a breast pressed hard does not tremble.</summary>
        private readonly SteadyMove _shown = new SteadyMove();
        private readonly BreastRoots _roots = new BreastRoots();
        /// <summary>Garments over the breasts.</summary>
        private readonly Clothing.Garments _garments = new Clothing.Garments();
        public Clothing.Garments Garments => _garments;
        private float[] _extraGap = new float[0];
        private float _stiffL, _stiffR, _holdL, _holdR;
        private bool _driveRoots;
        private Vector3 _contactL, _contactR;
        /// <summary>Dev: each breast's give-way by its root bone (skin net only), in chest space.</summary>
        public BreastMove Move => _move;
        public SteadyMove Shown => _shown;
        private readonly Vector3[] _moveTurn = new Vector3[2], _moveSlide = new Vector3[2];
        /// <summary>Dev: gap between the breasts at rest, last solve.</summary>
        public float Room => _room;
        private Vector3[] _groupPos = new Vector3[0], _giveWay = new Vector3[0];
        private Vector3 _pushL, _pushR, _extraL, _extraR;
        public BreastForce Force => _force;
        public Vector3 PushL => _pushL;
        public Vector3 PushR => _pushR;
        private readonly List<Shape> _shapes = new List<Shape>();
        /// <summary>Everything gathered this tick, for the breasts and the other areas.</summary>
        private readonly List<Shape> _allShapes = new List<Shape>();
        /// <summary>Areas besides the breasts (butt, thighs), built with the body mesh.</summary>
        private readonly List<Area> _areas = new List<Area>();
        public IReadOnlyList<Area> Areas => _areas;
        /// <summary>How far around an area's skin things are gathered (world units: 50 mm).</summary>
        private const float AreaReach = 0.5f;
        private readonly Stopwatch _sw = new Stopwatch();

        public readonly TimingStats Timing = new TimingStats();
        /// <summary>Dev: accumulated ms per phase (gather, skin, solve, ease, normals, write) and frame count.</summary>
        public readonly double[] Phase = new double[6];
        public int PhaseFrames;
        /// <summary>Dev: build <see cref="LastMeetInfo"/> (a string every frame: only while a dev command reads it).</summary>
        public static bool WantMeetInfo;
        /// <summary>Dev: ms summed within the solve phase: the skin solve, give-way and grip, the breast move.</summary>
        public readonly double[] SolveParts = new double[3];
        private void Mark(int i) { Phase[i] += _sw.Elapsed.TotalMilliseconds - _phaseT; _phaseT = _sw.Elapsed.TotalMilliseconds; }
        private double _phaseT;
        public IReadOnlyList<Shape> LastShapes => _shapes;

        /// <summary>Dev: called after every frame the solver ran (to record a transition frame by frame).</summary>
        public static System.Action<SquishController>? AfterSolve;
        /// <summary>Dev: called after the push and the breasts' give-way were updated.</summary>
        public static System.Action<SquishController>? AfterMove;
        /// <summary>Dev: called after the areas stepped.</summary>
        public static System.Action<SquishController>? AfterAreas;
        public BreastRoots Roots => _roots;
        public Vector3 Contact(int side) => side == 0 ? _contactL : _contactR;
        public BodyMesh? Body => _body;
        public SquishSolver? Solver => _solver;
        public RegionTopology? Topology => _topo;
        public float[] GroupFollow => _groupFollow;
        public byte[] GroupSide => _groupSide;
        public IReadOnlyList<Shape> LastShapeList => _shapes;
        internal GripSources GatherSources => _gather.Sources;
        public Vector3[] CurrentOffsets => _current;
        /// <summary>Region world positions of the last update (without offsets), for the debug view.</summary>
        /// <summary>Dev: the skinned rest positions of the region (unshifted).</summary>
        public Vector3[] RestPositions => _pos;
        public Vector3[] LastPositions => _pos;
        public Vector3[] LastNormals => _nrm;
        public Vector3[] LastTargets => _target;
        public bool StoodDown => _stoodDown;
        public string LastError => _lastError;

        /// <summary>Per-character switch, saved with the scene; with a preset it is the preset's on/off.</summary>
        public bool SquishEnabled
        {
            get => Preset.EffectiveOn(_enabled);
            set
            {
                if (SquishEnabled == value) return;
                if (Preset.Has) { var s = Preset.Shape; s.On = value; Preset.Shape = s; }
                else _enabled = value;
                if (!value) Release();
            }
        }

        /// <summary>This character's breast preset (name and values, saved with the scene); none: the global config.</summary>
        public readonly Presets.CharacterPreset Preset = new Presets.CharacterPreset();
        /// <summary>Her butt and thigh presets, as <see cref="Preset"/> (no on/off of their own: see <see cref="AreaOn"/>).</summary>
        public readonly Presets.CharacterPreset ButtPreset = new Presets.CharacterPreset(AreaKind.Butt);
        public readonly Presets.CharacterPreset ThighPreset = new Presets.CharacterPreset(AreaKind.Thighs);

        public Presets.CharacterPreset PresetOf(AreaKind kind) =>
            kind == AreaKind.Butt ? ButtPreset : kind == AreaKind.Thighs ? ThighPreset : Preset;

        private IEnumerable<Presets.CharacterPreset> AllPresets => new[] { Preset, ButtPreset, ThighPreset };

        /// <summary>Gives the character a breast preset (or none: null), as picked in the window.</summary>
        public bool ApplyPreset(string? name) => ApplyPreset(AreaKind.Breasts, name);

        /// <summary>Gives the character a preset for an area (or none: null), as picked in the window.</summary>
        public bool ApplyPreset(AreaKind kind, string? name)
        {
            if (kind != AreaKind.Breasts)
            {
                var p = PresetOf(kind);
                if (name == null) p.Clear();
                else if (!p.Apply(name, Plugin.Cfg.Presets)) return false;
                Wake();
                return true;
            }
            bool was = SquishEnabled;
            if (name == null) Preset.ClearKeepingOn(ref _enabled);
            else if (!Preset.Apply(name, Plugin.Cfg.Presets)) return false;
            if (was && !SquishEnabled) Release();
            Wake();
            return true;
        }

        /// <summary>The values an area of hers uses: her preset's (with the global skin thickness for butt and thighs), or
        /// the global config's.</summary>
        public Presets.BreastShape AreaShape(AreaKind kind, Settings cfg)
        {
            if (kind == AreaKind.Breasts) return _shape;
            var s = cfg.Area(kind);
            var p = PresetOf(kind);
            if (!p.Has) return s;
            var own = p.Shape;
            own.On = true;
            own.SkinMm = s.SkinMm;
            return own;
        }

        private bool _newPending, _loadingAtReload;
        private int _reloadFrame;

        private void DecideNewPreset()
        {
            if (!_newPending || Time.frameCount - _reloadFrame <= Presets.CharacterPreset.SceneWindow) return;
            _newPending = false;
            if (Presets.CharacterPreset.CameWithScene(_reloadFrame, Plugin.LastSceneLoadFrame, _loadingAtReload)) return;
            foreach (var p in AllPresets)
            {
                if (p.Has) continue;
                string name = Plugin.Cfg.PresetForNewOf(p.Kind);
                if (name.Length > 0 && p.ApplyForNew(name, Plugin.Cfg.Presets, _enabled))
                    Plugin.Log.LogInfo($"{ChaControl.fileParam.fullname}: added to the scene, gets the {p.Kind} preset for new characters '{name}'");
            }
        }

        /// <summary>The values in use: the preset's or the global config's (refreshed every update).</summary>
        public Presets.BreastShape Shape => _shape;
        private Presets.BreastShape _shape = Presets.BreastShape.Standard;
        private readonly SquishParams _params = new SquishParams();
        private float ChestDent => _shape.ChestDentMm * 0.01f;

        private const string EnabledKey = "enabled", GapLeftKey = "handGapL", GapRightKey = "handGapR";
        private AreaMask _areaOn = AreaMask.Breasts | AreaMask.Butt | AreaMask.Thighs;
        /// <summary>Per character, saved with the scene: which areas BustSquish works on (under the main switch).</summary>
        public bool AreaOn(AreaKind kind) => (_areaOn & Core.Areas.Of(kind)) != 0;
        /// <summary>Whether this character's <paramref name="kind"/> dents now (BustSquish on for her, the area on):
        /// another body pressing there meets her halfway.</summary>
        public bool Dents(AreaKind kind) => Plugin.Cfg.Enabled && SquishEnabled && !_stoodDown && AreaOn(kind) && Built(kind);

        /// <summary>Whether <paramref name="kind"/> is set up to dent (an area turned on can still fail to build).</summary>
        private bool Built(AreaKind kind)
        {
            if (kind == AreaKind.Breasts) return _body != null && _solver != null;
            foreach (var a in _areas) if (a.Kind == kind && a.Built) return true;
            return false;
        }
        public void SetAreaOn(AreaKind kind, bool on)
        {
            var m = on ? _areaOn | Core.Areas.Of(kind) : _areaOn & ~Core.Areas.Of(kind);
            if (m == _areaOn) return;
            _areaOn = m;
            Wake();
        }
        private float _gapL, _gapR;
        private bool _finer = true;

        /// <summary>Per character, saved with the scene: the body mesh is split finer over the butt and thighs (when either
        /// is on), so a dent there gets the detail between fingers. Off takes the split back at once.</summary>
        public bool FinerMesh
        {
            get => _finer;
            set
            {
                if (value == _finer) return;
                _finer = value;
                Release(); // our dent off the mesh first
                if (!value)
                {
                    var smr = ChaControl != null && ChaControl.cmpBody != null ? ChaControl.cmpBody.targetCustom.rendBody as SkinnedMeshRenderer : null;
                    if (smr != null && MeshSplit.Revert(smr)) Plugin.Log.LogInfo($"{ChaControl!.fileParam.fullname}: finer mesh taken back ({smr.sharedMesh.vertexCount} vertices)");
                }
                _guard.Reset(); // our own mesh change is no swap by others
                Wake();
            }
        }
        private readonly List<GrownShape> _grown = new List<GrownShape>();
        private readonly Dictionary<int, int> _handSide = new Dictionary<int, int>();

        /// <summary>Per character, saved with the scene: extra distance (mm) the skin and the fabric keep from the left /
        /// right hand (any character's), on top of the global skin thickness. Corrects a hand that sinks into the breast or
        /// lies under the clothing in a pose.</summary>
        public float HandGapLeftMm { get => _gapL; set { float v = Mathf.Clamp(value, 0f, MaxHandGapMm); if (v != _gapL) { _gapL = v; Wake(); } } }
        public float HandGapRightMm { get => _gapR; set { float v = Mathf.Clamp(value, 0f, MaxHandGapMm); if (v != _gapR) { _gapR = v; Wake(); } } }
        public const float MaxHandGapMm = 20f;

        /// <summary>Puts each hand's shapes in a <see cref="GrownShape"/> by that hand's gap.</summary>
        private void GrowHands()
        {
            if (_gapL <= 0f && _gapR <= 0f) return;
            int used = 0;
            for (int i = 0; i < _shapes.Count; i++)
            {
                int side = HandSide(_shapes[i].SourceId);
                float by = side == 0 ? _gapL : side == 1 ? _gapR : 0f;
                if (by <= 0f) continue;
                if (used == _grown.Count) _grown.Add(new GrownShape());
                var g = _grown[used++];
                g.Set(_shapes[i], by / 100f); // 1 world unit = 100 mm
                _shapes[i] = g;
            }
        }

        /// <summary>0 = left hand, 1 = right hand, -1 = neither (by the shape's source: the wrist or a joint under it).</summary>
        private int HandSide(int sourceId)
        {
            if (sourceId == 0) return -1;
            if (_handSide.TryGetValue(sourceId, out int side)) return side;
            side = -1;
            for (var t = _gather.Sources.Get(sourceId); t != null; t = t.parent)
            {
                if (t.name == "cf_J_Hand_L") { side = 0; break; }
                if (t.name == "cf_J_Hand_R") { side = 1; break; }
            }
            _handSide[sourceId] = side;
            return side;
        }
        private readonly SwapGuard _guard = new SwapGuard();
        private bool _stoodDown;
        private Mesh? _watched;

        /// <summary>Saved only when switched off, so cards and scenes stay clean.</summary>
        protected override void OnCardBeingSaved(GameMode currentGameMode)
        {
            bool anyPreset = Preset.Has || ButtPreset.Has || ThighPreset.Has;
            if (SquishEnabled && _gapL <= 0f && _gapR <= 0f && !anyPreset && _areaOn == (AreaMask.Breasts | AreaMask.Butt | AreaMask.Thighs) && _finer) { SetExtendedData(null); return; }
            // Version 2 only adds the presets (older plugin versions read the rest and ignore them).
            var data = new PluginData { version = anyPreset ? 2 : 1 };
            // The effective on/off, so older versions (which ignore the preset) see a character off by its preset as off.
            if (!SquishEnabled) data.data[EnabledKey] = false;
            foreach (var p in AllPresets) p.Write(data.data);
            if (_gapL > 0f) data.data[GapLeftKey] = _gapL;
            if (_gapR > 0f) data.data[GapRightKey] = _gapR;
            AreaSwitches.Save(_areaOn, data.data);
            AreaSwitches.SaveFiner(_finer, data.data);
            SetExtendedData(data);
        }

        protected override void OnReload(GameMode currentGameMode, bool maintainState)
        {
            ArmCapsules.Forget(ChaControl);
            LegCapsules.Forget(ChaControl);
            BodyShapes.Forget(ChaControl);
            _handSide.Clear();
            _ownLeg.Clear();
            if (_areas.Count == 0) { _areas.Add(new ButtArea()); _areas.Add(new ThighArea(0)); _areas.Add(new ThighArea(1)); } // the butt picks first: the thighs' bones reach into the cheeks
            if (!maintainState)
            {
                var data = GetExtendedData();
                _enabled = !(data != null && data.data.TryGetValue(EnabledKey, out var v) && v is bool b && !b);
                _gapL = data != null && data.data.TryGetValue(GapLeftKey, out var gl) && gl is float fl ? fl : 0f;
                _gapR = data != null && data.data.TryGetValue(GapRightKey, out var gr) && gr is float fr ? fr : 0f;
                foreach (var p in AllPresets) p.Read(data?.data);
                _areaOn = AreaSwitches.Load(data?.data);
                _finer = AreaSwitches.LoadFiner(data?.data);
                // A character added to the scene (not loaded with one) without a preset gets the one for new characters.
                // KKAPI reloads a loaded scene's characters after the load, around its SceneLoad event: decided a few
                // frames later (see DecideNewPreset), when both have happened in whichever order.
                _newPending = false;
                foreach (var p in AllPresets) _newPending |= !p.Has && Plugin.Cfg.PresetForNewOf(p.Kind).Length > 0;
                _reloadFrame = Time.frameCount;
                _loadingAtReload = KKAPI.Studio.SaveLoad.StudioSaveLoadApi.LoadInProgress || KKAPI.Studio.SaveLoad.StudioSaveLoadApi.ImportInProgress;
            }
            _reloadTime = Time.realtimeSinceStartup;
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
            if (ChaControl != null) { ArmCapsules.Forget(ChaControl); LegCapsules.Forget(ChaControl); BodyShapes.Forget(ChaControl); } // deleted: no fits kept for her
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
            _move.Clear(); _shown.Clear(); _roots.Restore();
            _grip.Clear();
            _pushL = _pushR = _extraL = _extraR = Vector3.zero;
            _stiffL = _stiffR = _holdL = _holdR = 0f;
            _garments.Dispose();
            foreach (var a in _areas) a.Unbuild();
            _body?.Dispose();
            _body = null;
            _topo = null;
            _solver = null;
            _easing = false;
            _margin = UnbuiltMargin;
            _bustBones = new Transform[0];
            _needsBuild = true;
        }

        /// <summary>Puts breasts and clothing back as the game draws them and builds everything anew from the character as it
        /// is now: the dent, the breasts' give, the garment bindings. Thaws a frozen character.</summary>
        public void ResetSquish()
        {
            Plugin.Log.LogInfo($"{ChaControl?.fileParam.fullname}: reset");
            _frozen = false;
            Release();
            _stoodDown = false;
            _guard.Reset();
            Wake();
        }

        /// <summary>One update (called by <see cref="SquishScheduler"/>, possibly not every frame).</summary>
        public void Tick()
        {
            try { TickInner(); }
            finally
            {
                // Every area's and garment's writes of this tick go to the GPU once.
                _body?.Flush();
                _garments.Flush();
            }
        }

        private void TickInner()
        {
            LastTickFrame = Time.frameCount;
            float now = Time.unscaledTime;
            _dt = _lastTickTime < 0f ? Time.unscaledDeltaTime : now - _lastTickTime;
            _lastTickTime = now;
            var cha = ChaControl;
            if (cha == null || cha.sex != 1) return;
            var cfg = Plugin.Cfg;
            if (_stoodDown)
            {
                // Watch the body mesh: once nobody has replaced it for a while, take it up again.
                var now2 = Time.realtimeSinceStartup;
                var smr = cha.cmpBody != null ? cha.cmpBody.targetCustom.rendBody as SkinnedMeshRenderer : null;
                var mesh = smr != null ? smr.sharedMesh : null;
                if (mesh != _watched) { _watched = mesh; _guard.StillSwapping(now2); }
                if (!_guard.Rearm(now2)) return;
                _stoodDown = false;
                _needsBuild = true;
                Plugin.Log.LogInfo($"{cha.fileParam.fullname}: body mesh has stayed put, BustSquish takes up again");
            }
            DecideNewPreset();
            _shape = Preset.Has ? Preset.Shape : cfg.Global();
            Settings.Fill(_params, _shape);
            if (!cfg.Enabled || !SquishEnabled || !cha.visibleAll || (cfg.SkipCovered && Covered(cha)) || Settling)
            {
                if (_body != null && _easing)
                {
                    if (!TakeOverForeignShape(cha)) _body!.Restore();
                    // The body shows rest now: so do our offsets (switched on again, the dent eases in from nothing).
                    System.Array.Clear(_current, 0, _current.Length);
                    _easing = false; Wake();
                    _garments.Restore();
                }
                if (_body != null) foreach (var a in _areas) if (a.Busy) a.Release(_body);
                if (_force.Active) _force.Release();
                _grip.Clear();
                _driveRoots = false; // the roots go back to rest (DriveRoots clears the move), not held at the last one
                return;
            }

            // Frozen: the breasts keep the shape they have (the dent rides on the bones, the roots keep their move);
            // nothing is gathered or solved. A new body mesh (clothing state, body edit) thaws them: it holds no dent.
            if (_frozen)
            {
                if (_body == null || _body.IsCurrent) return;
                Frozen = false;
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
            if (_areas.Count == 0) _gather.Collect(cha, area, _shapes);
            else
            {
                foreach (var a in _areas) if (!a.Built && !a.HasAnchors) a.FindAnchors(cha);
                var all = area;
                foreach (var a in _areas) { if (!AreaOn(a.Kind)) continue; var b = a.Reach(AreaReach); if (b.Min.x <= b.Max.x) { all.Encapsulate(b.Min); all.Encapsulate(b.Max); } }
                _allShapes.Clear();
                _gather.Collect(cha, all, _allShapes);
                foreach (var s in _allShapes) if (s.Bounds.Overlaps(area)) _shapes.Add(s);
                _gather.CollectLegs(cha, all, _allShapes);
                // What presses each area (her own legs only where they reach the other thigh).
                _areaPressed = false;
                OwnThighs();
                foreach (var a in _areas)
                {
                    a.Shapes.Clear();
                    if (!AreaOn(a.Kind)) continue;
                    var b = a.Reach(AreaReach);
                    foreach (var s in _allShapes) if (s.Bounds.Overlaps(b) && Presses(s, a, cfg)) a.Shapes.Add(s);
                    _areaPressed |= a.Shapes.Count > 0 || a.Easing;
                }
                // Something presses an area: the body is built now even if nothing touches the breasts.
                if (_needsBuild && _areaPressed) Build(cha);
            }
            if (!AreaOn(AreaKind.Breasts)) _shapes.Clear(); // switched off: nothing presses them, they ease back and rest
            GrowHands();
            Mark(0);
            // The garments, for every area: bound again when what is worn changed (only while something is near).
            if (_body != null && (_shapes.Count > 0 || _areaPressed))
            {
                if (_garments.NeedsRebuild(cha)) RebuildGarments(cha, _body);
                else if (_garmentSettingsSeen != Clothing.Garments.SettingsVersion) GarmentSettingsChanged(_body);
            }
            bool areasBusy = StepAreas(cha, cfg);
            AfterAreas?.Invoke(this);
            return StepBreasts(cha, cfg, area) | areasBusy;
        }

        /// <summary>The other areas: each gets what reaches it and solves on its own.</summary>
        private bool StepAreas(AIChara.ChaControl cha, Settings cfg)
        {
            if (_areas.Count == 0 || _body == null) return false;
            // Another plugin rewrote the body shape in place: take it over before writing (as the breasts do).
            if (_body.InPlace && _body.IsDirty && TakeOverForeignShape(cha)) return false;
            bool busy = false;
            float dt = _dt;
            foreach (var a in _areas)
            {
                if (!a.Built) continue;
                if (!AreaOn(a.Kind)) { if (a.Busy) a.Release(_body); continue; }
                a.GiveWay = AreaShape(a.Kind, cfg).GiveWay;
                double t0 = _sw.Elapsed.TotalMilliseconds;
                if (a.Step(_body, AreaParams(a.Kind, cfg), dt)) { busy = true; a.LastMs = _sw.Elapsed.TotalMilliseconds - t0; }
            }
            return busy;
        }

        /// <summary>Whether a shape may press an area: the character's own legs never press her butt, nor a thigh its own
        /// leg; her other leg presses a thigh with "Legs press each other" (as its fitted capsules: her own leg colliders
        /// are left out there, like her arm colliders for the fitted arm capsules).</summary>
        private bool Presses(Shape s, Area a, Settings cfg)
        {
            int own = OwnLeg(s);
            if (own == NotOwnLeg) return true;
            if (!(a is ThighArea t) || own == OwnLegCollider || !LegPress.Presses(true, own, t.Side, cfg.LegsPressEachOther)) return false;
            // Her other leg presses this thigh only where it reaches it (not just its box): a thigh in an animation
            // otherwise never rests.
            if (!(s is CapsuleShape c)) return false;
            foreach (var th in _ownThigh[t.Side])
                if (LegPress.Near(c.A, c.B, c.Radius, th.A, th.B, th.Radius, LegNear)) return true;
            return false;
        }

        /// <summary>How close (world units: 10 mm) her other leg must come to a thigh's fitted capsule to press it.</summary>
        private const float LegNear = 0.1f;
        private bool _areaPressed;
        private readonly List<CapsuleShape>[] _ownThigh = { new List<CapsuleShape>(), new List<CapsuleShape>() };

        /// <summary>Her own thigh capsules this tick, per side.</summary>
        private void OwnThighs()
        {
            _ownThigh[0].Clear(); _ownThigh[1].Clear();
            foreach (var s in _allShapes)
                if (s is CapsuleShape c && LegCapsules.IsThighPart(s.Part) && OwnLeg(s) != NotOwnLeg) _ownThigh[LegCapsules.SideOfPart(s.Part)].Add(c);
        }

#if DEVTOOLS
        public Transform? SourceOf(Shape s) => _gather.Sources.Get(s.SourceId);
#endif
        private const int NotOwnLeg = -1, OwnLegCollider = 2;
        private readonly Dictionary<int, int> _ownLeg = new Dictionary<int, int>();

        /// <summary>For a shape on this character's own leg: the leg capsule's side (0/1), or <see cref="OwnLegCollider"/>
        /// for a leg collider of hers; <see cref="NotOwnLeg"/> otherwise.</summary>
        private int OwnLeg(Shape s)
        {
            var src = _gather.Sources.Get(s.SourceId);
            if (src == null || !src.IsChildOf(ChaControl.transform)) return NotOwnLeg;
            if (LegCapsules.IsLegPart(s.Part)) return LegCapsules.SideOfPart(s.Part);
            int id = src.GetInstanceID();
            if (_ownLeg.TryGetValue(id, out int v)) return v;
            v = NotOwnLeg;
            for (var t = src; t != null && t != ChaControl.transform; t = t.parent)
            {
                string n = t.name;
                if (n.Contains("Mune") || n.Contains("Spine") || n.Contains("Kosi") || n.Contains("Hips") || n.Contains("Arm") || n.Contains("Hand")) break;
                if (n.Contains("Leg") || n.Contains("Knee") || n.Contains("Foot") || n.Contains("Toe")) { v = OwnLegCollider; break; }
            }
            _ownLeg[id] = v;
            return v;
        }

        /// <summary>The solve settings of an area: her preset's or the global config's (see <see cref="AreaShape"/>).</summary>
        private SquishParams AreaParams(AreaKind kind, Settings cfg)
        {
            Settings.Fill(_areaParams, AreaShape(kind, cfg));
            return _areaParams;
        }
        private readonly SquishParams _areaParams = new SquishParams();

        private bool StepBreasts(AIChara.ChaControl cha, Settings cfg, Box3 area)
        {
            if (_shapes.Count == 0 && !_easing)
            {
                _pushL = _pushR = _extraL = _extraR = Vector3.zero;
                _grip.Clear();
                _garments.Restore(0); // nothing presses: the garments' own skinning (once; a no-op when already at rest)
                if (_force.Active) UpdateForce(cha, cfg, _params);
                return _force.Active;
            }

            if (_needsBuild) Build(cha);
            var body = _body;
            if (body == null) return false;
            var p = _params;

            // Still scene: same pose, same colliders, same settings and the dent already eased in → the mesh is right.
            bool poseChanged = body.PoseChanged(1e-4f); // 0.01 mm: DynamicBone jitter below that is invisible
            bool shapesChanged = ShapesChanged();
            bool paramsChanged = ParamsChanged(p, cfg);
            bool useNet = cfg.SkinNet;
            if (useNet && _force.Active) _force.Release(); // the breasts give way by their root bones (BreastMove), not the physics
            if (!useNet && (_move.Active || _shown.Active)) { _move.Clear(); _shown.Clear(); }
            // Breasts posed by hand (FK on the breast bones in FK, IK or FK&IK mode): the pose is the user's, they do
            // not give way; the skin still dents.
            bool posed = BreastPosedByHand();
            if (posed && (_move.Active || _shown.Active)) { _move.Clear(); _shown.Clear(); }
            _driveRoots = useNet && !posed;
            bool driveSettled = useNet ? _move.Settled && _shown.Settled : _force.Settled;
#if DEVTOOLS
            StillDiag.Count(this, _settled, _move.Settled, _shown.Settled, poseChanged, shapesChanged, paramsChanged, body.WhyBone, body.WhyDelta, _whyShape, _whyShapeDelta);
#endif
            bool resting = _still.Update(poseChanged || shapesChanged || paramsChanged, _dt);
#if DEVTOOLS
            if (resting) StillDiag.Resting++;
#endif
            if (resting || (_settled && driveSettled && (useNet || !_solver!.EasingIn) && !poseChanged && !shapesChanged && !paramsChanged))
            {
                if (!useNet && _force.Active) UpdateForce(cha, cfg, p); // keep our share on top of a force someone rewrites
                return false;
            }

            PhaseFrames++;
            _phaseT = _sw.Elapsed.TotalMilliseconds;
            body.Skin(_pos, _nrm);
            var solvePos = _pos;
            Mark(1);
            if (_net != null) _net.ExtraGap = _garments.Any ? _extraGap : null;
            double sp0 = _sw.Elapsed.TotalMilliseconds;
            bool contact = _shapes.Count > 0 && (useNet ? _net!.Solve(solvePos, _nrm, _shapes, p, _target) : _solver!.Solve(solvePos, _nrm, _shapes, p, _target));
            double sp1 = _sw.Elapsed.TotalMilliseconds; SolveParts[0] += sp1 - sp0;
            var rawPush = useNet ? _net!.RawPush : _solver!.RawPush;
            var rawShape = useNet ? _net!.RawShape : _solver!.RawShape;
            if (!contact) System.Array.Clear(_target, 0, _target.Length);
            AfterSolve?.Invoke(this);
            if (contact)
            {
                if (_groupPos.Length != _topo!.GroupCount) { _groupPos = new Vector3[_topo.GroupCount]; _giveWay = new Vector3[_topo.GroupCount]; }
                _topo.Gather(solvePos, _groupPos);
                BreastPush.GiveWay(rawPush, rawShape, _shapes, _groupPos, _topo.Area, _groupSide, _giveWay, _groupFollow);
                BreastPush.Depth(_giveWay, _topo.Area, _groupSide, _groupFollow, out _pushL, out _pushR);
                BreastPush.ContactPoint(_giveWay, _groupPos, _topo.Area, _groupSide, _groupFollow, out var cL, out var cR);
                float cdt = Mathf.Clamp(_dt, 0f, 0.1f);
                // A breast that has let go starts afresh where it is touched next.
                if (_move.Moved(0) == Vector3.zero) _contactL = Vector3.zero;
                if (_move.Moved(1) == Vector3.zero) _contactR = Vector3.zero;
                _contactL = BreastMove.FollowContact(_contactL, cL, cdt);
                _contactR = BreastMove.FollowContact(_contactR, cR, cdt);
                if (!useNet) _room = RoomAtRest(cfg, false);
                _grip.Update(rawPush, rawShape, _shapes, solvePos, _topo, _groupFollow, _groupSide, _gather.Sources,
                    _shape.GiveWay, cfg.BreastSpring, _shape.Grip, out _extraL, out _extraR);
            }
            else
            {
                _pushL = _pushR = _extraL = _extraR = Vector3.zero;
                _grip.Clear();
            }
            double sp2 = _sw.Elapsed.TotalMilliseconds; SolveParts[1] += sp2 - sp1;
            if (useNet) { if (!posed) UpdateMove(cfg, p); }
            else UpdateForce(cha, cfg, p);
            SolveParts[2] += _sw.Elapsed.TotalMilliseconds - sp2;
            AfterMove?.Invoke(this);
            Mark(2);

            // The ribcage under the skin around the breast dents a few mm; a breast can be pressed flat, not into the chest.
            if (contact && _roots.Bone(0) != null && _roots.Bone(1) != null)
            {
                int nv = _target.Length;
                if (_chestLimit.Length != nv) { _chestLimit = new float[nv]; _chestHeight = new float[nv]; _chestWallKnown = false; }
                WallAndInward(out var wl, out var wr, out _, out _);
                var rl = _roots.RestPosition(0); var rr = _roots.RestPosition(1);
                var side = body.Region.Side;
                for (int i = 0; i < nv; i++) _chestHeight[i] = side[i] == 0 ? Vector3.Dot(_pos[i] - rl, wl) : Vector3.Dot(_pos[i] - rr, wr);
                if (!_chestWallKnown) { ChestLimit.Wall(_chestHeight, body.Region.BustWeight, side, out _chestWallL, out _chestWallR); _chestWallKnown = true; }
                ChestLimit.Limits(_chestHeight, side, _chestWallL, _chestWallR, ChestDent, _chestLimit);
                ChestLimit.Apply(_target, _nrm, _chestLimit, _topo!.Group, _topo.Rep);
            }

            float dt = Mathf.Clamp(_dt, 0f, 0.1f);
            // A stiff garment holds the breast: shallower dent (the rest went into the give-way, see UpdateMove).
            if (_stiffL > 0f || _stiffR > 0f)
            {
                float kl = Clothing.Stiffness.DentScale(_stiffL), kr = Clothing.Stiffness.DentScale(_stiffR);
                var side = body.Region.Side;
                for (int i = 0; i < _target.Length; i++) _target[i] *= side[i] == 0 ? kl : kr;
            }
#if DEVTOOLS
            float gap = 0f; int gi = -1, over01 = 0, over1 = 0;
            for (int i = 0; i < _target.Length; i++)
            {
                float g = (_target[i] - _current[i]).sqrMagnitude;
                if (g > gap) { gap = g; gi = i; }
                if (g > 1e-4f) over01++; // 0.1 mm
                if (g > 1e-2f) over1++;  // 1 mm
            }
            StillDiag.Gaps(Mathf.Sqrt(gap), BreastMove.LastStep);
            StillDiag.Frame(gi, gi >= 0 ? _target[gi].magnitude : 0f, gi >= 0 ? _current[gi].magnitude : 0f, over01, over1, _move.Moved(0), _move.Moved(1), _shapes.Count);
#endif
            _easing = Easing.Step(_current, _target, dt, p.PressSpeed, p.ReleaseSpeed, out bool unchanged);
            Mark(3);
            if (!_easing)
            {
                if (body.IsDirty && TakeOverForeignShape(cha)) return false;
                body.Restore(0); // the breasts' section only: the other areas keep their dents
                // The skin is at rest, but a hand may still press fabric that hangs free (a string, a sweater's underside).
                if (_shapes.Count > 0) _garments.Apply(_current, _pos, _nrm, _shapes, !_roots.AnyMoved); else _garments.Restore(0);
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
            if (TakeOverForeignShape(cha)) return false;
            body.Write(_current, _outNrm);
            _garments.Apply(_current, _pos, _nrm, _shapes, !_roots.AnyMoved);
            Mark(5);
            return true;
        }

        /// <summary>Another plugin wrote a new body shape into the mesh we write in place (HS2ClothesFit fits the body to
        /// each outfit, and re-applies it for a while): take it as the new rest instead of writing our old rest over it.</summary>
        /// <returns>True when it did (the body is rebuilt next tick; write nothing this tick).</returns>
        private bool TakeOverForeignShape(AIChara.ChaControl cha)
        {
            var old = _body;
            if (old == null || !old.InPlace || !old.NewShapeByOthers()) return false;
            old.StripOwnDent();
            old.Abandon();
            _garments.Dispose();
            foreach (var a in _areas) a.Unbuild(); // the butt's bones back too
            _body = null;
            _needsBuild = true;
            _easing = false;
            _bustBones = new Transform[0];
            FindBustBones(cha);
            Plugin.Log.LogInfo($"{cha.fileParam.fullname}: body shape rewritten by another plugin (mesh '{old.Target.name}'), taking it as the new rest");
            if (!_guard.OnSwap(Time.realtimeSinceStartup))
                StandDown("its body shape keeps being rewritten (more than 3 times in 10 s; another plugin?)");
            return true;
        }

        /// <summary>The body renderer no longer shows our clone. Either the game copied the body object (the new
        /// renderer still points at our clone: give it the original back) or it assigned a new mesh.</summary>
        private void Rebind(AIChara.ChaControl cha)
        {
            var old = _body!;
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
                what = "new mesh '" + (now != null ? now.name : "null") + "'" + (stripped > 0 ? $", removed our dent from it ({stripped})" : "")
                    + (old.LastStripLeft > 0 ? $", {old.LastStripLeft} region vertices of it neither our rest nor our dent (up to {old.LastStripLargest:F4} mesh units from rest)" : "");
            }
            // Only now the guard: standing down, too, must not leave our dent in the new mesh (HS2ClothesFit copies the
            // body mesh several times right after loading; the copy would keep the dent as its rest shape).
            if (!_guard.OnSwap(Time.realtimeSinceStartup))
            {
                Plugin.Log.LogInfo($"{cha.fileParam.fullname}: body mesh swapped ({what})");
                StandDown("its body mesh keeps being replaced (more than 3 times in 10 s; another plugin?)");
                return;
            }
            _garments.Dispose();
            foreach (var a in _areas) a.Unbuild(); // the butt's bones back too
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
            if (_body != null && _body.IsCurrent)
            {
                _body.RefreshRestNormals();
                Wake();
                foreach (var a in _areas) a.Wake(); // a resting butt or thigh writes its dent onto the new normals too
            }
        }

#if DEVTOOLS
        private int _whyShape; private float _whyShapeDelta;
        internal string WhyShapeName(int i) => i >= 0 && i < _shapes.Count ? $"#{i} {_shapes[i].GetType().Name} src {_shapes[i].SourceId} ({_gather.Sources.Get(_shapes[i].SourceId)?.name ?? "?"})" : "-";
#endif

        private bool ShapesChanged()
        {
            int n = _shapes.Count * 6;
            bool changed = _shapeSigCount != _shapes.Count;
            if (_shapeSig.Length < n) _shapeSig = new float[n];
            _shapeSigCount = _shapes.Count;
            int o = 0;
#if DEVTOOLS
            _whyShape = -1; _whyShapeDelta = 0f;
#endif
            for (int i = 0; i < _shapes.Count; i++)
            {
                var b = _shapes[i].Bounds;
#if DEVTOOLS
                if (!changed && o + 5 < _shapeSig.Length)
                {
                    float d = Mathf.Max(Mathf.Abs(_shapeSig[o] - b.Min.x), Mathf.Abs(_shapeSig[o + 1] - b.Min.y), Mathf.Abs(_shapeSig[o + 2] - b.Min.z),
                        Mathf.Abs(_shapeSig[o + 3] - b.Max.x), Mathf.Abs(_shapeSig[o + 4] - b.Max.y), Mathf.Abs(_shapeSig[o + 5] - b.Max.z));
                    if (d > _whyShapeDelta) { _whyShapeDelta = d; _whyShape = i; }
                }
#endif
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
            changed |= Upd(ref _paramSig[4], _shape.GiveWay); changed |= Upd(ref _paramSig[5], _shape.Grip);
            changed |= Upd(ref _paramSig[6], cfg.BreastSpring); changed |= Upd(ref _paramSig[7], cfg.ForceSpeed);
            changed |= Upd(ref _paramSig[8], ChestDent);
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
        private float RoomAtRest(Settings cfg, bool useNet)
        {
            if (_grip.Base[0] == null || _grip.Base[1] == null) return 0f;
            var across = (RootRest(1) - RootRest(0)).normalized;
            float now = BreastPush.Room(_groupPos, _groupSide, _groupFollow, across);
            float k = cfg.BreastSpring;
            float moved = k > 0f ? (Vector3.Dot(_force.ShareL, across) - Vector3.Dot(_force.ShareR, across)) / k : 0f;
            return Mathf.Max(now + moved, 0f);
        }
        private Vector3[] _restGroupPos = new Vector3[0];
        private Studio.OCIChar? _oci;

        /// <summary>Whether the breast bones are posed by hand in Studio (FK active for the breast group).</summary>
        private bool BreastPosedByHand()
        {
            if (_oci == null || _oci.charInfo != ChaControl) _oci = KKAPI.Studio.StudioObjectExtensions.GetOCIChar(ChaControl);
            return _oci != null && ChestPosing.InEffect(_oci);
        }
        private float _lastOverlap;
        /// <summary>Dev: the pair of the deepest overlap last solve.</summary>
        public string LastMeetInfo = "";
        private Vector3[] _groupNrm = new Vector3[0];
        /// <summary>Dev: how far the breasts' planned moves passed into each other last solve (world units).</summary>
        public float LastOverlap => _lastOverlap;

        /// <summary>Point <paramref name="p"/> of breast <paramref name="side"/> carried back by our move (the root turned
        /// about <paramref name="pivot"/>, its unmoved place, and slid): where it would be without it.</summary>
        private Vector3 Unmoved(int side, Vector3 p, Vector3 pivot)
        {
            var chest = _roots.Chest;
            if (chest == null) return p;
            var turn = chest.TransformDirection(_shown.Turn(side));
            float rad = turn.magnitude;
            var back = p - chest.TransformVector(_shown.Slide(side)) - pivot;
            if (rad > 1e-7f) back = Quaternion.AngleAxis(-rad * Mathf.Rad2Deg, turn / rad) * back;
            return pivot + back;
        }

        /// <summary>The breast root where it would be without our move.</summary>
        private Vector3 RootRest(int side) => _roots.Bone(side) != null ? _roots.RestPosition(side) : _grip.Base[side]!.position;

        /// <summary>How far our move (turn about the root and slide) has carried group <paramref name="g"/> (world).</summary>
        private Vector3 MovedAt(int side, int g)
        {
            var chest = _roots.Chest;
            if (g < 0 || chest == null) return Vector3.zero;
            var turn = chest.TransformDirection(_shown.Turn(side));
            return Vector3.Cross(turn, _groupPos[g] - RootRest(side)) + chest.TransformVector(_shown.Slide(side));
        }

        /// <summary>Skin net: each breast gives way to what presses it by its root bone (see <see cref="BreastMove"/>):
        /// the pressed point moves Give way of the push, turning the breast about its root and sliding it.</summary>
        private void UpdateMove(Settings cfg, SquishParams p)
        {
            var chest = _roots.Chest;
            if (chest == null) return;
            WallAndInward(out var wallL, out var wallR, out var inL, out var inR);
            float k = cfg.BreastSpring;
            var gl = k > 0f ? _extraL / k : Vector3.zero; // the grip's pull, from force back to movement
            var gr = k > 0f ? _extraR / k : Vector3.zero;
            BreastMove.Targets(_pushL, _pushR, gl, gr, wallL, wallR, Clothing.Stiffness.GiveWay(_shape.GiveWay, _stiffL, _holdL), Clothing.Stiffness.GiveWay(_shape.GiveWay, _stiffR, _holdR), out var tL, out var tR);
            var turnW = new Vector3[2]; var slideW = new Vector3[2]; var pivots = new Vector3[2]; var tips = new Vector3[2];
            for (int s = 0; s < 2; s++)
            {
                var root = _roots.Bone(s);
                if (root == null) continue;
                pivots[s] = _roots.RestPosition(s); // the root where it would be without our move
                var nip = _roots.Tip(s);
                // Tip and contact where they would be without our move: our own turn must not shift the lever it is
                // split by (that fed back into the turn and made a lifted breast wobble).
                var tip = tips[s] = nip != null ? Unmoved(s, nip.position, pivots[s]) : pivots[s] + (s == 0 ? wallL : wallR) * 0.1f;
                var target = s == 0 ? tL : tR;
                if (target == Vector3.zero) continue;
                var contact = s == 0 ? _contactL : _contactR;
                contact = contact == Vector3.zero ? Vector3.Lerp(pivots[s], tip, 0.5f) : Unmoved(s, contact, pivots[s]);
                BreastMove.Split(target, contact, pivots[s], tip, out turnW[s], out slideW[s]);
            }
            // The breasts meet on their shapes: where their inner sides would pass into each other, each gives back half.
            if (_groupPos.Length > 0 && _roots.Bone(0) != null && _roots.Bone(1) != null && (tL != Vector3.zero || tR != Vector3.zero))
            {
                var across = (pivots[1] - pivots[0]).normalized;
                if (_restGroupPos.Length != _groupPos.Length) _restGroupPos = new Vector3[_groupPos.Length];
                // As MovedAt per group, with the per-breast parts (Unity calls) taken once.
                var mt = new Vector3[2]; var ms = new Vector3[2]; var mr = new Vector3[2];
                for (int s = 0; s < 2; s++) { mt[s] = chest.TransformDirection(_shown.Turn(s)); ms[s] = chest.TransformVector(_shown.Slide(s)); mr[s] = RootRest(s); }
                for (int g = 0; g < _groupPos.Length; g++)
                {
                    int s = _groupSide[g] == 0 ? 0 : 1;
                    _restGroupPos[g] = _groupPos[g] - (Vector3.Cross(mt[s], _groupPos[g] - mr[s]) + ms[s]);
                }
                if (_groupNrm.Length != _groupPos.Length) _groupNrm = new Vector3[_groupPos.Length];
                _topo!.Gather(_nrm, _groupNrm);
                float over = BreastMove.MeetOverlap(_restGroupPos, _groupNrm, _groupSide, _groupFollow, across,
                    turnW[0], slideW[0], pivots[0], turnW[1], slideW[1], pivots[1], out int pl, out int pr);
                if (pl >= 0 && WantMeetInfo)
                {
                    var c = chest;
                    var a = _restGroupPos[pl]; var b = _restGroupPos[pr];
                    LastMeetInfo = $"pair gap {Vector3.Dot(b - a, across) * 100f:F0} mm off {((b - a) - across * Vector3.Dot(b - a, across)).magnitude * 100f:F0} mm "
                        + $"L {c.InverseTransformPoint(a) * 100f:F0} n {c.InverseTransformDirection(_groupNrm[pl]):F2} f {_groupFollow[pl]:F2} "
                        + $"R {c.InverseTransformPoint(b) * 100f:F0} n {c.InverseTransformDirection(_groupNrm[pr]):F2} f {_groupFollow[pr]:F2} "
                        + $"movesL {Vector3.Dot(Vector3.Cross(turnW[0], a - pivots[0]) + slideW[0], across) * 100f:F0} movesR {Vector3.Dot(Vector3.Cross(turnW[1], b - pivots[1]) + slideW[1], across) * 100f:F0} mm";
                }
                else LastMeetInfo = "";
                _lastOverlap = over;
                if (over > 0f && pl >= 0)
                {
                    // Each breast is pushed back half at the point where it meets the other, like any push there: near
                    // its tip by turning back, not by sliding the whole breast out into what presses it from outside.
                    BreastMove.GiveBack(ref turnW[0], ref slideW[0], -across * (0.5f * over), _restGroupPos[pl], pivots[0], tips[0]);
                    BreastMove.GiveBack(ref turnW[1], ref slideW[1], across * (0.5f * over), _restGroupPos[pr], pivots[1], tips[1]);
                }
            }
            else _lastOverlap = 0f;
            var turn = new Vector3[2]; var slide = new Vector3[2]; var moved = new Vector3[2];
            for (int s = 0; s < 2; s++)
            {
                turn[s] = chest.InverseTransformDirection(turnW[s]); slide[s] = chest.InverseTransformVector(slideW[s]);
                moved[s] = chest.InverseTransformVector(s == 0 ? tL : tR);
            }
            float speed = BreastPush.LoopSpeed(cfg.ForceSpeed, _shape.GiveWay);
            _move.Ease(turn, slide, moved, Mathf.Clamp(_dt, 0f, 0.1f), speed, p.ReleaseSpeed);
            for (int s = 0; s < 2; s++) { _moveTurn[s] = _move.Turn(s); _moveSlide[s] = _move.Slide(s); }
            _shown.Follow(_moveTurn, _moveSlide, Mathf.Clamp(_dt, 0f, 0.1f));
        }

        /// <summary>Right after the breast physics (see <see cref="BreastRootsDriver"/>): puts the moves on the root bones.</summary>
        public void DriveRoots()
        {
            if (_driveRoots && !_stoodDown) _roots.Apply(_shown);
            else if (_move.Active || _shown.Active) { _move.Clear(); _shown.Clear(); _roots.Apply(_shown); }
            // The butt's cheek bones too: the game writes them every frame (Studio FK), and a character skipped this
            // frame by the scheduler would show its cheeks without the give-way, flickering every other frame.
            foreach (var a in _areas) if (a is ButtArea b) b.HoldMove();
        }

        /// <summary>Dev: each breast's root at rest and the wall it sits on.</summary>
        public void DevWall(out Vector3 rootL, out Vector3 rootR, out Vector3 wallL, out Vector3 wallR)
        {
            WallAndInward(out wallL, out wallR, out _, out _);
            rootL = _roots.Bone(0) != null ? _roots.RestPosition(0) : Vector3.zero;
            rootR = _roots.Bone(1) != null ? _roots.RestPosition(1) : Vector3.zero;
        }

        private void WallAndInward(out Vector3 wallL, out Vector3 wallR, out Vector3 inL, out Vector3 inR)
        {
            var fwd = _grip.Chest != null ? _grip.Chest.forward : transform.forward;
            // Unmoved: our own turn of the root must not tilt the wall it slides on.
            wallL = _roots.Bone(0) != null ? _roots.RestForward(0) : _grip.Base[0] != null ? _grip.Base[0]!.forward : fwd;
            wallR = _roots.Bone(1) != null ? _roots.RestForward(1) : _grip.Base[1] != null ? _grip.Base[1]!.forward : fwd;
            inL = inR = Vector3.zero;
            if (_grip.Base[0] != null && _grip.Base[1] != null)
            {
                var across = RootRest(1) - RootRest(0);
                inL = (across - wallL * Vector3.Dot(across, wallL)).normalized;
                inR = -(across - wallR * Vector3.Dot(across, wallR)).normalized;
            }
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
            _force.Update(cha, _pushL, _pushR, _extraL, _extraR, wallL, wallR, inL, inR, _room, Mathf.Clamp(_dt, 0f, 0.1f), cfg, p, _shape.GiveWay);
        }

        /// <summary>Binds the worn garments to the body region at rest and reads their gaps and stiffness.</summary>
        private int _garmentSettingsSeen = -1;

        /// <summary>A garment's stiffness or gap changed in the window: re-read them, no rebuild.</summary>
        private void GarmentSettingsChanged(BodyMesh body)
        {
            _garmentSettingsSeen = Clothing.Garments.SettingsVersion;
            if (_topo != null)
            {
                if (_extraGap.Length != _topo.GroupCount) _extraGap = new float[_topo.GroupCount];
                _garments.ExtraGapPerGroup(_topo, _extraGap);
            }
            _garments.StiffnessPerSide(body.Region.Side, out _stiffL, out _stiffR, out _holdL, out _holdR);
            foreach (var a in _areas) a.GarmentsBound();
            Wake();
        }

        /// <summary>Garments lie on the old surface; the finer mesh's added vertices under them sit a millimetre under it
        /// (see <see cref="MeshSplit.SinkDepth"/>), bare skin keeps them exact.</summary>
        private void SinkUnderGarments(BodyMesh body)
        {
            var sunk = new HashSet<int>();
            if (_splitFrom < body.RestVertices.Length)
                foreach (var p in _garments.Parts)
                {
                    int[] verts = p.Area == 0 ? body.Region.Vertices
                        : p.Area - 1 < _areas.Count && _areas[p.Area - 1].Section >= 0 ? body.SectionRegion(_areas[p.Area - 1].Section).Vertices : new int[0];
                    for (int s = 0; s < verts.Length; s++)
                        if (verts[s] >= _splitFrom && p.Cover.Covers(s, SinkReach)) sunk.Add(verts[s]);
                }
            int changed = body.SetSunk(sunk, MeshSplit.SinkDepth);
#if DEVTOOLS
            Plugin.Log.LogInfo($"{ChaControl.fileParam.fullname}: finer mesh under garments: {sunk.Count} vertices sunk ({changed} changed), split from {_splitFrom}, parts {_garments.Parts.Count}");
#endif
        }

        /// <summary>Garments farther than this above the skin (world units: 10 mm) leave the finer mesh exact.</summary>
        private const float SinkReach = 0.1f;

        private int _splitFrom = int.MaxValue;

        private void RebuildGarments(AIChara.ChaControl cha, BodyMesh body)
        {
            _garmentSettingsSeen = Clothing.Garments.SettingsVersion;
            // Bind against the breast as the game holds it, not as our give-way turned it: bound in a moved state, the
            // heights and neighbours a garment remembers are wrong for every later frame.
            _roots.FindTwins(cha);
            _roots.Unmoved(() =>
            {
                body.Skin(_pos, _nrm);
                var binds = new List<Clothing.Garments.AreaBind>
                {
                    new Clothing.Garments.AreaBind { Id = 0, Kind = Core.AreaKind.Breasts, Bones = Clothing.Garments.ChestBone, Pos = _pos, Nrm = _nrm },
                };
                for (int i = 0; i < _areas.Count; i++)
                {
                    var a = _areas[i];
                    a.Id = i + 1;
                    a.Garments = _garments;
                    if (!a.Built) continue;
                    a.RestSkin(body, out var ap, out var an);
                    binds.Add(new Clothing.Garments.AreaBind { Id = a.Id, Kind = a.Kind, Bones = a.GarmentBone, MinWeight = Area.GarmentMinWeight, Pos = ap, Nrm = an });
                }
                _garments.Rebuild(cha, binds);
            });
            SinkUnderGarments(body);
            foreach (var a in _areas) a.GarmentsBound();
            if (_topo != null)
            {
                if (_extraGap.Length != _topo.GroupCount) _extraGap = new float[_topo.GroupCount];
                _garments.ExtraGapPerGroup(_topo, _extraGap);
            }
            _garments.StiffnessPerSide(body.Region.Side, out _stiffL, out _stiffR, out _holdL, out _holdR);
            Wake();
        }

        private bool Build(AIChara.ChaControl cha)
        {
            _needsBuild = false;
            var smr = cha.cmpBody.targetCustom.rendBody as SkinnedMeshRenderer;
            if (smr == null || smr.sharedMesh == null) { _lastError = "no body renderer"; return false; }
            // The finer mesh over butt and thighs: only on the character's own runtime mesh (never an asset or a mesh other
            // characters draw too).
            if (_finer && (AreaOn(AreaKind.Butt) || AreaOn(AreaKind.Thighs)) && smr.sharedMesh.GetInstanceID() < 0 && !BodyMesh.SharedWithOthers(smr, smr.sharedMesh))
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                int added = MeshSplit.Split(smr);
                if (added > 0) Plugin.Log.LogInfo($"{cha.fileParam.fullname}: body mesh split finer over butt and thighs (+{added} vertices, {smr.sharedMesh.vertexCount} now, {sw.Elapsed.TotalMilliseconds:0} ms)");
            }
            _splitFrom = MeshSplit.OriginalCount(smr.sharedMesh);
            _body = BodyMesh.TryCreate(smr, out _lastError);
            if (_body == null)
            {
                Plugin.Log.LogWarning($"{cha.fileParam.fullname}: {_lastError}");
                return false;
            }
            _body.Split = MeshSplit.Info(smr.sharedMesh);
            _topo = RegionTopology.Build(_body.RestVertices, _body.Triangles, _body.Region.Vertices);
            _solver = new SquishSolver(_topo, _body.Region.Mask);
            _groupSide = BreastPush.GroupSides(_topo, _body.Region.Side);
            _solver.GroupSide = _groupSide; // a collider between the breasts presses each into itself
            _net = new SkinSolver(_topo, _body.Region.Mask) { GroupSide = _groupSide };
            _groupFollow = BreastPush.GroupValues(_topo, _body.Region.BustWeight);
            int c = _body.Count, g = _topo.GroupCount;
            _pos = new Vector3[c]; _nrm = new Vector3[c]; _target = new Vector3[c]; _current = new Vector3[c]; _chestWallKnown = false;
            _deformed = new Vector3[c]; _outNrm = new Vector3[c];
            _move.Clear(); _shown.Clear(); _roots.Find(cha);
            _gRest = new Vector3[g]; _gDef = new Vector3[g]; _nRest = new Vector3[g]; _nDef = new Vector3[g];
            _easing = false;
            Wake();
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
            foreach (var ar in _areas)
            {
                ar.FindAnchors(cha);
                if (ar.Build(_body)) Plugin.Log.LogInfo($"{cha.fileParam.fullname}: {ar.Kind} region {ar.Count} vertices");
                else Plugin.Log.LogWarning($"{cha.fileParam.fullname}: no {ar.Kind} region ({ar.LastError})");
            }
            return true;
        }
    }
}
