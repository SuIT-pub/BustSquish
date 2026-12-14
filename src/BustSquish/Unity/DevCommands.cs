using System.Collections.Generic;
using BustSquish.Core;
using System.Linq;
using System.Text;
using AIChara;
using UnityEngine;

namespace BustSquish.Unity
{
    [DefaultExecutionOrder(29000)] // after DynamicBone, before SquishController
    internal sealed class ProbeFollower : MonoBehaviour
    {
        public Transform Nip = null!, Root = null!;
        public float Offset;
        /// <summary>When set, the probe rides rigidly on this bone (it does not chase the breast).</summary>
        public Transform? Anchor;
        public Vector3 AnchorLocal;
        /// <summary>Glide: added to <see cref="AnchorLocal"/> over time (bone-local units per second), for MoveLeft seconds.</summary>
        public Vector3 MoveLocalPerSecond;
        public float MoveLeft;

        private void LateUpdate()
        {
            if (Anchor != null)
            {
                if (MoveLeft > 0f)
                {
                    float dt = Mathf.Min(Time.deltaTime, MoveLeft);
                    AnchorLocal += MoveLocalPerSecond * dt;
                    MoveLeft -= dt;
                }
                transform.position = Anchor.TransformPoint(AnchorLocal);
                return;
            }
            if (Nip == null || Root == null) return;
            var dir = (Nip.position - Root.position).normalized;
            transform.SetPositionAndRotation(Nip.position + dir * Offset, Quaternion.LookRotation(dir, Vector3.up));
        }
    }

    /// <summary>Dev: turns a breast root bone (cf_J_Mune00_L/R) by a fixed world rotation every frame, either right
    /// before its physics step or after it. Keeps the turn from adding up: the base is what the bone held before we
    /// wrote, unless someone else wrote it since.</summary>
    internal sealed class RootTurner
    {
        public Transform Bone = null!;
        public Transform Spine = null!;
        public Vector3 SpineAxis; // in spine space
        public float Degrees;
        /// <summary>Slide of the bone, in spine space (world units).</summary>
        public Vector3 Move;
        private Quaternion _base, _written;
        private Vector3 _basePos, _writtenPos;
        private bool _has;
        public int Rebased;

        public void Apply()
        {
            if (Bone == null || Spine == null) return;
            var cur = Bone.localRotation; var curPos = Bone.localPosition;
            if (!_has || cur != _written || curPos != _writtenPos) { _base = cur; _basePos = curPos; Rebased++; }
            var worldBase = Bone.parent.rotation * _base;
            var turn = Quaternion.AngleAxis(Degrees, Spine.TransformDirection(SpineAxis));
            Bone.localRotation = Quaternion.Inverse(Bone.parent.rotation) * (turn * worldBase);
            Bone.localPosition = _basePos + Bone.parent.InverseTransformVector(Spine.TransformVector(Move));
            _written = Bone.localRotation; _writtenPos = Bone.localPosition; _has = true;
        }

        public void Restore() { if (_has && Bone != null && Bone.localRotation == _written) { Bone.localRotation = _base; Bone.localPosition = _basePos; } _has = false; }
    }

    [DefaultExecutionOrder(29000)] // after DynamicBone, before SquishController
    internal sealed class RootTurnPost : MonoBehaviour
    {
        public readonly List<RootTurner> Turns = new List<RootTurner>();
        private void LateUpdate() { foreach (var t in Turns) t.Apply(); }
    }

    /// <summary>Dev-job commands for in-game checks (BepInEx/config/BustSquish.devjob.txt).</summary>
    internal static class DevCommands
    {
        private static readonly Dictionary<string, Vector3[]> _garBake = new Dictionary<string, Vector3[]>();
        private static readonly Dictionary<int, Vector3[]> FirstRest = new Dictionary<int, Vector3[]>();
        private static HashSet<int> _lastThrough = new HashSet<int>();
        private static List<int> _lastThroughFresh = new List<int>();
        private static List<string>? _moveTrace;
        private static int _moveLeft;
        private static List<string>? _vt;
        private static int _vtLeft;
        private static Dictionary<string, List<string>>? _mw;
        private static int _mwLeft;
        private static SortedDictionary<string, List<Vector3>>? _wob;
        private static int _wobLeft;
        private static SortedDictionary<string, List<float>>? _jit;
        private static int _jitLeft;
        private static GameObject? _probe;
        private static readonly List<RootTurner> _turns = new List<RootTurner>();
        private static RootTurnPost? _turnPost;
        private static Vector3[]? _snap;

        public static void Register()
        {
            DevJob.Handlers["probe"] = Probe;
            DevMorph.Register();
            DevJob.Handlers["still"] = a => { if (a.Trim() == "reset") { StillDiag.Reset(); return "reset"; } if (a.Trim() == "frames") return StillDiag.FrameLog(); return StillDiag.Report(); };
            DevJob.Handlers["freeze"] = a => string.Join(" | ", Controllers().Select(c => { if (a.Trim() != "") c.Frozen = a.Trim() == "on"; return $"{c.ChaControl.fileParam.fullname}: frozen {c.Frozen}"; }));
            DevJob.Handlers["binddiff"] = a => string.Join(" | ", Controllers().Where(c => a.Trim().Length == 0 || c.ChaControl.fileParam.fullname.Contains(a.Trim())).Select(c =>
            {
                var then = c.Garments.BindPrint;
                var now = BustSquish.Clothing.Garments.Fingerprint(c.ChaControl, then.ContainsKey("skin centre (world, mm)") && c.Body != null ? null : null);
                var diffs = then.Where(kv => kv.Key != "skin centre (world, mm)" && (!now.TryGetValue(kv.Key, out var n) || (n - kv.Value).magnitude > 0.5f))
                    .Select(kv => kv.Key + " " + kv.Value.ToString("F1") + "->" + (now.TryGetValue(kv.Key, out var n2) ? n2.ToString("F1") : "gone"));
                var added = now.Keys.Where(k => !then.ContainsKey(k)).Select(k => "new " + k);
                return c.ChaControl.fileParam.fullname + $" (bound {then.Count}): " + string.Join("; ", diffs.Concat(added).Take(25));
            }));
            DevJob.Handlers["reset"] = a => string.Join(" | ", Controllers().Where(c => a.Trim().Length == 0 || c.ChaControl.fileParam.fullname.Contains(a.Trim())).Select(c => { c.ResetSquish(); return c.ChaControl.fileParam.fullname + " reset"; }));
            DevJob.Handlers["garmentdiag"] = _ => string.Join(" | ", Controllers().Where(c => c.Garments.Parts.Count > 0).Select(c => c.ChaControl.fileParam.fullname + ": " + string.Join("; ", c.Garments.Parts.Select(p => p.Name + " " + p.Mesh.WhatChanged()))));
            DevJob.Handlers["fine"] = a =>
            {
                var t = Core.TwoLevelSkin.Ticks;
                if (a.Trim() == "on" || a.Trim() == "off") Core.TwoLevelSkin.FineOn = a.Trim() == "on";
                if (a.Trim().StartsWith("r ")) Core.FineWindow.Current = float.Parse(a.Trim().Substring(2), System.Globalization.CultureInfo.InvariantCulture) / 100f;
                double f = 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                string r = $"fine {Core.TwoLevelSkin.FineOn} radius {Core.FineWindow.Current * 100f:F0} mm; area phases skin/solve/ease+normals+write/garments {string.Join(" ", Area.PhaseTicks.Select(x => (x * f).ToString("F0")).ToArray())} ms; since last: coarse {t[0] * f:F0} select {t[1] * f:F0} fine {t[2] * f:F0} ms";
                System.Array.Clear(t, 0, 3); System.Array.Clear(Area.PhaseTicks, 0, 4);
                return r;
            };
            DevJob.Handlers["splitinfo"] = _ => string.Join(" | ", Controllers().Select(c =>
            {
                var s = c.Body?.Split;
                if (s == null) return $"{c.ChaControl.fileParam.fullname}: not split";
                int added = s.Parents.Length / 2, ok = 0;
                for (int i = 0; i < added; i++) { int v = s.OriginalCount + i; if (s.Parents[2 * i] < v && s.Parents[2 * i + 1] < v) ok++; }
                return $"{c.ChaControl.fileParam.fullname}: original {s.OriginalCount}, added {added}, parents ok {ok}/{added}, original tris {s.FlatOriginalTriangles.Length / 3}";
            }));
            DevJob.Handlers["timing"] = _ => string.Join(" | ", Controllers().Select(c => $"{c.ChaControl.fileParam.fullname}: {c.Timing}; last busy tick per area: " + string.Join(", ", c.Areas.Select(a => $"{a.Name} {a.LastMs:F2} ms").ToArray())));
            DevJob.Handlers["timing-reset"] = _ => { foreach (var c in Controllers()) { c.Timing.Clear(); System.Array.Clear(c.Phase, 0, 6); c.PhaseFrames = 0; } System.Array.Clear(ColliderGather.PartMs, 0, 3); foreach (var c in Controllers()) if (c.Solver != null) System.Array.Clear(c.Solver.SectionTicks, 0, 6); return "ok"; };
            DevJob.Handlers["solver"] = _ => string.Join(" | ", Controllers().Where(c => c.Solver != null).Select(c =>
                $"near {c.Solver!.LastNear} active {c.Solver.LastActive} iters {c.Solver.LastIters}; sections prep/contact/hops/relax/bulge/out ms total {string.Join(" ", c.Solver.SectionTicks.Select(t => (t * 1000.0 / System.Diagnostics.Stopwatch.Frequency).ToString("F1")))}; gather parts db/unity/fingers total ms {string.Join(" ", ColliderGather.PartMs.Select(x => x.ToString("F2")))}"));
            DevJob.Handlers["phases"] = _ => string.Join(" | ", Controllers().Select(c => c.PhaseFrames == 0 ? "no busy frames"
                : "gather/skin/solve/ease/normals/write ms per busy frame: " + string.Join(" ", c.Phase.Select(x => (x / c.PhaseFrames).ToString("F3"))) + $" (n {c.PhaseFrames})"));
            DevJob.Handlers["net"] = _ => string.Join(" | ", Controllers().Select(c =>
            {
                int n = System.Math.Max(1, c.PhaseFrames);
                var t = Core.SkinSolver.SectionTicks;
                string r = $"per busy frame (n {c.PhaseFrames}): solve {c.SolveParts[0] / n:F2} (near {Ms(t[0]):F2} smooth {Ms(t[1]):F2} collide {Ms(t[2]):F2} stretch {Ms(t[3]):F2} after-near total {Ms(t[4]):F2}) give-way+grip {c.SolveParts[1] / n:F2} move {c.SolveParts[2] / n:F2} ms; substeps {c.Net?.LastSubsteps}; per frame candidates {Core.SkinSolver.CandTotal / n} pushes {Core.SkinSolver.PushTotal / n} behind {Core.SkinSolver.BehindTotal / n}";
                Core.SkinSolver.CandTotal = Core.SkinSolver.PushTotal = Core.SkinSolver.BehindTotal = 0;
                System.Array.Clear(t, 0, t.Length); System.Array.Clear(c.SolveParts, 0, 3); System.Array.Clear(c.Phase, 0, 6); c.PhaseFrames = 0;
                return r;
                double Ms(long x) => x * 1000.0 / System.Diagnostics.Stopwatch.Frequency / n;
            }));
            DevJob.Handlers["sleeves"] = _ => string.Join(" | ", Controllers().Select(c => ArmCapsules.MeasureNow(c.ChaControl)));
            DevJob.Handlers["bust-size"] = BustSize;
            DevJob.Handlers["fingers"] = _ => string.Join(", ", ColliderGather.Characters.Where(c => c != null).Select(c => $"{c.fileParam.fullname}: {FingerCapsules.Count(c)}"));
            DevJob.Handlers["trace"] = _ =>
            {
                if (!ColliderGather.Trace) { ColliderGather.TraceLines.Clear(); ColliderGather.Trace = true; return "tracing next frame; run 'trace' again"; }
                ColliderGather.Trace = false;
                return string.Join("; ", ColliderGather.TraceLines.Distinct());
            };
            DevJob.Handlers["pen"] = _ =>
            {
                var mc = _probe != null ? _probe.GetComponent<MeshCollider>() : null;
                if (mc == null) return "no mesh probe";
                var probe = MeshColliderShape.Probe;
                var sb = new StringBuilder();
                var c = _probe!.transform.position;
                var nip = Controllers().First().ChaControl.GetComponentsInChildren<Transform>(true).First(t => t.name == "cf_J_Mune_Nip02_s_L").position;
                sb.Append($"autoSync {Physics.autoSyncTransforms} autoSim {Physics.autoSimulation}; ");
                for (int pass = 0; pass < 2; pass++)
                {
                if (pass == 1) { Physics.SyncTransforms(); sb.Append(" | after SyncTransforms: "); }
                foreach (var at in new[] { c, nip })
                    foreach (float r in new[] { 0.02f })
                    {
                        probe.radius = r;
                        bool hit = Physics.ComputePenetration(probe, at, Quaternion.identity, mc, mc.transform.position, mc.transform.rotation, out var dir, out float dist);
                        sb.Append($"[at {at} r {r}: {hit} dir {dir} dist {dist:F3}] ");
                    }
                }
                var shape = new MeshColliderShape();
                shape.Set(mc, 10);
                foreach (var at in new[] { c, nip })
                    sb.Append($" [shape at {at}: {shape.Push(at, 0.02f, out var tgt)} move {(tgt - at).magnitude:F3}]");
                sb.Append($" enabled {probe.enabled} active {probe.gameObject.activeInHierarchy} trigger {probe.isTrigger} meshConvex {mc.convex} scale {mc.transform.lossyScale}");
                return sb.ToString();
            };
            DevJob.Handlers["group"] = a =>
            {
                // Dev: select every female character (scene order) and apply a PoseBrowser group (id or name) to them,
                // as "Apply group to characters" does (poses, relative positions and rotations).
                var studio = Studio.Studio.Instance;
                var ocis = Controllers().Select(c => KKAPI.Studio.StudioObjectExtensions.GetOCIChar(c.ChaControl)).Where(o => o != null)
                    .OrderBy(o => o.treeNodeObject.transform.GetSiblingIndex()).ToList();
                if (ocis.Count == 0) return "no characters";
                studio.treeNodeCtrl.SelectSingle(ocis[0].treeNodeObject);
                var add = typeof(Studio.TreeNodeCtrl).GetMethod("AddSelectNode", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
                for (int i = 1; i < ocis.Count; i++) add!.Invoke(studio.treeNodeCtrl, add.GetParameters().Length == 2 ? new object[] { ocis[i].treeNodeObject, false } : new object[] { ocis[i].treeNodeObject });
                var api = System.AppDomain.CurrentDomain.GetAssemblies().Select(x => x.GetType("HS2SandboxPlugin.PoseBrowserExternalApi", false)).FirstOrDefault(t => t != null);
                if (api == null) return "no PoseBrowser";
                var vis = api.GetProperty("IsVisible")?.GetValue(null, null) as bool?;
                if (vis != true) { api.GetMethod("SetVisible")?.Invoke(null, new object[] { true }); return "opened PoseBrowser; run again"; }
                var m = api.GetMethod("TryApplyGroupPoseByPath", new[] { typeof(string) });
                var ok = m?.Invoke(null, new object[] { a.Trim() });
                return $"group '{a.Trim()}' on {string.Join(", ", ocis.Select(o => o.charInfo.fileParam.fullname).ToArray())}: {ok}";
            };
            DevJob.Handlers["jitter"] = a =>
            {
                // jitter <frames>: per character, each area's largest dent and the butt's bone move per step; then how much
                // they swing (sum of |change|, direction reversals, range).
                if (_jit != null && _jitLeft <= 0)
                {
                    var sb = new StringBuilder();
                    foreach (var kv in _jit)
                    {
                        var v = kv.Value; float sum = 0f; int rev = 0; float prevD = 0f;
                        for (int i = 1; i < v.Count; i++) { float d = v[i] - v[i - 1]; sum += Mathf.Abs(d); if (d * prevD < -1e-6f && Mathf.Abs(d) > 0.05f) rev++; if (Mathf.Abs(d) > 1e-6f) prevD = d; }
                        sb.Append($"{kv.Key}: n {v.Count} range {(v.Count > 0 ? v.Min() : 0):F1}..{(v.Count > 0 ? v.Max() : 0):F1} sum|d| {sum:F1} rev {rev} [{string.Join(" ", v.Where((x, i) => i < 60 || i % 10 == 0).Select(x => x.ToString("F1")).ToArray())}] || ");
                    }
                    _jit = null; SquishController.AfterAreas = null; return sb.ToString();
                }
                if (_jit != null && a.Trim() != "stop") return $"sampling, {_jitLeft} left"; if (_jit != null) { _jitLeft = 0; SquishController.AfterAreas = null; return "stopped; run jitter"; }
                _jitLeft = int.TryParse(a.Trim(), out int n) ? n : 180;
                _jit = new SortedDictionary<string, List<float>>();
                SquishController.AfterAreas = c =>
                {
                    if (_jit == null) return;
                    string who = c.ChaControl.fileParam.fullname;
                    void Add(string k, float x) { if (!_jit!.TryGetValue(k, out var l)) _jit[k] = l = new List<float>(); l.Add(x); }
                    Add(who + " breasts", c.CurrentOffsets.Length == 0 ? 0f : c.CurrentOffsets.Max(o => o.magnitude) * 100f);
                    foreach (var ar in c.Areas)
                    {
                        Add(who + " " + ar.Name, ar.MaxOffsetMm);
                        if (ar is ButtArea ba)
                        {
                            var nums = System.Text.RegularExpressions.Regex.Matches(ba.MoveMm, @"-?\d+(\.\d+)?").Cast<System.Text.RegularExpressions.Match>().Select(m => float.Parse(m.Value, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
                            string[] keys = { "move L", "move R", "depth L", "depth R", "follow L", "follow R", "target L", "target R" };
                            for (int q = 0; q < keys.Length && q < nums.Length; q++) Add(who + " butt " + keys[q], keys[q].StartsWith("follow") ? nums[q] * 100f : nums[q]);
                        }
                    }
                    if (c == Controllers().FirstOrDefault()) _jitLeft--;
                    if (_jitLeft <= 0) SquishController.AfterAreas = null;
                };
                return $"sampling {_jitLeft} steps";
            };
            DevJob.Handlers["path"] = a =>
            {
                // path <transform name>: its parent chain on the first character.
                var c = Controllers().FirstOrDefault(); if (c == null) return "no character";
                var t = c.ChaControl.GetComponentsInChildren<Transform>(true).FirstOrDefault(x => x.name == a.Trim());
                if (t == null) return "not found";
                var names = new List<string>(); for (var x = t; x != null && x != c.ChaControl.transform; x = x.parent) names.Add(x.name);
                return string.Join(" < ", names.ToArray());
            };
            DevJob.Handlers["hitfit"] = a =>
            {
                // hitfit: per character, each cf_hit_* DynamicBone collider near breasts/butt/thighs: how many of the
                // character's own skin points lie inside it and how deep (mm): the collider standing out of the skin.
                var sb = new StringBuilder();
                foreach (var c in Controllers())
                {
                    var smr = c.ChaControl.cmpBody != null ? c.ChaControl.cmpBody.targetCustom.rendBody as SkinnedMeshRenderer : null;
                    if (smr == null) continue;
                    var baked = new Mesh(); smr.BakeMesh(baked); var vs = baked.vertices; var tr = smr.transform;
                    for (int i = 0; i < vs.Length; i++) vs[i] = tr.TransformPoint(vs[i]);
                    Object.Destroy(baked);
                    sb.Append(c.ChaControl.fileParam.fullname + ": ");
                    foreach (var dbc in c.ChaControl.GetComponentsInChildren<DynamicBoneCollider>(true))
                    {
                        if (!dbc.name.StartsWith("cf_hit_") || !(dbc.name.Contains("Siri") || dbc.name.Contains("Mune") || dbc.name.Contains("LegUp") || dbc.name.Contains("Kosi"))) continue;
                        var t = dbc.transform; float radius = dbc.m_Radius * Mathf.Abs(t.lossyScale.x); float half = dbc.m_Height * 0.5f - dbc.m_Radius;
                        Core.Shape sh;
                        if (half <= 0f) sh = new Core.SphereShape(t.TransformPoint(dbc.m_Center), radius);
                        else
                        {
                            Vector3 p0 = dbc.m_Center, p1 = dbc.m_Center;
                            if (dbc.m_Direction == DynamicBoneColliderBase.Direction.X) { p0.x -= half; p1.x += half; }
                            else if (dbc.m_Direction == DynamicBoneColliderBase.Direction.Y) { p0.y -= half; p1.y += half; }
                            else { p0.z -= half; p1.z += half; }
                            sh = new Core.CapsuleShape(t.TransformPoint(p0), t.TransformPoint(p1), radius);
                        }
                        var depths = new List<float>();
                        foreach (var v in vs) if (sh.Push(v, 0f, out var tg)) depths.Add((tg - v).magnitude * 100f);
                        depths.Sort();
                        string P(float q) => depths.Count == 0 ? "-" : depths[Mathf.Min(depths.Count - 1, (int)(q * depths.Count))].ToString("F0");
                        sb.Append($"{dbc.name} r {radius * 100f:F0} mm half {Mathf.Max(0f, half) * 100f * Mathf.Abs(t.lossyScale.x):F0}, inside {depths.Count} p50 {P(0.5f)} p90 {P(0.9f)} max {P(1f)} mm, parent {t.parent.name}; ");
                    }
                    sb.Append(" || ");
                }
                return sb.ToString();
            };
            DevJob.Handlers["wobble"] = a =>
            {
                // wobble <frames>: every frame, per character, how far the butt's jiggle bones (cf_J_SiriDam_L/R, the
                // game's physics) and its cheek bones (cf_J_Siri_L/R, our give-way) move relative to the hips (mm);
                // reported as motion per 15 frames.
                if (_wob != null && _wobLeft > 0) return $"recording, {_wobLeft} left";
                if (_wob != null)
                {
                    var sb = new StringBuilder();
                    foreach (var kv in _wob)
                    {
                        var v = kv.Value; var bins = new List<string>();
                        for (int i = 0; i + 1 < v.Count; i += 15) { float sum = 0f; for (int j = i + 1; j < Mathf.Min(v.Count, i + 16); j++) sum += (v[j] - v[j - 1]).magnitude * 100f; bins.Add(sum.ToString("F0")); }
                        sb.Append($"{kv.Key}: {string.Join(" ", bins.ToArray())} || ");
                    }
                    _wob = null; return sb.ToString();
                }
                _wobLeft = int.TryParse(a.Trim(), out int n) ? n : 300;
                _wob = new SortedDictionary<string, List<Vector3>>();
                var cs = Controllers();
                DevJob.PerFrame = () =>
                {
                    foreach (var c in cs)
                    {
                        if (c == null) continue;
                        var tr = c.ChaControl.GetComponentsInChildren<Transform>(true);
                        var kosi = tr.FirstOrDefault(x => x.name == "cf_J_Kosi02"); if (kosi == null) continue;
                        foreach (var nm in new[] { "cf_J_SiriDam_L", "cf_J_SiriDam_R", "cf_J_Siri_L", "cf_J_Siri_R" })
                        {
                            var t = tr.FirstOrDefault(x => x.name == nm); if (t == null) continue;
                            string k = c.ChaControl.fileParam.fullname + " " + nm;
                            if (!_wob!.TryGetValue(k, out var l)) _wob[k] = l = new List<Vector3>();
                            l.Add(kosi.InverseTransformPoint(t.TransformPoint(Vector3.forward * 0.5f)));
                        }
                    }
                    if (--_wobLeft <= 0) DevJob.PerFrame = null;
                };
                return $"recording {_wobLeft} frames";
            };
            DevJob.Handlers["meshwob"] = a =>
            {
                // meshwob <frames>: every frame, the drawn butt skin (baked body mesh, in the hips' frame) of each character:
                // per 15 frames the summed largest per-frame move (mm) and how many skin points turned back (moved
                // against their last move by over 0.2 mm) - jitter shows as turns.
                if (_mw != null && _mwLeft > 0) return $"recording, {_mwLeft} left";
                if (_mw != null) { var r = string.Join(" || ", _mw.Select(kv => kv.Key + ": " + string.Join(" ", kv.Value.ToArray())).ToArray()); _mw = null; return r; }
                _mwLeft = int.TryParse(a.Trim(), out int n) ? n : 300;
                _mw = new Dictionary<string, List<string>>();
                var cs = Controllers();
                var prev = new Dictionary<SquishController, Vector3[]>(); var last = new Dictionary<SquishController, Vector3[]>();
                var acc = new Dictionary<SquishController, float[]>(); int frame = 0;
                var baked = new Mesh();
                DevJob.PerFrame = () =>
                {
                    foreach (var c in cs)
                    {
                        if (c == null) continue;
                        var butt = c.Areas.FirstOrDefault(x => x is ButtArea); if (butt == null || !butt.Built) continue;
                        var smr = c.ChaControl.cmpBody.targetCustom.rendBody as SkinnedMeshRenderer; if (smr == null) continue;
                        var kosi = c.ChaControl.GetComponentsInChildren<Transform>(true).FirstOrDefault(x => x.name == "cf_J_Kosi02"); if (kosi == null) continue;
                        smr.BakeMesh(baked); var vs = baked.vertices; var reg = butt.AreaRegion;
                        var cur = new Vector3[reg.CoreCount];
                        for (int i = 0; i < cur.Length; i++) cur[i] = kosi.InverseTransformPoint(smr.transform.TransformPoint(vs[reg.Vertices[i]]));
                        if (!acc.TryGetValue(c, out var ac)) acc[c] = ac = new float[2];
                        if (last.TryGetValue(c, out var l) && l.Length == cur.Length)
                        {
                            float mx = 0f; int turns = 0;
                            prev.TryGetValue(c, out var pv);
                            for (int i = 0; i < cur.Length; i++)
                            {
                                var d = cur[i] - l[i]; float m = d.magnitude * 100f; if (m > mx) mx = m;
                                if (pv != null && pv.Length == cur.Length) { var d0 = l[i] - pv[i]; if (Vector3.Dot(d, d0) < 0f && m > 0.2f && d0.magnitude * 100f > 0.2f) turns++; }
                            }
                            ac[0] += mx; ac[1] += turns;
                        }
                        prev[c] = last.TryGetValue(c, out var l2) ? l2 : cur; last[c] = cur;
                    }
                    frame++;
                    if (frame % 15 == 0)
                        foreach (var c in cs)
                        {
                            if (c == null || !acc.TryGetValue(c, out var ac)) continue;
                            string k = c.ChaControl.fileParam.fullname;
                            if (!_mw!.TryGetValue(k, out var lst)) _mw[k] = lst = new List<string>();
                            lst.Add($"{ac[0]:F0}/{ac[1]:F0}"); ac[0] = ac[1] = 0f;
                        }
                    if (--_mwLeft <= 0) { DevJob.PerFrame = null; Object.Destroy(baked); }
                };
                return $"recording {_mwLeft} frames";
            };
            DevJob.Handlers["vtrace"] = a =>
            {
                // vtrace <frames>: the first character's butt skin point that moves most between frames; per frame its
                // drawn position (hips' frame, mm), whether the butt area stepped that frame, the cheek bone's local
                // position (mm) and the area's offset at that point (mm).
                if (_vt != null && _vtLeft > 0) return $"recording, {_vtLeft} left";
                if (_vt != null) { var r = string.Join(" ; ", _vt.ToArray()); _vt = null; return r; }
                _vtLeft = int.TryParse(a.Trim(), out int n) ? n : 40;
                _vt = new List<string>();
                var c = Controllers().FirstOrDefault(x => x.ChaControl.fileParam.fullname.StartsWith("Seraphina")) ?? Controllers().First();
                var butt = c.Areas.First(x => x is ButtArea);
                var smr = (SkinnedMeshRenderer)c.ChaControl.cmpBody.targetCustom.rendBody;
                var tr = c.ChaControl.GetComponentsInChildren<Transform>(true);
                var kosi = tr.First(x => x.name == "cf_J_Kosi02"); var siri = tr.First(x => x.name == "cf_J_Siri_R");
                var baked = new Mesh(); Vector3[]? last = null; int pick = -1; int steps0 = butt.Steps;
                string after = "-";
                SquishController.AfterAreas = cc => { if (cc == c) after = $"{Time.frameCount}:{siri.localPosition.x * 100f:F1},{siri.localPosition.y * 100f:F1},{siri.localPosition.z * 100f:F1}"; };
                DevJob.PerFrame = () =>
                {
                    smr.BakeMesh(baked); var vs = baked.vertices; var reg = butt.AreaRegion;
                    var cur = new Vector3[reg.CoreCount];
                    for (int i = 0; i < cur.Length; i++) cur[i] = kosi.InverseTransformPoint(smr.transform.TransformPoint(vs[reg.Vertices[i]]));
                    if (pick < 0 && last != null) { float mx = 0f; for (int i = 0; i < cur.Length; i++) { float m = (cur[i] - last[i]).sqrMagnitude; if (m > mx) { mx = m; pick = i; } } }
                    if (pick >= 0)
                    {
                        var p = cur[pick] * 100f; var lp = siri.localPosition * 100f;
                        var mv = smr.sharedMesh.vertices[reg.Vertices[pick]];
                        _vt!.Add($"f{Time.frameCount} step {butt.Steps - steps0} v{reg.Vertices[pick]} pos {p.x:F1},{p.y:F1},{p.z:F1} bone {lp.x:F1},{lp.y:F1},{lp.z:F1} afterstep {after} meshv {mv.x * 100f:F1},{mv.y * 100f:F1},{mv.z * 100f:F1}");
                    }
                    last = cur;
                    if (--_vtLeft <= 0) { DevJob.PerFrame = null; SquishController.AfterAreas = null; Object.Destroy(baked); }
                };
                return $"recording {_vtLeft} frames";
            };
            DevJob.Handlers["gap"] = a =>
            {
                // gap: between the first two characters, the closest drawn skin points of their butts and of their
                // breasts (mm; baked meshes), and each area's largest dent.
                var cs = Controllers(); if (cs.Length < 2) return "need two characters";
                List<Vector3> Pts(SquishController c, bool butt)
                {
                    var smr = (SkinnedMeshRenderer)c.ChaControl.cmpBody.targetCustom.rendBody; var m = new Mesh(); smr.BakeMesh(m); var vs = m.vertices; Object.Destroy(m);
                    RegionResult? reg = butt ? c.Areas.FirstOrDefault(x => x is ButtArea)?.AreaRegion : c.Body?.Region;
                    var l = new List<Vector3>(); if (reg == null) return l;
                    for (int i = 0; i < reg.CoreCount; i++) l.Add(smr.transform.TransformPoint(vs[reg.Vertices[i]]));
                    return l;
                }
                string Min(List<Vector3> x, List<Vector3> y)
                {
                    if (x.Count == 0 || y.Count == 0) return "-";
                    float best = float.MaxValue; foreach (var p in x) foreach (var q in y) { float d = (p - q).sqrMagnitude; if (d < best) best = d; }
                    return (Mathf.Sqrt(best) * 100f).ToString("F1");
                }
                var sb = new StringBuilder();
                sb.Append($"butt-butt {Min(Pts(cs[0], true), Pts(cs[1], true))} mm, breast-breast {Min(Pts(cs[0], false), Pts(cs[1], false))} mm, butt0-breast1 {Min(Pts(cs[0], true), Pts(cs[1], false))}, breast0-butt1 {Min(Pts(cs[0], false), Pts(cs[1], true))}; ");
                foreach (var c in cs.Take(2))
                {
                    var f = BodySpheresInfo(c);
                    sb.Append($"{c.ChaControl.fileParam.fullname}: breasts max {(c.CurrentOffsets.Length == 0 ? 0f : c.CurrentOffsets.Max(o => o.magnitude) * 100f):F1} mm, " + string.Join(", ", c.Areas.Select(x => $"{x.Name} {x.MaxOffsetMm:F1}").ToArray()) + " " + f + "; ");
                }
                return sb.ToString();
            };
            DevJob.Handlers["unitycols"] = _ =>
            {
                // Dev: every Unity collider overlapping any area of any character, with type, size, trigger, layer and path.
                var seen = new HashSet<int>(); var sb = new StringBuilder();
                foreach (var c in Controllers())
                    foreach (var ar in c.Areas)
                    {
                        var b = ar.Bounds(0.03f); var ctr = (b.Min + b.Max) * 0.5f; var h = (b.Max - b.Min) * 0.5f;
                        foreach (var col in Physics.OverlapBox(ctr, h, Quaternion.identity, ~0, QueryTriggerInteraction.Collide))
                        {
                            if (!seen.Add(col.GetInstanceID())) continue;
                            string path = col.name; for (var t = col.transform.parent; t != null; t = t.parent) path = t.name + "/" + path;
                            var bb = col.bounds; string kind = col.GetType().Name;
                            if (col is SphereCollider sc) kind += $" r={sc.radius:F2} scale={col.transform.lossyScale}";
                            sb.Append($"{kind} trig={col.isTrigger} layer={LayerMask.LayerToName(col.gameObject.layer)}({col.gameObject.layer}) bounds={bb.center} size={bb.size} rb={(col.attachedRigidbody != null)} path={path} || ");
                        }
                    }
                return sb.ToString();
            };
            DevJob.Handlers["toggle"] = a =>
            {
                bool on = a.Trim() != "off";
                foreach (var c in Controllers()) c.SquishEnabled = on;
                return "squish " + (on ? "on" : "off");
            };
            DevJob.Handlers["reload"] = _ =>
            {
                var c = Controllers().FirstOrDefault();
                if (c == null) return "no female character";
                c.ChaControl.Reload();
                return "reloaded " + c.ChaControl.fileParam.fullname + " (check 'state' and the log)";
            };
            DevJob.Handlers["scene-roundtrip"] = _ =>
            {
                var studio = Studio.Studio.Instance;
                string path = System.IO.Path.Combine(UserData.Create("studio/scene"), "_bustsquish_roundtrip.png");
                foreach (var kv in studio.dicObjectCtrl) kv.Value.OnSavePreprocessing();
                studio.sceneInfo.Save(path);
                bool ok = studio.LoadScene(path);
                System.IO.File.Delete(path);
                return $"saved and loaded {path}: {ok} (check 'state' after a few frames)";
            };
            DevJob.Handlers["dup"] = _ =>
            {
                var c = Controllers().FirstOrDefault();
                var oci = c != null ? KKAPI.Studio.StudioObjectExtensions.GetOCIChar(c.ChaControl) : null;
                if (oci == null) return "no female character";
                var studio = Studio.Studio.Instance;
                studio.treeNodeCtrl.SelectSingle(oci.treeNodeObject);
                studio.Duplicate();
                return $"duplicated {c!.ChaControl.fileParam.fullname}; clones {CloneCount()}";
            };
            DevJob.Handlers["delete-last"] = _ =>
            {
                var studio = Studio.Studio.Instance;
                var last = studio.dicObjectCtrl.Values.OfType<Studio.OCIChar>().LastOrDefault();
                if (last == null) return "no character";
                string name = last.charInfo.fileParam.fullname;
                studio.treeNodeCtrl.DeleteNode(last.treeNodeObject);
                return $"deleted {name}; clones before destroy {CloneCount()}";
            };
            DevJob.Handlers["dump"] = path =>
            {
                var cs = Controllers();
                for (int k = 0; k < cs.Length; k++) Dump(cs[k], path.Trim() + "." + k + ".txt");
                int nan = cs.Sum(c => c.CurrentOffsets.Count(o => float.IsNaN(o.x) || float.IsNaN(o.y) || float.IsNaN(o.z)));
                return $"dumped {cs.Length} controllers, NaN offsets {nan}";
            };
            // record <path> <frames>: dumps the first character's state every frame the solver runs, as <path>.f<NNN>.txt.
            // inside: skin as shown (rest + written offsets) lying inside a collider more than 2 mm, by mask.
            DevJob.Handlers["inside"] = _ => string.Join(" | ", Controllers().Select(c =>
            {
                var rest = c.RestPositions; var off = c.CurrentOffsets; var mask = c.Body?.Region.Mask;
                if (mask == null || rest.Length != off.Length) return "no body";
                int n = 0, edge = 0; float deep = 0f; var byPart = new Dictionary<int, int>();
                for (int i = 0; i < rest.Length; i++)
                {
                    if (mask[i] <= 0f) continue;
                    var x = rest[i] + off[i];
                    foreach (var sh in c.LastShapes)
                        if (sh.Push(x, 0f, out var t) && (t - x).magnitude > 0.02f) { n++; if (mask[i] < 0.9f) edge++; deep = Mathf.Max(deep, (t - x).magnitude); byPart.TryGetValue(sh.Part, out var bp); byPart[sh.Part] = bp + 1; break; }
                }
                return $"inside>2mm {n} (at the fading edge {edge}), deepest {deep * 100f:F0} mm, region {rest.Length}" + (byPart.Count > 0 ? " parts " + string.Join(",", byPart.Select(kv => $"{kv.Key}:{kv.Value}")) : "");
            }));
            // fingerin: per finger capsule, the body skin as rendered (every vertex, not only the region) lying inside it.
            DevJob.Handlers["fingerin"] = _ => string.Join(" | ", Controllers().Select(c =>
            {
                var cha = c.ChaControl;
                var smr = cha != null && cha.cmpBody != null ? cha.cmpBody.targetCustom.rendBody as SkinnedMeshRenderer : null;
                var region = c.Body?.Region;
                if (smr == null || smr.sharedMesh == null || region == null) return "no body";
                var inRegion = new Dictionary<int, float>();
                for (int i = 0; i < region.Vertices.Length; i++) inRegion[region.Vertices[i]] = region.Mask[i];
                var mesh = smr.sharedMesh; var bones = smr.bones; var bind = mesh.bindposes; var verts = mesh.vertices; var w = mesh.boneWeights;
                var mat = new Matrix4x4[bones.Length]; var limb = new bool[bones.Length];
                for (int b = 0; b < bones.Length; b++)
                {
                    if (bones[b] == null) continue;
                    mat[b] = bones[b].localToWorldMatrix * bind[b];
                    limb[b] = bones[b].name.StartsWith("cf_J_Hand") || bones[b].name.StartsWith("cf_J_Arm");
                }
                var body = new List<(int v, Vector3 q, string bone)>();
                for (int v = 0; v < verts.Length; v++)
                {
                    var bw = w[v];
                    int top = bw.weight0 >= bw.weight1 && bw.weight0 >= bw.weight2 && bw.weight0 >= bw.weight3 ? bw.boneIndex0
                        : bw.weight1 >= bw.weight2 && bw.weight1 >= bw.weight3 ? bw.boneIndex1 : bw.weight2 >= bw.weight3 ? bw.boneIndex2 : bw.boneIndex3;
                    if (top < 0 || top >= bones.Length || bones[top] == null || limb[top]) continue;
                    var q = Vector3.zero;
                    if (bw.weight0 > 0f) q += mat[bw.boneIndex0].MultiplyPoint3x4(verts[v]) * bw.weight0;
                    if (bw.weight1 > 0f) q += mat[bw.boneIndex1].MultiplyPoint3x4(verts[v]) * bw.weight1;
                    if (bw.weight2 > 0f) q += mat[bw.boneIndex2].MultiplyPoint3x4(verts[v]) * bw.weight2;
                    if (bw.weight3 > 0f) q += mat[bw.boneIndex3].MultiplyPoint3x4(verts[v]) * bw.weight3;
                    body.Add((v, q, bones[top].name));
                }
                var outp = new List<string>();
                foreach (var sh in c.LastShapes)
                {
                    if (!(sh is CapsuleShape) || sh.Part < 0 || sh.Part >= 48) continue;
                    int n = 0, reg = 0, full = 0; float deep = 0f; string bone = "";
                    foreach (var (v, q, bn) in body)
                    {
                        if (!sh.Push(q, 0f, out var t)) continue;
                        float d = (t - q).magnitude;
                        if (d < 0.01f) continue;
                        n++;
                        if (inRegion.TryGetValue(v, out var m)) { reg++; if (m >= 0.9f) full++; }
                        if (d > deep) { deep = d; bone = bn; }
                    }
                    if (n > 0) outp.Add($"f{sh.Part}: {n} in >1mm (region {reg}, full mask {full}) deepest {deep * 100f:F1} mm {bone}");
                }
                return outp.Count == 0 ? "no skin inside finger capsules" : string.Join("; ", outp);
            }));
            // fingermiss: per finger joint of the body mesh, how far its skin lies outside the nearest finger capsule (median,
            // mm; about 0 = the capsule fills the finger) and which capsule parts are near.
            DevJob.Handlers["fingermiss"] = arg => string.Join(" | ", Controllers().Select(c =>
            {
                var cha = c.ChaControl;
                var smr = cha != null && cha.cmpBody != null ? cha.cmpBody.targetCustom.rendBody as SkinnedMeshRenderer : null;
                if (smr == null || smr.sharedMesh == null) return "no body";
                var mesh = smr.sharedMesh; var bones = smr.bones; var bind = mesh.bindposes; var verts = mesh.vertices; var w = mesh.boneWeights;
                var mat = new Matrix4x4[bones.Length];
                for (int b = 0; b < bones.Length; b++) if (bones[b] != null) mat[b] = bones[b].localToWorldMatrix * bind[b];
                var caps = c.LastShapes.Where(sh => sh is CapsuleShape && sh.Part >= 0).Cast<CapsuleShape>().ToList();
                var per = new SortedDictionary<string, List<(float d, int part)>>();
                for (int v = 0; v < verts.Length; v++)
                {
                    var bw = w[v];
                    int top = bw.weight0 >= bw.weight1 && bw.weight0 >= bw.weight2 && bw.weight0 >= bw.weight3 ? bw.boneIndex0
                        : bw.weight1 >= bw.weight2 && bw.weight1 >= bw.weight3 ? bw.boneIndex1 : bw.weight2 >= bw.weight3 ? bw.boneIndex2 : bw.boneIndex3;
                    if (top < 0 || top >= bones.Length || bones[top] == null) continue;
                    string n = bones[top].name;
                    if (!n.StartsWith("cf_J_Hand_") || !n.EndsWith(arg.Trim().ToUpperInvariant() == "L" ? "_L" : "_R")) continue;
                    var q = Vector3.zero;
                    if (bw.weight0 > 0f) q += mat[bw.boneIndex0].MultiplyPoint3x4(verts[v]) * bw.weight0;
                    if (bw.weight1 > 0f) q += mat[bw.boneIndex1].MultiplyPoint3x4(verts[v]) * bw.weight1;
                    if (bw.weight2 > 0f) q += mat[bw.boneIndex2].MultiplyPoint3x4(verts[v]) * bw.weight2;
                    if (bw.weight3 > 0f) q += mat[bw.boneIndex3].MultiplyPoint3x4(verts[v]) * bw.weight3;
                    float best = float.MaxValue; int bp = -1;
                    foreach (var cp in caps)
                    {
                        var ab = cp.B - cp.A; float t = Mathf.Clamp01(Vector3.Dot(q - cp.A, ab) / Mathf.Max(ab.sqrMagnitude, 1e-12f));
                        float d = (q - (cp.A + ab * t)).magnitude - cp.Radius;
                        if (d < best) { best = d; bp = cp.Part; }
                    }
                    if (!per.TryGetValue(n, out var l)) per[n] = l = new List<(float, int)>();
                    l.Add((best, bp));
                }
                return $"caps {caps.Count} parts [{string.Join(",", caps.Select(x => x.Part).OrderBy(x => x))}] ; " + string.Join("; ", per.Select(kv =>
                {
                    var l = kv.Value.OrderBy(x => x.d).ToList();
                    var parts = string.Join(",", l.GroupBy(x => x.part).OrderByDescending(g => g.Count()).Take(2).Select(g => g.Key));
                    return $"{kv.Key.Replace("cf_J_Hand_", "")} n{l.Count} med {l[l.Count / 2].d * 100f:F1} p90 {l[l.Count * 9 / 10].d * 100f:F1} near {parts}";
                }));
            }));
            // fingerfaces: per finger capsule, region triangles (skin as shown) cut by it while none of their corners is inside
            // it more than 1 mm (thin fingers slipping between the skin's vertices), and the deepest such cut.
            DevJob.Handlers["fingerfaces"] = _ => string.Join(" | ", Controllers().Select(c =>
            {
                var topo = c.Topology; var rest = c.RestPositions; var off = c.CurrentOffsets;
                if (topo == null || rest.Length != off.Length) return "no body";
                Vector3 G(int g) { int v = topo.Rep[g]; return rest[v] + off[v]; }
                var outp = new List<string>();
                int total = 0;
                foreach (var sh in c.LastShapes)
                {
                    if (!(sh is CapsuleShape) || sh.Part < 0) continue;
                    int cut = 0; float deep = 0f;
                    var bb = sh.Bounds;
                    for (int t = 0; t + 2 < topo.Triangles.Length; t += 3)
                    {
                        Vector3 p0 = G(topo.Triangles[t]), p1 = G(topo.Triangles[t + 1]), p2 = G(topo.Triangles[t + 2]);
                        var mn = Vector3.Min(p0, Vector3.Min(p1, p2)); var mx = Vector3.Max(p0, Vector3.Max(p1, p2));
                        if (mx.x < bb.Min.x || mn.x > bb.Max.x || mx.y < bb.Min.y || mn.y > bb.Max.y || mx.z < bb.Min.z || mn.z > bb.Max.z) continue;
                        bool corner = false;
                        foreach (var q in new[] { p0, p1, p2 }) if (sh.Push(q, 0f, out var tq) && (tq - q).magnitude > 0.01f) corner = true;
                        if (corner) continue;
                        float best = 0f;
                        for (int i = 0; i <= 8; i++) for (int j = 0; i + j <= 8; j++)
                        {
                            var q = p0 + (p1 - p0) * (i / 8f) + (p2 - p0) * (j / 8f);
                            if (sh.Push(q, 0f, out var tq)) best = Mathf.Max(best, (tq - q).magnitude);
                        }
                        if (best > 0.01f) { cut++; deep = Mathf.Max(deep, best); }
                    }
                    total += cut;
                    if (cut > 0) outp.Add($"{(sh.Part >= 48 ? "arm" + sh.Part : "f" + sh.Part)} r{((CapsuleShape)sh).Radius * 100f:F1}: {cut} faces, {deep * 100f:F1} mm");
                }
                return $"faces cut >1mm with no corner inside: {total}; " + string.Join("; ", outp);
            }));
            // fingerdepth L|R: per finger bone, its skin lying behind the breast skin (nearest region vertex as shown, its
            // normal): count and deepest, mm.
            DevJob.Handlers["fingerdepth"] = arg => string.Join(" | ", Controllers().Select(c =>
            {
                var cha = c.ChaControl;
                var smr = cha != null && cha.cmpBody != null ? cha.cmpBody.targetCustom.rendBody as SkinnedMeshRenderer : null;
                var rest = c.RestPositions; var off = c.CurrentOffsets; var nrm = c.LastNormals;
                if (smr == null || smr.sharedMesh == null || rest.Length != off.Length || nrm.Length != rest.Length) return "no body";
                string sfx = arg.Trim().ToUpperInvariant() == "L" ? "_L" : "_R";
                var mesh = smr.sharedMesh; var bones = smr.bones; var bind = mesh.bindposes; var verts = mesh.vertices; var w = mesh.boneWeights;
                var mat = new Matrix4x4[bones.Length];
                for (int b = 0; b < bones.Length; b++) if (bones[b] != null) mat[b] = bones[b].localToWorldMatrix * bind[b];
                var mask = c.Body?.Region.Mask;
                var per = new SortedDictionary<string, (int n, int behind, float deep, float mask)>();
                for (int v = 0; v < verts.Length; v++)
                {
                    var bw = w[v];
                    int top = bw.weight0 >= bw.weight1 && bw.weight0 >= bw.weight2 && bw.weight0 >= bw.weight3 ? bw.boneIndex0
                        : bw.weight1 >= bw.weight2 && bw.weight1 >= bw.weight3 ? bw.boneIndex1 : bw.weight2 >= bw.weight3 ? bw.boneIndex2 : bw.boneIndex3;
                    if (top < 0 || top >= bones.Length || bones[top] == null) continue;
                    string n = bones[top].name;
                    if (!(n.StartsWith("cf_J_Hand") || n.StartsWith("cf_J_ArmLow") || n.StartsWith("cf_J_ArmElbo")) || !n.EndsWith(sfx)) continue;
                    var q = Vector3.zero;
                    if (bw.weight0 > 0f) q += mat[bw.boneIndex0].MultiplyPoint3x4(verts[v]) * bw.weight0;
                    if (bw.weight1 > 0f) q += mat[bw.boneIndex1].MultiplyPoint3x4(verts[v]) * bw.weight1;
                    if (bw.weight2 > 0f) q += mat[bw.boneIndex2].MultiplyPoint3x4(verts[v]) * bw.weight2;
                    if (bw.weight3 > 0f) q += mat[bw.boneIndex3].MultiplyPoint3x4(verts[v]) * bw.weight3;
                    float best = float.MaxValue; int bi = -1;
                    for (int i = 0; i < rest.Length; i++) { float d = (rest[i] + off[i] - q).sqrMagnitude; if (d < best) { best = d; bi = i; } }
                    per.TryGetValue(n, out var e);
                    e.n++;
                    if (bi >= 0 && Mathf.Sqrt(best) < 0.3f)
                    {
                        float under = -Vector3.Dot(q - (rest[bi] + off[bi]), nrm[bi]);
                        if (under > 0.01f) { e.behind++; if (under > e.deep) { e.deep = under; e.mask = mask != null && bi < mask.Length ? mask[bi] : -1f; } }
                    }
                    per[n] = e;
                }
                return string.Join("; ", per.Where(kv => kv.Value.behind > 0 || !kv.Key.StartsWith("cf_J_Hand_")).Select(kv => $"{kv.Key.Replace("cf_J_Hand_", "")} {kv.Value.behind}/{kv.Value.n} behind, {kv.Value.deep * 100f:F1} mm (mask there {kv.Value.mask:F2})"));
            }));
            // cam N: the scene's saved camera N (1..10), as Studio's camera buttons.
            DevJob.Handlers["cam"] = a =>
            {
                int i = (int)DevJob.F(a) - 1;
                var data = Studio.Studio.Instance.sceneInfo.cameraData;
                if (i < 0 || i >= data.Length || data[i] == null) return "no camera " + a;
                // Via reflection: CameraControl's type drags in Cinemachine, which this plugin does not reference.
                var st = Studio.Studio.Instance;
                var ctrl = st.GetType().GetField("cameraCtrl")?.GetValue(st) ?? st.GetType().GetProperty("cameraCtrl")?.GetValue(st, null);
                var imp = ctrl?.GetType().GetMethod("Import", new[] { data[i].GetType() });
                if (imp == null) return "no camera control";
                imp.Invoke(ctrl, new object[] { data[i] });
                return "camera " + (i + 1);
            };
            DevJob.Handlers["steady"] = a => { Core.SteadyMove.Off = a.Trim() == "off"; return "steady " + !Core.SteadyMove.Off; };
            DevJob.Handlers["holdall"] = a => { Core.SkinSolver.HoldAll = a.Trim() != "off"; return "hold all " + Core.SkinSolver.HoldAll; };
            DevJob.Handlers["holdthin"] = a => { Core.SkinSolver.HoldThin = a.Trim() != "off"; return "hold thin " + Core.SkinSolver.HoldThin; };
            DevJob.Handlers["fingerfit"] = a =>
            {
                if (float.TryParse(a.Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var pct))
                { FingerCapsules.FitPercentile = Mathf.Clamp01(pct); FingerCapsules.Refit(); }
                return "finger fit percentile " + FingerCapsules.FitPercentile;
            };
            DevJob.Handlers["colfit"] = _ => string.Join(" | ", Controllers().Select(c =>
            {
                var cha = c.ChaControl;
                var smr = cha != null && cha.cmpBody != null ? cha.cmpBody.targetCustom.rendBody as SkinnedMeshRenderer : null;
                var rest = c.RestPositions; var off = c.CurrentOffsets;
                if (smr == null || smr.sharedMesh == null || rest.Length != off.Length) return "no body";
                // Arm and hand skin where it is now.
                var mesh = smr.sharedMesh; var bones = smr.bones; var bind = mesh.bindposes; var verts = mesh.vertices; var w = mesh.boneWeights;
                var mat = new Matrix4x4[bones.Length]; var kind = new int[bones.Length];
                for (int b = 0; b < bones.Length; b++)
                {
                    kind[b] = -1;
                    if (bones[b] == null) continue;
                    mat[b] = bones[b].localToWorldMatrix * bind[b];
                    string n = bones[b].name;
                    kind[b] = n.StartsWith("cf_J_ArmUp") ? 0 : n.StartsWith("cf_J_ArmLow") ? 1 : n.StartsWith("cf_J_Hand") ? 2 : -1;
                }
                var arm = new List<Vector3>();
                for (int v = 0; v < verts.Length; v++)
                {
                    var bw = w[v];
                    int top = bw.weight0 >= bw.weight1 && bw.weight0 >= bw.weight2 && bw.weight0 >= bw.weight3 ? bw.boneIndex0
                        : bw.weight1 >= bw.weight2 && bw.weight1 >= bw.weight3 ? bw.boneIndex1 : bw.weight2 >= bw.weight3 ? bw.boneIndex2 : bw.boneIndex3;
                    if (top < 0 || top >= kind.Length || kind[top] < 0) continue;
                    var q = Vector3.zero;
                    if (bw.weight0 > 0f) q += mat[bw.boneIndex0].MultiplyPoint3x4(verts[v]) * bw.weight0;
                    if (bw.weight1 > 0f) q += mat[bw.boneIndex1].MultiplyPoint3x4(verts[v]) * bw.weight1;
                    if (bw.weight2 > 0f) q += mat[bw.boneIndex2].MultiplyPoint3x4(verts[v]) * bw.weight2;
                    if (bw.weight3 > 0f) q += mat[bw.boneIndex3].MultiplyPoint3x4(verts[v]) * bw.weight3;
                    arm.Add(q);
                }
                var outp = new List<string>();
                foreach (var sh in c.LastShapes)
                {
                    if (!(sh is CapsuleShape cap) || sh.Part < 0) continue;
                    Vector3 a = cap.A, ab = cap.B - cap.A; float len2 = Mathf.Max(ab.sqrMagnitude, 1e-12f), r = cap.Radius;
                    // The breast skin nearest to the capsule: which way the breast lies from it.
                    float best = float.MaxValue; Vector3 near = Vector3.zero, axisNear = Vector3.zero;
                    for (int i = 0; i < rest.Length; i++)
                    {
                        var x = rest[i] + off[i];
                        float t = Mathf.Clamp01(Vector3.Dot(x - a, ab) / len2);
                        var ap = a + ab * t; float d = (x - ap).sqrMagnitude;
                        if (d < best) { best = d; near = x; axisNear = ap; }
                    }
                    float gap = Mathf.Sqrt(best) - r;
                    if (gap > 0.15f) continue; // not near the breast
                    var dir = (near - axisNear).normalized;
                    var pro = new List<float>();
                    foreach (var q in arm)
                    {
                        float t = Vector3.Dot(q - a, ab) / len2;
                        if (t < 0.05f || t > 0.95f) continue;
                        var rad = q - (a + ab * t); float d = rad.magnitude;
                        if (d > r + 0.2f || d < 1e-5f || Vector3.Dot(rad / d, dir) < 0.8f) continue;
                        pro.Add(r - d);
                    }
                    pro.Sort();
                    string what = sh.Part >= 60 ? "palm" : sh.Part >= 48 ? new[] { "upper", "fore", "hand" }[(sh.Part - 48) / 2 % 3] : "finger" + sh.Part;
                    outp.Add($"{what} r{r * 100f:F1} sticks out {(pro.Count > 0 ? (pro[pro.Count / 2] * 100f).ToString("F1") : "?")} (n{pro.Count}) breast gap {gap * 100f:F1}");
                }
                return string.Join("; ", outp);
            }));
            DevJob.Handlers["fk-breast"] = a =>
            {
                var c = Controllers().FirstOrDefault();
                var oci = c != null ? KKAPI.Studio.StudioObjectExtensions.GetOCIChar(c.ChaControl) : null;
                if (oci == null) return "no female character";
                bool on = a.Trim() == "on";
                if (on) oci.ActiveKinematicMode(Studio.OICharInfo.KinematicMode.FK, true, false);
                oci.ActiveFK(Studio.OIBoneInfo.BoneGroup.Breast, on);
                if (!on) oci.ActiveKinematicMode(Studio.OICharInfo.KinematicMode.FK, false, false);
                return $"fk {oci.oiCharInfo.enableFK} breast {on}";
            };
            DevJob.Handlers["movetrace"] = a =>
            {
                if (_moveTrace != null && _moveLeft <= 0) { var r = string.Join(" ; ", _moveTrace); _moveTrace = null; return r; }
                if (_moveTrace != null) return $"tracing, {_moveLeft} frames left";
                var who = Controllers().FirstOrDefault();
                if (who == null) return "no character";
                _moveLeft = int.TryParse(a.Trim(), out int n) ? n : 60;
                _moveTrace = new List<string>();
                SquishController.AfterMove = c =>
                {
                    if (c != who || _moveTrace == null) return;
                    var chest = c.Roots.Chest;
                    string Tip(int s)
                    {
                        var t = c.Roots.Tip(s);
                        if (t == null || chest == null) return "?";
                        var q = chest.InverseTransformPoint(t.position) * 100f;
                        return $"{q.x:F1},{q.y:F1},{q.z:F1}";
                    }
                    string Con(int s)
                    {
                        var p = c.Contact(s);
                        if (p == Vector3.zero || chest == null) return "-";
                        var q = chest.InverseTransformPoint(p) * 100f;
                        return $"{q.x:F0},{q.y:F0},{q.z:F0}";
                    }
                    _moveTrace.Add($"{Time.frameCount} cL {Con(0)} cR {Con(1)} pL {c.PushL.magnitude * 100f:F1} pR {c.PushR.magnitude * 100f:F1} tL {c.Move.Turn(0).magnitude * Mathf.Rad2Deg:F2} tR {c.Move.Turn(1).magnitude * Mathf.Rad2Deg:F2} sL {c.Shown.Turn(0).magnitude * Mathf.Rad2Deg:F2} sR {c.Shown.Turn(1).magnitude * Mathf.Rad2Deg:F2} nL {Tip(0)} nR {Tip(1)}");
                    if (--_moveLeft <= 0) SquishController.AfterMove = null;
                };
                return $"tracing {_moveLeft} frames";
            };
            DevJob.Handlers["record"] = a =>
            {
                var v = a.Split(new[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries);
                if (v.Length < 2) return "usage: record <path> <frames>";
                var cs = Controllers();
                if (cs.Length == 0) return "no character";
                string path = v[0]; int left = int.Parse(v[1]), n = 0; var who = cs[0];
                SquishController.AfterSolve = c =>
                {
                    if (c != who) return;
                    Dump(c, path + ".f" + (n++).ToString("D3") + ".txt");
                    if (--left <= 0) SquishController.AfterSolve = null;
                };
                return "recording " + left + " frames";
            };
            DevJob.Handlers["nudge"] = a =>
            {
                // nudge <name start> dx dy dz: moves that character by the offset (world units, 10 = 1 m).
                var v = a.Split(new[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries);
                if (v.Length < 4) return "usage: nudge <name> dx dy dz";
                var oci = Studio.Studio.Instance.dicObjectCtrl.Values.OfType<Studio.OCIChar>().FirstOrDefault(o => o.charInfo.fileParam.fullname.StartsWith(v[0]));
                if (oci == null) return "no character " + v[0];
                oci.objectInfo.changeAmount.pos += new Vector3(DevJob.F(v[1]), DevJob.F(v[2]), DevJob.F(v[3]));
                return $"{oci.charInfo.fileParam.fullname} at {oci.objectInfo.changeAmount.pos}";
            };
            DevJob.Handlers["move-last"] = a =>
            {
                var v = a.Split(new[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries).Select(DevJob.F).ToArray();
                var last = Studio.Studio.Instance.dicObjectCtrl.Values.OfType<Studio.OCIChar>().LastOrDefault();
                if (last == null || v.Length < 4) return "usage: move-last x y z rotY";
                last.objectInfo.changeAmount.pos = new Vector3(v[0], v[1], v[2]);
                last.objectInfo.changeAmount.rot = new Vector3(0f, v[3], 0f);
                return $"moved {last.charInfo.fileParam.fullname} to {last.objectInfo.changeAmount.pos}, rot {v[3]}";
            };
            DevJob.Handlers["nude"] = a =>
            {
                // nude on: every clothing slot off (the game's clothes state); nude off: back on
                var c = Controllers().FirstOrDefault();
                if (c == null) return "no character";
                byte st = a.Trim() == "off" ? (byte)0 : (byte)2;
                c.ChaControl.SetClothesStateAll(st);
                return "clothes state " + st;
            };
            DevJob.Handlers["coord"] = a =>
            {
                var c = Controllers().FirstOrDefault();
                var oci = c != null ? KKAPI.Studio.StudioObjectExtensions.GetOCIChar(c.ChaControl) : null;
                if (oci == null) return "no female character";
                string path = System.IO.Path.Combine(UserData.Path, "coordinate/female/" + a.Trim());
                if (!System.IO.File.Exists(path)) return "no such file " + path;
                oci.LoadClothesFile(path);
                var cha = c!.ChaControl;
                var ids = cha.infoClothes == null ? "" : string.Join(" ", cha.infoClothes.Select((info, slot) => info == null ? "" : $"{slot}:{info.Id}").Where(x => x != "").ToArray());
                return $"coord {a.Trim()}: {ids}";
            };
            DevJob.Handlers["fullcolumn"] = a => { BustSquish.Clothing.GarmentCollide.FullColumn = a.Trim() == "on"; return "full column " + BustSquish.Clothing.GarmentCollide.FullColumn; };
            DevJob.Handlers["clothtime"] = arg =>
            {
                if (arg.Trim() == "detail on" || arg.Trim() == "detail off") { BustSquish.Clothing.GarmentCollide.Detail = arg.Trim() == "detail on"; return "detail " + BustSquish.Clothing.GarmentCollide.Detail; }
                var g = BustSquish.Clothing.Garments.PhaseMs; int n = System.Math.Max(1, BustSquish.Clothing.Garments.PhaseFrames);
                string r = $"garments per frame (n {BustSquish.Clothing.Garments.PhaseFrames}): skin {g[0] / n:F2} follow {g[1] / n:F2} collide {g[2] / n:F2} (push {g[4] / n:F2} keep {g[5] / n:F2} lift {g[6] / n:F2}) write {g[3] / n:F2} ms; near {BustSquish.Clothing.GarmentCollide.NearTicks * 1000.0 / System.Diagnostics.Stopwatch.Frequency / n:F2} under {BustSquish.Clothing.GarmentCollide.UnderTicks * 1000.0 / System.Diagnostics.Stopwatch.Frequency / n:F2} passes {BustSquish.Clothing.GarmentCollide.PassTicks * 1000.0 / System.Diagnostics.Stopwatch.Frequency / n:F2} carry {BustSquish.Clothing.GarmentCollide.CarryTicks * 1000.0 / System.Diagnostics.Stopwatch.Frequency / n:F2} ms, hits {BustSquish.Clothing.GarmentCollide.HitsTotal / n}, visits {BustSquish.Clothing.GarmentCollide.VisitsTotal / n}; shapes {BustSquish.Clothing.GarmentCollide.ShapesTotal / n} passed {BustSquish.Clothing.GarmentCollide.PassedTotal / n} columnshapes {BustSquish.Clothing.GarmentCollide.ColumnShapesTotal / n} marchcalls {BustSquish.Clothing.GarmentCollide.CallsTotal / n}";
                BustSquish.Clothing.GarmentCollide.ShapesTotal = BustSquish.Clothing.GarmentCollide.PassedTotal = BustSquish.Clothing.GarmentCollide.ColumnShapesTotal = BustSquish.Clothing.GarmentCollide.CallsTotal = 0;
                BustSquish.Clothing.GarmentCollide.NearTicks = BustSquish.Clothing.GarmentCollide.UnderTicks = BustSquish.Clothing.GarmentCollide.PassTicks = 0;
                BustSquish.Clothing.GarmentCollide.CarryTicks = BustSquish.Clothing.GarmentCollide.HitsTotal = BustSquish.Clothing.GarmentCollide.VisitsTotal = 0;
                System.Array.Clear(g, 0, g.Length); BustSquish.Clothing.Garments.PhaseFrames = 0;
                return r;
            };
            DevJob.Handlers["clothbake"] = _ =>
            {
                // What Unity draws (BakeMesh) against what we think we drew (our skinning + written offsets).
                string Cmp(BodyMesh m, Vector3[] pos, Vector3[] off, bool[]? only)
                {
                    var baked = new Mesh();
                    m.Renderer.BakeMesh(baked);
                    var v = baked.vertices;
                    Object.Destroy(baked);
                    var tr = m.Renderer.transform;
                    var full = tr.localToWorldMatrix;
                    var noScale = Matrix4x4.TRS(tr.position, tr.rotation, Vector3.one);
                    string One(Matrix4x4 mat)
                    {
                        var d = new List<float>();
                        var verts = m.Region.Vertices;
                        for (int i = 0; i < verts.Length; i++)
                        {
                            if (only != null && !only[i]) continue;
                            d.Add((mat.MultiplyPoint3x4(v[verts[i]]) - (pos[i] + off[i])).magnitude * 100f);
                        }
                        if (d.Count == 0) return "none";
                        d.Sort();
                        return $"median {d[d.Count / 2]:F2} p95 {d[(int)(d.Count * 0.95f)]:F2} max {d[d.Count - 1]:F2} mm (n {d.Count})";
                    }
                    return $"scaled: {One(full)} | unscaled: {One(noScale)}";
                }
                var sb = new System.Text.StringBuilder();
                foreach (var c in Controllers())
                {
                    if (c.Body != null) sb.Append("body ").Append(Cmp(c.Body, c.LastPositions, c.CurrentOffsets, null)).Append(" || ");
                    foreach (var p in c.Garments.Parts) sb.Append(p.Mesh.Renderer.name).Append(' ').Append(Cmp(p.Mesh, p.Pos, p.Off, p.Bound)).Append(" || ");
                }
                return sb.ToString();
            };
            DevJob.Handlers["bodymeshinfo"] = _ => string.Join(" | ", Controllers().Select(c =>
            {
                // The body renderer's mesh as it is (whoever wrote it): which mesh, a checksum of the vertices in front of
                // the chest, and the blend shapes that are on.
                var smr = c.ChaControl.cmpBody != null ? c.ChaControl.cmpBody.targetCustom.rendBody as SkinnedMeshRenderer : null;
                if (smr == null || smr.sharedMesh == null) return "no body";
                var m = smr.sharedMesh; var v = m.vertices;
                double sx = 0, sy = 0, sz = 0; int n = 0;
                double ax = 0, ay = 0, az = 0;
                var b = m.bounds;
                for (int i = 0; i < v.Length; i++)
                {
                    ax += v[i].x * v[i].x; ay += v[i].y; az += v[i].z;
                    if (v[i].z > b.center.z && v[i].y > b.min.y + 0.68f * b.size.y && v[i].y < b.min.y + 0.8f * b.size.y) { sx += v[i].x * v[i].x; sy += v[i].y; sz += v[i].z; n++; }
                }
                var on = new System.Text.StringBuilder();
                for (int k = 0; k < m.blendShapeCount; k++) { float w = smr.GetBlendShapeWeight(k); if (w != 0f) on.Append($" {m.GetBlendShapeName(k)}={w:F0}"); }
                return $"{c.ChaControl.fileParam.fullname}: mesh '{m.name}' id {m.GetInstanceID()} verts {v.Length} all {ax:F2} {ay:F2} {az:F2} chest n {n} sum {sx:F3} {sy:F3} {sz:F3}; shapes on:{on}";
            }).ToArray());
            DevJob.Handlers["hipbones"] = _ => string.Join(" | ", Controllers().Take(1).Select(c =>
            {
                // The butt's bone chain: per bone its parent, how much body skin it carries, whether a DynamicBone moves
                // it, and how far the butt skin moves (mean/max mm over vertices weighted to cf_J_Siri_s_*) when the bone
                // turns 5 degrees about its local x (baked, then turned back).
                var cha = c.ChaControl;
                var smr = cha.cmpBody != null ? cha.cmpBody.targetCustom.rendBody as SkinnedMeshRenderer : null;
                if (smr == null || smr.sharedMesh == null) return "no body";
                var bones = smr.bones; var bw = smr.sharedMesh.boneWeights;
                var idx = new Dictionary<Transform, int>();
                for (int i = 0; i < bones.Length; i++) if (bones[i] != null) idx[bones[i]] = i;
                var driven = new HashSet<Transform>();
                foreach (var d in cha.GetComponentsInChildren<DynamicBone_Ver02>(true)) foreach (var t in d.Bones) if (t != null) driven.Add(t);
                foreach (var d in cha.GetComponentsInChildren<DynamicBone>(true)) if (d.m_Root != null) foreach (var t in d.m_Root.GetComponentsInChildren<Transform>()) driven.Add(t);
                var butt = new List<int>();
                for (int v = 0; v < bw.Length; v++)
                {
                    var w = bw[v]; float s = 0f;
                    void A(int i, float x) { if (i >= 0 && i < bones.Length && bones[i] != null && bones[i].name.StartsWith("cf_J_Siri_s_L")) s += x; }
                    A(w.boneIndex0, w.weight0); A(w.boneIndex1, w.weight1); A(w.boneIndex2, w.weight2); A(w.boneIndex3, w.weight3);
                    if (s > 0.05f) butt.Add(v);
                }
                var baked = new Mesh(); var baked2 = new Mesh();
                var sb = new System.Text.StringBuilder($"{cha.fileParam.fullname}: butt verts {butt.Count};");
                Transform? start = null;
                foreach (var t in cha.GetComponentsInChildren<Transform>(true)) if (t.name == "cf_J_Siri_s_L") start = t;
                var chain = new List<Transform>();
                for (var t = start; t != null && t.name != "cf_J_Hips"; t = t.parent) chain.Add(t);
                foreach (var t in cha.GetComponentsInChildren<Transform>(true)) if (t.name == "cf_J_SiriDam_L" || t.name == "cf_J_Siri_L" || t.name == "cf_J_SiriDam01_L") if (!chain.Contains(t)) chain.Add(t);
                foreach (var t in chain)
                {
                    int cnt = 0; float sum = 0f;
                    if (idx.TryGetValue(t, out int bi))
                        foreach (var w in bw)
                        {
                            if (w.boneIndex0 == bi) { cnt++; sum += w.weight0; } else if (w.boneIndex1 == bi) { cnt++; sum += w.weight1; }
                            else if (w.boneIndex2 == bi) { cnt++; sum += w.weight2; } else if (w.boneIndex3 == bi) { cnt++; sum += w.weight3; }
                        }
                    smr.BakeMesh(baked); var p0 = baked.vertices;
                    var rot = t.localRotation; t.localRotation = rot * Quaternion.Euler(5f, 0f, 0f);
                    smr.BakeMesh(baked2); var p1 = baked2.vertices; t.localRotation = rot;
                    float mean = 0f, max = 0f;
                    foreach (int v in butt) { float d = (p1[v] - p0[v]).magnitude * 100f; mean += d; max = Mathf.Max(max, d); }
                    if (butt.Count > 0) mean /= butt.Count;
                    sb.Append($" {t.name}<-{(t.parent != null ? t.parent.name : "-")} skin {cnt}/{sum:F0} {(driven.Contains(t) ? "PHYS" : "free")} 5deg {mean:F1}/{max:F1}mm;");
                }
                Object.Destroy(baked); Object.Destroy(baked2);
                return sb.ToString();
            }).ToArray());
            DevJob.Handlers["areas"] = _ => string.Join(" | ", Controllers().Select(c => c.ChaControl.fileParam.fullname + ": " +
                string.Join("; ", c.Areas.Select(a => $"{a.Name} on {c.AreaOn(a.Kind)} built {a.Built} verts {a.Count} shapes {a.Shapes.Count} easing {a.Easing} max {a.MaxOffsetMm:F1} mm last {a.LastMs:F2} ms window {a.LastWindow}" + (a is ButtArea ba ? " move " + ba.MoveMm + " mm" : "") + (a.LastError.Length > 0 ? " err " + a.LastError : ""))
                .ToArray())));
            DevJob.Handlers["renderers"] = _ => string.Join(" | ", Controllers().Take(1).Select(c =>
                string.Join("; ", c.ChaControl.GetComponentsInChildren<Renderer>(false).Where(r => r.enabled && r.gameObject.activeInHierarchy)
                    .Select(r => $"{r.name}<{(r.transform.parent != null ? r.transform.parent.name : "")}> {(r is SkinnedMeshRenderer sk && sk.sharedMesh != null ? sk.sharedMesh.name + " v" + sk.sharedMesh.vertexCount : r.GetType().Name)} y{r.bounds.min.y:F1}..{r.bounds.max.y:F1}").ToArray())));
            DevJob.Handlers["hide"] = a =>
            {
                var c = Controllers().FirstOrDefault();
                if (c == null) return "no character";
                bool show = a.StartsWith("+");
                string name = a.TrimStart('+').Trim();
                int n = 0;
                foreach (var r in c.ChaControl.GetComponentsInChildren<Renderer>(true)) if (r.name == name) { r.enabled = show; n++; }
                return $"{(show ? "shown" : "hidden")} {n}";
            };
            DevJob.Handlers["areaon"] = a =>
            {
                // areaon <Breasts|Butt|Thighs> <on|off>
                var parts = a.Split(new[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length < 2) return "usage: areaon <kind> <on|off>";
                var kind = (Core.AreaKind)System.Enum.Parse(typeof(Core.AreaKind), parts[0]);
                foreach (var c in Controllers()) c.SetAreaOn(kind, parts[1] == "on");
                return string.Join(" | ", Controllers().Select(c => $"{c.ChaControl.fileParam.fullname}: {kind} {c.AreaOn(kind)}").ToArray());
            };
            DevJob.Handlers["garbones"] = a =>
            {
                // garbones <renderer name>: the renderer's bones with how many vertices weigh on each, and their DynamicBones.
                var sb = new StringBuilder();
                foreach (var c in Controllers())
                    foreach (var r in c.ChaControl.GetComponentsInChildren<SkinnedMeshRenderer>(false))
                    {
                        if (r.name != a.Trim() || r.sharedMesh == null) continue;
                        var cnt = new int[r.bones.Length];
                        foreach (var w in r.sharedMesh.boneWeights) { if (w.weight0 > 0) cnt[w.boneIndex0]++; if (w.weight1 > 0) cnt[w.boneIndex1]++; }
                        sb.Append($"{c.ChaControl.fileParam.fullname} {r.name} v{r.sharedMesh.vertexCount} bones {r.bones.Length}: ");
                        for (int i = 0; i < r.bones.Length; i++) if (cnt[i] > 0) sb.Append($"{(r.bones[i] != null ? r.bones[i].name : "null")}={cnt[i]} ");
                        sb.Append("| ");
                    }
                return sb.ToString();
            };
            DevJob.Handlers["areashapes"] = a => string.Join(" | ", Controllers().Select(c => c.ChaControl.fileParam.fullname + ": " + string.Join("; ", c.Areas.Select(ar =>
                ar.Name + " " + string.Join(",", ar.Shapes.GroupBy(sh => { var t = c.SourceOf(sh); return (t != null ? t.name : "?") + (sh.Part != 0 ? "#" + sh.Part : ""); }).Select(g => g.Key + "x" + g.Count()).ToArray())).ToArray())).ToArray());
            DevJob.Handlers["meshres"] = _ =>
            {
                // Edge lengths (world, mm) of each region's core: how fine the body mesh is there.
                var c = Controllers().FirstOrDefault();
                if (c == null || c.Body == null) return "no body";
                var body = c.Body;
                string One(string name, RegionResult reg, Vector3[] pos)
                {
                    var at = new Dictionary<int, int>();
                    for (int i = 0; i < reg.CoreCount; i++) at[reg.Vertices[i]] = i;
                    var len = new List<float>();
                    var tri = body.Triangles;
                    for (int t = 0; t + 2 < tri.Length; t += 3)
                        for (int k = 0; k < 3; k++)
                        {
                            int u = tri[t + k], v = tri[t + (k + 1) % 3];
                            if (u < v && at.TryGetValue(u, out int iu) && at.TryGetValue(v, out int iv)) len.Add((pos[iu] - pos[iv]).magnitude * 100f);
                        }
                    if (len.Count == 0) return name + ": no edges";
                    len.Sort();
                    return $"{name}: {reg.CoreCount} vertices, edge mm p10 {len[len.Count / 10]:F1} median {len[len.Count / 2]:F1} p90 {len[len.Count * 9 / 10]:F1}";
                }
                var parts = new List<string> { One("Breasts", body.Region, c.LastPositions) };
                foreach (var ar in c.Areas) if (ar.Built) parts.Add(One(ar.Name, ar.AreaRegion, ar.Positions));
                return string.Join(" | ", parts.ToArray());
            };
            DevJob.Handlers["finer"] = a => string.Join(" | ", Controllers().Select(c => { c.FinerMesh = a.Trim() != "off"; var smr = c.ChaControl.cmpBody.targetCustom.rendBody as SkinnedMeshRenderer; return c.ChaControl.fileParam.fullname + " finer " + c.FinerMesh + " verts " + (smr != null && smr.sharedMesh != null ? smr.sharedMesh.vertexCount : 0); }));
            DevJob.Handlers["areashow"] = a =>
            {
                // areashow <Butt|Thighs> <mm>: pushes the area's skin out by mask × mm (shows where it is and how free).
                var parts = a.Split(new[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries);
                var c = Controllers().FirstOrDefault();
                if (c == null || c.Body == null || parts.Length < 2) return "usage: areashow <kind> <mm> (body built)";
                int n = 0;
                foreach (var ar in c.Areas) if (ar.Kind.ToString() == parts[0]) { ar.DevShow(c.Body, DevJob.F(parts[1])); n++; }
                return $"shown {n}";
            };
            DevJob.Handlers["weightbones"] = _ => string.Join(" | ", Controllers().Take(1).Select(c =>
            {
                // Which bones carry the body mesh below the waist, summed vertex weight and vertex count, plus
                // DynamicBones on the hips/legs (does the game jiggle them?).
                var smr = c.ChaControl.cmpBody != null ? c.ChaControl.cmpBody.targetCustom.rendBody as SkinnedMeshRenderer : null;
                if (smr == null || smr.sharedMesh == null) return "no body";
                var bw = smr.sharedMesh.boneWeights; var bones = smr.bones;
                var sum = new float[bones.Length]; var cnt = new int[bones.Length];
                foreach (var w in bw)
                {
                    void Add(int i, float x) { if (x > 0.01f && i >= 0 && i < sum.Length) { sum[i] += x; cnt[i]++; } }
                    Add(w.boneIndex0, w.weight0); Add(w.boneIndex1, w.weight1); Add(w.boneIndex2, w.weight2); Add(w.boneIndex3, w.weight3);
                }
                var rx = new System.Text.RegularExpressions.Regex("Siri|Kosi|Leg|Hips|Ana|Kokan|Waist");
                var sb = new System.Text.StringBuilder(c.ChaControl.fileParam.fullname + " weights:");
                for (int i = 0; i < bones.Length; i++)
                    if (bones[i] != null && cnt[i] > 0 && rx.IsMatch(bones[i].name)) sb.Append($" {bones[i].name}={cnt[i]}/{sum[i]:F0}");
                sb.Append(" ; dynbones:");
                foreach (var d in c.ChaControl.GetComponentsInChildren<DynamicBone>(true))
                    sb.Append($" {d.m_Root?.name}({(d.enabled ? "on" : "off")})");
                foreach (var d in c.ChaControl.GetComponentsInChildren<DynamicBone_Ver02>(true))
                    sb.Append($" v2:{(d.Bones.Count > 0 && d.Bones[0] != null ? d.Bones[0].name : d.name)}({(d.enabled ? "on" : "off")})");
                return sb.ToString();
            }).ToArray());
            DevJob.Handlers["munebones"] = _ => string.Join(" | ", Controllers().Select(c =>
            {
                // The left breast's bones as they are now (local): what ABMX / PushUp / the shape sliders set.
                var sb = new System.Text.StringBuilder(c.ChaControl.fileParam.fullname + ":");
                foreach (var t in c.ChaControl.GetComponentsInChildren<Transform>(true))
                    if (t.name.StartsWith("cf_J_Mune", System.StringComparison.Ordinal) && t.name.EndsWith("_L", System.StringComparison.Ordinal) && !t.name.Contains("Nip"))
                        sb.Append($" {t.name.Substring(9)} p{t.localPosition.x:F3},{t.localPosition.y:F3},{t.localPosition.z:F3} r{t.localEulerAngles.x:F1},{t.localEulerAngles.y:F1},{t.localEulerAngles.z:F1} s{t.localScale.x:F3},{t.localScale.y:F3},{t.localScale.z:F3};");
                return sb.ToString();
            }).ToArray());
            DevJob.Handlers["bodydrift"] = _ => string.Join(" | ", Controllers().Where(c => c.Body != null).Select(c =>
            {
                // The rest shape we hold now against the one from the first build this session: grows when a dent
                // leaks into the rest (a copy of our dented mesh taken as the new rest).
                var key = c.ChaControl.GetInstanceID();
                var rest = c.Body!.RestVertices; var verts = c.Body.Region.Vertices;
                if (!FirstRest.TryGetValue(key, out var first) || first.Length != rest.Length) { FirstRest[key] = (Vector3[])rest.Clone(); return "first rest stored"; }
                float far = 0f; int moved = 0;
                foreach (int v in verts) { float d = (rest[v] - first[v]).magnitude; if (d > 1e-4f) moved++; if (d > far) far = d; }
                return $"{c.ChaControl.fileParam.fullname}: rest drift {moved} vertices, largest {far:G3} mesh units (mesh '{c.Body.Target.name}')";
            }).ToArray());
            DevJob.Handlers["bodyforeign"] = _ => string.Join(" | ", Controllers().Where(c => c.Body != null).Select(c =>
            {
                int n = c.Body!.ForeignChanges(out float largest);
                // and how far our rest data is from the mesh the game/other plugins hold now, region only
                var now = c.Body.Target.vertices; var verts = c.Body.Region.Vertices; float far = 0f; int differ = 0;
                foreach (int v in verts) { float d = (now[v] - c.Body.RestVertices[v]).magnitude; if (d > 1e-4f) differ++; if (d > far) far = d; }
                return $"{c.ChaControl.fileParam.fullname}: changed by others since our last write {n} (largest {largest:G3}), region differs from our rest {differ} (largest {far:G3} mesh units), mesh '{c.Body.Target.name}' original '{c.Body.Original.name}'";
            }).ToArray());
            DevJob.Handlers["handgap"] = a =>
            {
                // handgap <left mm> <right mm> on every character
                var f = a.Trim().Split(' ');
                foreach (var c in Controllers()) { c.HandGapLeftMm = DevJob.F(f[0]); c.HandGapRightMm = DevJob.F(f.Length > 1 ? f[1] : f[0]); }
                return string.Join(", ", Controllers().Select(c => $"{c.ChaControl.fileParam.fullname}: L {c.HandGapLeftMm:F1} R {c.HandGapRightMm:F1} mm").ToArray());
            };
            DevJob.Handlers["plugin"] = a => { Plugin.Cfg.SetEnabled(a.Trim() != "off"); return "plugin " + (Plugin.Cfg.Enabled ? "on" : "off"); };
            DevJob.Handlers["holeinfo"] = _ =>
            {
                // For skin points through the fabric that were not through at the last skinall: the garment triangle behind
                // them, whether its corners are ours and how far we moved them, and their weight on the breast bones.
                var sb = new System.Text.StringBuilder();
                foreach (var c in Controllers())
                {
                    if (c.Body == null || c.Garments == null) continue;
                    var cha = c.ChaControl;
                    var bodyR = c.Body.Renderer;
                    var bm = new Mesh(); bodyR.BakeMesh(bm);
                    var bv = bm.vertices; var bn = bm.normals; Object.Destroy(bm);
                    var btr = bodyR.transform.localToWorldMatrix;
                    var hist = new Dictionary<string, int>();
                    foreach (var part in c.Garments.Parts)
                    {
                        var r = part.Mesh.Renderer;
                        var gm = new Mesh(); r.BakeMesh(gm);
                        var v = gm.vertices; var t = gm.triangles; Object.Destroy(gm);
                        var mat = r.transform.localToWorldMatrix;
                        for (int i = 0; i < v.Length; i++) v[i] = mat.MultiplyPoint3x4(v[i]);
                        var local = new Dictionary<int, int>();
                        var rv = part.Mesh.Region.Vertices; for (int i = 0; i < rv.Length; i++) local[rv[i]] = i;
                        var gw = r.sharedMesh.boneWeights; var gb = r.bones;
                        float Mune(int gi) { var w = gw[gi]; float m = 0f; void A(int bi, float wt) { if (wt > 0f && gb[bi] != null && gb[bi].name.StartsWith("cf_J_Mune")) m += wt; } A(w.boneIndex0, w.weight0); A(w.boneIndex1, w.weight1); A(w.boneIndex2, w.weight2); A(w.boneIndex3, w.weight3); return m; }
                        foreach (int bi in _lastThroughFresh)
                        {
                            var o = btr.MultiplyPoint3x4(bv[bi]); var n = btr.MultiplyVector(bn[bi]).normalized;
                            int best = -1; float bestIn = 0.2f;
                            for (int k = 0; k + 2 < t.Length; k += 3)
                            {
                                var mid = (v[t[k]] + v[t[k + 1]] + v[t[k + 2]]) / 3f;
                                if ((mid - o).sqrMagnitude > 0.36f) continue;
                                if (!RayT(o, n, v[t[k]], v[t[k + 1]], v[t[k + 2]], out float d) || d >= 0f || -d >= bestIn) continue;
                                bestIn = -d; best = k;
                            }
                            if (best < 0) continue;
                            int ours = 0; float off = 0f, mune = 0f;
                            for (int q = 0; q < 3; q++)
                            {
                                int gi = t[best + q];
                                mune = Mathf.Max(mune, Mune(gi));
                                if (local.TryGetValue(gi, out int li)) { ours++; off = Mathf.Max(off, part.Off[li].magnitude); }
                            }
                            string key = $"ours {ours}/3, moved {Mathf.Round(off * 100f / 2f) * 2:F0}mm, mune {Mathf.Round(mune * 2f) / 2f:F1}";
                            hist[key] = hist.TryGetValue(key, out int h) ? h + 1 : 1;
                        }
                    }
                    sb.Append($"fresh {_lastThroughFresh.Count}: " + string.Join("; ", hist.OrderByDescending(kv => kv.Value).Take(16).Select(kv => kv.Key + " x" + kv.Value).ToArray()) + " || ");
                }
                return sb.ToString();

                static bool RayT(Vector3 o, Vector3 d, Vector3 a, Vector3 b, Vector3 c2, out float t)
                {
                    t = 0f;
                    var e1 = b - a; var e2 = c2 - a; var pv = Vector3.Cross(d, e2);
                    float det = Vector3.Dot(e1, pv);
                    if (det > -1e-12f && det < 1e-12f) return false;
                    float inv = 1f / det; var tv = o - a;
                    float u = Vector3.Dot(tv, pv) * inv; if (u < 0f || u > 1f) return false;
                    var qv = Vector3.Cross(tv, e1);
                    float w = Vector3.Dot(d, qv) * inv; if (w < 0f || u + w > 1f) return false;
                    t = Vector3.Dot(e2, qv) * inv;
                    return true;
                }
            };
            DevJob.Handlers["pushup"] = _ =>
            {
                var sb = new System.Text.StringBuilder();
                foreach (var c in Controllers())
                    sb.Append(BustSquish.Clothing.PushUpAi.Read(c.ChaControl, out bool b, out bool t) ? $"{c.ChaControl.fileParam.fullname}: bra {b}, top {t}; " : $"{c.ChaControl.fileParam.fullname}: PushUpAI not read; ");
                return sb.ToString();
            };
            DevJob.Handlers["pushup-set"] = a =>
            {
                // pushup-set bra|top on|off: in memory only (not saved unless the card or outfit is saved), for tests.
                var f = a.Trim().Split(' ');
                if (f.Length != 2) return "usage: pushup-set bra|top on|off";
                var prop = BustSquish.Clothing.PushUpAi.EnableProperty;
                if (prop == null) return "PushUpAI not found";
                var sb = new System.Text.StringBuilder();
                foreach (var c in Controllers())
                {
                    var d = BustSquish.Clothing.PushUpAi.Data(c.ChaControl, f[0] == "bra");
                    if (d == null) continue;
                    prop.SetValue(d, f[1] == "on", null);
                    sb.Append($"{c.ChaControl.fileParam.fullname}: {f[0]} {f[1]}; ");
                }
                return sb.ToString();
            };
            DevJob.Handlers["coverinfo"] = _ =>
            {
                // Model only: per skin point with our fabric behind it and none in front, how the cover sees it.
                var sb = new System.Text.StringBuilder();
                foreach (var c in Controllers())
                {
                    if (c.Body == null) continue;
                    var lp = c.LastPositions; var co = c.CurrentOffsets; var nrm = c.LastNormals;
                    foreach (var gp in c.Garments.Parts)
                    {
                        var cv = gp.Cover; var tris = cv.Tris; int nf = gp.Pos.Length;
                        var f = new Vector3[nf]; for (int i = 0; i < nf; i++) f[i] = gp.Pos[i] + gp.Off[i];
                        int through = 0, unmapped = 0, same = 0; float worst = 0f; var lines = new List<string>();
                        for (int s2 = 0; s2 < lp.Length; s2++)
                        {
                            var o = lp[s2] + co[s2]; var n = nrm[s2];
                            float bestOut = float.MaxValue, bestIn = float.MaxValue; int hitT = -1;
                            for (int k = 0; k + 2 < tris.Length; k += 3)
                            {
                                var a0 = f[tris[k]]; var a1 = f[tris[k + 1]]; var a2 = f[tris[k + 2]];
                                if (((a0 + a1 + a2) / 3f - o).sqrMagnitude > 0.36f) continue;
                                if (!RayC(o, n, a0, a1, a2, out float d)) continue;
                                if (d >= 0f) { if (d < bestOut) bestOut = d; }
                                else if (-d < bestIn) { bestIn = -d; hitT = k; }
                            }
                            if (!(bestIn < 0.2f && bestOut > 0.4f)) continue;
                            through++; if (bestIn > worst) worst = bestIn;
                            int mt = cv.Tri(s2);
                            if (mt < 0) { unmapped++; continue; }
                            if (mt == hitT) same++;
                            if (lines.Count < 8 && bestIn > 0.03f)
                            {
                                var q = cv.PointOn(s2, f); float h = Vector3.Dot(q - o, n); float lat = (q - o - n * h).magnitude;
                                var m0 = f[tris[mt]]; var m1 = f[tris[mt + 1]]; var m2 = f[tris[mt + 2]];
                                var tn = Vector3.Cross(m1 - m0, m2 - m0).normalized;
                                bool hitsMapped = RayC(o, n, m0, m1, m2, out float tm);
                                lines.Add($"s{s2} in {bestIn * 100f:F1}mm mapped h {h * 100f:F1}mm lat {lat * 100f:F1}mm rest {gp.CoverRestH[s2] * 100f:F1}mm cos {Mathf.Abs(Vector3.Dot(tn, n)):F2} edge {Mathf.Max((m1 - m0).magnitude, Mathf.Max((m2 - m1).magnitude, (m0 - m2).magnitude)) * 100f:F1}mm hitsMapped {hitsMapped} t {tm * 100f:F1} out {(bestOut < 1f ? bestOut * 100f : -1f):F1}");
                            }
                        }
                        sb.Append($"{gp.Mesh.Renderer.name}: through {through} (deepest {worst * 100f:F1} mm), unmapped {unmapped}, same tri {same}; " + string.Join(" | ", lines.ToArray()) + " || ");
                    }
                }
                return sb.ToString();
                static bool RayC(Vector3 o, Vector3 d, Vector3 a, Vector3 b, Vector3 c2, out float t)
                {
                    t = 0f;
                    var e1 = b - a; var e2 = c2 - a; var pv = Vector3.Cross(d, e2);
                    float det = Vector3.Dot(e1, pv);
                    if (det > -1e-12f && det < 1e-12f) return false;
                    float inv = 1f / det; var tv = o - a;
                    float u = Vector3.Dot(tv, pv) * inv; if (u < 0f || u > 1f) return false;
                    var qv = Vector3.Cross(tv, e1);
                    float w = Vector3.Dot(d, qv) * inv; if (w < 0f || u + w > 1f) return false;
                    t = Vector3.Dot(e2, qv) * inv;
                    return true;
                }
            };
            DevJob.Handlers["skinall"] = _ =>
            {
                // skinout over every body vertex near the breasts (15 cm of a breast root), split by in/out of our region.
                var sb = new System.Text.StringBuilder();
                foreach (var c in Controllers())
                {
                    if (c.Body == null) continue;
                    var cha = c.ChaControl;
                    var bodyR = c.Body.Renderer;
                    var bm = new Mesh(); bodyR.BakeMesh(bm);
                    var bv = bm.vertices; var bn = bm.normals; Object.Destroy(bm);
                    var btr = bodyR.transform.localToWorldMatrix;
                    var inRegion = new HashSet<int>(c.Body.Region.Vertices);
                    var roots = cha.GetComponentsInChildren<Transform>(true).Where(t => t.name == "cf_J_Mune00_L" || t.name == "cf_J_Mune00_R").ToArray();
                    var idx = new List<int>();
                    for (int i = 0; i < bv.Length; i++)
                    {
                        var w = btr.MultiplyPoint3x4(bv[i]);
                        foreach (var r in roots) if ((w - r.position).sqrMagnitude < 2.25f) { idx.Add(i); break; }
                    }
                    var tris = new List<(Vector3, Vector3, Vector3)>();
                    var objs = new List<GameObject>();
                    if (cha.objClothes != null) foreach (var o in cha.objClothes) if (o != null && o.activeInHierarchy) objs.Add(o);
                    foreach (var o in objs)
                        foreach (var r in o.GetComponentsInChildren<SkinnedMeshRenderer>(false))
                        {
                            if (!r.enabled || r.sharedMesh == null) continue;
                            var gm = new Mesh(); r.BakeMesh(gm);
                            var v = gm.vertices; var t = gm.triangles; Object.Destroy(gm);
                            var mat = r.transform.localToWorldMatrix;
                            for (int i = 0; i < v.Length; i++) v[i] = mat.MultiplyPoint3x4(v[i]);
                            for (int k = 0; k + 2 < t.Length; k += 3) tris.Add((v[t[k]], v[t[k + 1]], v[t[k + 2]]));
                        }
                    int thrIn = 0, thrOut = 0, near = 0;
                    var nowThrough = new HashSet<int>();
                    var regionWorld = c.Body.Region.Vertices.Select(v => btr.MultiplyPoint3x4(bv[v])).ToArray();
                    var bw = c.Body.Target.boneWeights; var bones = bodyR.bones;
                    var outPts = new List<string>();
                    var chest = roots.Length > 0 ? roots[0].parent : cha.transform;
                    foreach (int i in idx)
                    {
                        var o2 = btr.MultiplyPoint3x4(bv[i]); var n = btr.MultiplyVector(bn[i]).normalized;
                        float bestOut = float.MaxValue, bestIn = float.MaxValue;
                        foreach (var (a0, a1, a2) in tris)
                        {
                            var mid = (a0 + a1 + a2) / 3f;
                            if ((mid - o2).sqrMagnitude > 0.36f) continue;
                            if (!Ray(o2, n, a0, a1, a2, out float d)) continue;
                            if (d >= 0f) { if (d < bestOut) bestOut = d; } else if (-d < bestIn) bestIn = -d;
                        }
                        if (bestOut < 0.4f || bestIn < 0.2f) near++;
                        if (bestIn < 0.2f && bestOut > 0.4f)
                        {
                            nowThrough.Add(i);
                            if (inRegion.Contains(i)) thrIn++;
                            else { thrOut++; if (outPts.Count < 8) { var l = chest.InverseTransformPoint(o2) * 100f; outPts.Add($"({l.x:F0},{l.y:F0},{l.z:F0})mm d{bestIn * 100f:F1}"); } }
                        }
                    }
                    sb.Append($"near breasts {idx.Count}, covered {near}, through in region {thrIn}, through outside region {thrOut} || ");
                    // New since the last skinall: where, how far from our region, how much on the breast roots.
                    var fresh = nowThrough.Where(i => !_lastThrough.Contains(i)).ToList();
                    _lastThroughFresh = fresh;
                    var hist = new Dictionary<string, int>();
                    foreach (int i in fresh)
                    {
                        var w = btr.MultiplyPoint3x4(bv[i]);
                        float dr = float.MaxValue; foreach (var r in regionWorld) { float d = (r - w).sqrMagnitude; if (d < dr) dr = d; }
                        var b = bw[i]; float mune = 0f;
                        void M(int bi, float wt) { if (wt > 0f && bones[bi] != null && bones[bi].name.StartsWith("cf_J_Mune")) mune += wt; }
                        M(b.boneIndex0, b.weight0); M(b.boneIndex1, b.weight1); M(b.boneIndex2, b.weight2); M(b.boneIndex3, b.weight3);
                        var l = chest.InverseTransformPoint(w) * 100f;
                        int top = b.boneIndex0; float tw = b.weight0;
                        if (b.weight1 > tw) { top = b.boneIndex1; tw = b.weight1; }
                        if (b.weight2 > tw) { top = b.boneIndex2; tw = b.weight2; }
                        if (b.weight3 > tw) { top = b.boneIndex3; tw = b.weight3; }
                        string key = $"{(bones[top] != null ? bones[top].name : "?")} regiondist{Mathf.Round(Mathf.Sqrt(dr) * 100f / 10f) * 10:F0}mm";
                        hist[key] = hist.TryGetValue(key, out int k) ? k + 1 : 1;
                    }
                    sb.Append($"new since last {fresh.Count}, gone {_lastThrough.Count(i => !nowThrough.Contains(i))}: " + string.Join("; ", hist.OrderByDescending(kv => kv.Value).Take(14).Select(kv => kv.Key + " x" + kv.Value).ToArray()) + " || ");
                    _lastThrough = nowThrough;
                }
                return sb.ToString();

                static bool Ray(Vector3 o, Vector3 d, Vector3 a, Vector3 b, Vector3 c2, out float t)
                {
                    t = 0f;
                    var e1 = b - a; var e2 = c2 - a; var pv = Vector3.Cross(d, e2);
                    float det = Vector3.Dot(e1, pv);
                    if (det > -1e-12f && det < 1e-12f) return false;
                    float inv = 1f / det; var tv = o - a;
                    float u = Vector3.Dot(tv, pv) * inv; if (u < 0f || u > 1f) return false;
                    var qv = Vector3.Cross(tv, e1);
                    float w = Vector3.Dot(d, qv) * inv; if (w < 0f || u + w > 1f) return false;
                    t = Vector3.Dot(e2, qv) * inv;
                    return true;
                }
            };
            DevJob.Handlers["skinout"] = arg =>
            {
                // Dev: skinout [section]: 0 breasts (default), 1 butt, 2/3 thighs.
                int sec = int.TryParse(arg.Trim(), out int sv) ? sv : 0;
                // From the drawn meshes only (BakeMesh), so it measures the game with the plugin off as well: per body
                // breast-region vertex, the nearest garment surface along its normal. Counts skin with a garment surface
                // behind it (within 20 mm) and none in front (within 40 mm) = skin showing through that garment.
                var sb = new System.Text.StringBuilder();
                foreach (var c in Controllers())
                {
                    if (c.Body == null) continue;
                    var cha = c.ChaControl;
                    var bodyR = c.Body.Renderer;
                    var bm = new Mesh(); bodyR.BakeMesh(bm);
                    var bv = bm.vertices; var bn = bm.normals; Object.Destroy(bm);
                    var btr = bodyR.transform.localToWorldMatrix;
                    if (sec >= c.Body.SectionCount) continue;
                    var region = c.Body.SectionRegion(sec).Vertices;
                    var sp = new Vector3[region.Length]; var sn = new Vector3[region.Length];
                    for (int i = 0; i < region.Length; i++) { sp[i] = btr.MultiplyPoint3x4(bv[region[i]]); sn[i] = btr.MultiplyVector(bn[region[i]]).normalized; }
                    {
                        // Dev: how far our idea of the skin (skinned rest + offset) is from what is drawn.
                        var lp = c.LastPositions; var co = c.CurrentOffsets;
                        if (sec == 0 && lp.Length == sp.Length && co.Length == sp.Length)
                        {
                            float mx = 0f, sum = 0f; int over = 0;
                            for (int i = 0; i < sp.Length; i++) { float d = (lp[i] + co[i] - sp[i]).magnitude; sum += d; if (d > mx) mx = d; if (d > 0.02f) over++; }
                            sb.Append($"model vs drawn: mean {sum / sp.Length * 100f:F2} mm, max {mx * 100f:F1} mm, over 2 mm {over}; ");
                            var fp = new Vector3[sp.Length]; var fn = new Vector3[sp.Length];
                            c.Body.Skin(fp, fn);
                            float fmx = 0f, fsum = 0f, dmx = 0f, dsum = 0f;
                            for (int i = 0; i < sp.Length; i++)
                            {
                                float d1 = (fp[i] - lp[i]).magnitude; fsum += d1; if (d1 > fmx) fmx = d1;
                                float d2 = (fp[i] + co[i] - sp[i]).magnitude; dsum += d2; if (d2 > dmx) dmx = d2;
                            }
                            sb.Append($"pose moved since step: mean {fsum / sp.Length * 100f:F2} max {fmx * 100f:F1} mm; fresh+offset vs drawn: mean {dsum / sp.Length * 100f:F2} max {dmx * 100f:F1} mm; frames since tick {Time.frameCount - c.LastTickFrame}; ");
                        }
                    }
                    foreach (var gp in c.Garments.Parts)
                    {
                        // Dev: how far our idea of the garment (rest + offset) is from what is drawn.
                        var gr = gp.Mesh.Renderer; var gmesh = new Mesh(); gr.BakeMesh(gmesh);
                        var gv = gmesh.vertices; Object.Destroy(gmesh);
                        var gtr = gr.transform.localToWorldMatrix; var greg = gp.Mesh.SectionRegion(gp.Section).Vertices;
                        float gmx = 0f, gsum = 0f; int gover = 0; var gat = Vector3.zero;
                        for (int i = 0; i < greg.Length && i < gp.Pos.Length; i++)
                        {
                            float d = (gp.Pos[i] + gp.Off[i] - gtr.MultiplyPoint3x4(gv[greg[i]])).magnitude; gsum += d;
                            if (d > gmx) { gmx = d; gat = gp.Pos[i]; }
                            if (d > 0.02f) gover++;
                        }
                        sb.Append($"{gp.Name} model vs drawn: mean {gsum / Mathf.Max(1, greg.Length) * 100f:F2} mm, max {gmx * 100f:F1} mm at {gat.ToString("F2")}, over 2 mm {gover}; ");
                    }
                    var hitAny = new bool[region.Length];
                    int total = 0;
                    var objs = new List<GameObject>();
                    if (cha.objClothes != null) foreach (var o in cha.objClothes) if (o != null && o.activeInHierarchy) objs.Add(o);
                    foreach (var o in objs)
                        foreach (var r in o.GetComponentsInChildren<SkinnedMeshRenderer>(false))
                        {
                            if (!r.enabled || r.sharedMesh == null) continue;
                            var gm = new Mesh(); r.BakeMesh(gm);
                            var v = gm.vertices; var t = gm.triangles; Object.Destroy(gm);
                            var mat = r.transform.localToWorldMatrix;
                            for (int i = 0; i < v.Length; i++) v[i] = mat.MultiplyPoint3x4(v[i]);
                            int covered = 0, through = 0; float worst = 0f; var tsum = Vector3.zero;
                            for (int s2 = 0; s2 < sp.Length; s2++)
                            {
                                var o2 = sp[s2]; var n = sn[s2];
                                float bestOut = float.MaxValue, bestIn = float.MaxValue;
                                for (int k = 0; k + 2 < t.Length; k += 3)
                                {
                                    var a0 = v[t[k]]; var a1 = v[t[k + 1]]; var a2 = v[t[k + 2]];
                                    // cheap reject: triangle far from the ray's 6 cm segment
                                    var mid = (a0 + a1 + a2) / 3f;
                                    if ((mid - o2).sqrMagnitude > 0.36f) continue;
                                    if (!Ray(o2, n, a0, a1, a2, out float d)) continue;
                                    if (d >= 0f) { if (d < bestOut) bestOut = d; }
                                    else if (-d < bestIn) bestIn = -d;
                                }
                                if (bestOut < 0.4f || bestIn < 0.2f) covered++;
                                if (bestIn < 0.2f && bestOut > 0.4f) { through++; hitAny[s2] = true; tsum += o2; if (bestIn > worst) worst = bestIn; }
                            }
                            if (covered > 0) sb.Append($"{r.name}: over {covered}, through {through} (deepest {worst * 100f:F1} mm){(through > 0 ? $" at {(tsum / through).ToString("F2")}" : "")}; ");
                        }
                    foreach (var h in hitAny) if (h) total++;
                    sb.Append($"skin showing through any: {total} of {region.Length} ({(c.SquishEnabled && Plugin.Cfg.Enabled ? "plugin on" : "plugin off")}) || ");
                }
                return sb.ToString();

                static bool Ray(Vector3 o, Vector3 d, Vector3 a, Vector3 b, Vector3 c2, out float t)
                {
                    t = 0f;
                    var e1 = b - a; var e2 = c2 - a; var pv = Vector3.Cross(d, e2);
                    float det = Vector3.Dot(e1, pv);
                    if (det > -1e-12f && det < 1e-12f) return false;
                    float inv = 1f / det; var tv = o - a;
                    float u = Vector3.Dot(tv, pv) * inv; if (u < 0f || u > 1f) return false;
                    var qv = Vector3.Cross(tv, e1);
                    float w = Vector3.Dot(d, qv) * inv; if (w < 0f || u + w > 1f) return false;
                    t = Vector3.Dot(e2, qv) * inv;
                    return true;
                }
            };
            DevJob.Handlers["garment"] = a =>
            {
                // garment <slot> <id> ignore|default|stiff <0-1>|gap <mm>
                var f = a.Trim().Split(' ');
                if (f.Length < 3 || !int.TryParse(f[0], out int slot) || !int.TryParse(f[1], out int id)) return "usage: garment <slot> <id> ignore|default|stiff x|hold x|gap mm";
                string key = BustSquish.Clothing.GarmentKey.Of(slot, id);
                var st = BustSquish.Clothing.Garments.Store;
                var g = st.Get(slot, key);
                switch (f[2])
                {
                    case "ignore": g.Ignore = true; st.Set(slot, key, g); break;
                    case "default": st.Reset(slot, key); break;
                    case "stiff": g.Stiffness = DevJob.F(f[3]); st.Set(slot, key, g); break;
                    case "hold": g.Hold = DevJob.F(f[3]); st.Set(slot, key, g); break;
                    case "gap": g.GapMm = DevJob.F(f[3]); st.Set(slot, key, g); break;
                    default: return "unknown " + f[2];
                }
                BustSquish.Clothing.Garments.Changed();
                var now = st.Get(slot, key);
                return $"garment {slot} {key}: stiffness {now.Stiffness:F2} hold {now.Hold:F2} gap {now.GapMm:F1} ignore {now.Ignore}";
            };
            DevJob.Handlers["wear"] = a =>
            {
                // Dev: wear <slot> <id>: one garment changed, as Studio's clothing list does.
                var c = Controllers().FirstOrDefault();
                if (c == null) return "no character";
                var parts = a.Trim().Split(' ');
                int slot = int.Parse(parts[0]), id = int.Parse(parts[1]);
                c.ChaControl.nowCoordinate.clothes.parts[slot].id = id;
                c.ChaControl.ChangeClothes(true);
                return $"wear slot {slot} id {id}";
            };
            DevJob.Handlers["garrebind"] = _ => { BustSquish.Clothing.Garments.DevRebind(); return "garments rebind"; };
            DevJob.Handlers["splitdev"] = _ =>
            {
                // Dev: how far each split vertex is drawn from the midpoint of its edge's ends (skinned, as drawn).
                var c = Controllers().FirstOrDefault();
                if (c == null) return "no character";
                var smr = c.ChaControl.objBody.GetComponentsInChildren<SkinnedMeshRenderer>(true).FirstOrDefault(r => r.name == "o_body_cf");
                if (smr == null) return "no body";
                var mesh = smr.sharedMesh; var rest = mesh.vertices; var bw = mesh.boneWeights;
                var baked = new Mesh(); smr.BakeMesh(baked); var sk = baked.vertices; var bn = baked.normals; Object.Destroy(baked);
                float maxMany = 0f, maxOut = 0f, restMax = 0f; int restOff = 0;
                var nb = new Dictionary<int, HashSet<int>>();
                for (int sub = 0; sub < mesh.subMeshCount; sub++)
                {
                    var t = mesh.GetTriangles(sub);
                    for (int i = 0; i < t.Length; i += 3)
                        for (int k = 0; k < 3; k++)
                        {
                            int v = t[i + k];
                            if (!nb.TryGetValue(v, out var h)) nb[v] = h = new HashSet<int>();
                            h.Add(t[i + (k + 1) % 3]); h.Add(t[i + (k + 2) % 3]);
                        }
                }
                int n0 = 11064, found = 0, over1 = 0, over3 = 0, many = 0; float max = 0f;
                for (int v = n0; v < rest.Length; v++)
                {
                    if (!nb.TryGetValue(v, out var h)) continue;
                    var l = h.ToList(); bool ok = false;
                    float best = float.MaxValue;
                    for (int i = 0; i < l.Count; i++)
                        for (int j = i + 1; j < l.Count; j++)
                            best = Mathf.Min(best, ((rest[l[i]] + rest[l[j]]) * 0.5f - rest[v]).magnitude);
                    if (best * 100f > restMax) restMax = best * 100f;
                    if (best * 100f > 0.5f) restOff++;
                    for (int i = 0; i < l.Count && !ok; i++)
                        for (int j = i + 1; j < l.Count && !ok; j++)
                        {
                            int a2 = l[i], b2 = l[j];
                            if (((rest[a2] + rest[b2]) * 0.5f - rest[v]).sqrMagnitude > 1e-10f) continue;
                            ok = true; found++;
                            float d = ((sk[a2] + sk[b2]) * 0.5f - sk[v]).magnitude * 1000f; // mm (bake is in renderer space, ~cm units: see scale)
                            var u = new HashSet<int>();
                            foreach (var w in new[] { bw[a2], bw[b2] })
                            {
                                if (w.weight0 > 0) u.Add(w.boneIndex0); if (w.weight1 > 0) u.Add(w.boneIndex1);
                                if (w.weight2 > 0) u.Add(w.boneIndex2); if (w.weight3 > 0) u.Add(w.boneIndex3);
                            }
                            if (u.Count > 4) { many++; if (d > maxMany) maxMany = d; }
                            float outw = Vector3.Dot(sk[v] - (sk[a2] + sk[b2]) * 0.5f, (bn[a2] + bn[b2]).normalized) * 1000f;
                            if (outw > maxOut) maxOut = outw;
                            if (d > max) max = d; if (d > 1f) over1++; if (d > 3f) over3++;
                        }
                }
                return $"split vertices {rest.Length - n0}, matched {found}, rest off midpoint over 0.5 mm {restOff} (max {restMax:F1} mm), mesh '{mesh.name}', union over 4 bones {many} (their max {maxMany:F2}), most outward {maxOut:F2}, drawn off midpoint raw max {max:F2} (x1000), over 1 {over1}, over 3 {over3}, scale {smr.transform.lossyScale.x:F3}";
            };
            DevJob.Handlers["garbake"] = a =>
            {
                // Dev: garbake save | cmp: the drawn clothes (BakeMesh, world), saved, or compared with the saved ones.
                var c = Controllers().FirstOrDefault();
                if (c == null) return "no character";
                var sb = new System.Text.StringBuilder();
                foreach (var o in c.ChaControl.objClothes)
                {
                    if (o == null || !o.activeInHierarchy) continue;
                    foreach (var r in o.GetComponentsInChildren<SkinnedMeshRenderer>(false))
                    {
                        var m = new Mesh(); r.BakeMesh(m); var v = m.vertices; Object.Destroy(m);
                        var tr = r.transform.localToWorldMatrix;
                        for (int i = 0; i < v.Length; i++) v[i] = tr.MultiplyPoint3x4(v[i]);
                        string key = r.name + "#" + r.GetInstanceID();
                        if (a.Trim() == "save") { _garBake[key] = v; sb.Append($"{r.name} {v.Length}; "); continue; }
                        if (!_garBake.TryGetValue(key, out var old) || old.Length != v.Length) { sb.Append($"{r.name}: no match; "); continue; }
                        float mx = 0f; int over = 0; var at = Vector3.zero;
                        for (int i = 0; i < v.Length; i++) { float d = (v[i] - old[i]).magnitude; if (d > mx) { mx = d; at = v[i]; } if (d > 0.01f) over++; }
                        sb.Append($"{r.name}: max {mx * 100f:F1} mm at {at.ToString("F2")}, over 1 mm {over}; ");
                    }
                }
                return sb.ToString();
            };
            DevJob.Handlers["bodybake"] = a =>
            {
                // Dev: bodybake save | cmp: the drawn body (BakeMesh), saved, or its first vertices compared with the saved ones.
                var c = Controllers().FirstOrDefault();
                if (c == null) return "no character";
                var smr = c.ChaControl.objBody.GetComponentsInChildren<SkinnedMeshRenderer>(true).FirstOrDefault(r => r.name == "o_body_cf");
                var m = new Mesh(); smr.BakeMesh(m); var v = m.vertices; Object.Destroy(m);
                if (a.Trim() == "save") { _garBake["body"] = v; return $"saved {v.Length}"; }
                var old = _garBake["body"]; int n = Mathf.Min(old.Length, v.Length);
                float mx = 0f; int over = 0, at = -1;
                for (int i = 0; i < n; i++) { float d = (v[i] - old[i]).magnitude; if (d > mx) { mx = d; at = i; } if (d > 0.01f) over++; }
                var rest = smr.sharedMesh.vertices;
                return $"compared {n} (now {v.Length}, saved {old.Length}): max {mx * 100f:F1} mm at vertex {at} rest {(at >= 0 ? rest[at].ToString("F3") : "")}, over 1 mm {over}";
            };
            DevJob.Handlers["panst"] = a =>
            {
                // Dev: panst list | panst <id>: the game's pantyhose list, or wear one (ChangeClothesPanst).
                var c = Controllers().FirstOrDefault();
                if (c == null) return "no character";
                var cha = c.ChaControl;
                var cat = cha.lstCtrl.GetCategoryInfo(AIChara.ChaListDefine.CategoryNo.fo_panst);
                if (a.Trim() == "list") return string.Join(" ", cat.Values.Take(40).Select(i => $"{i.Id}:{i.Name}").ToArray()) + $" ({cat.Count})";
                int id = int.Parse(a.Trim());
                cha.nowCoordinate.clothes.parts[5].id = id;
                var m = typeof(AIChara.ChaControl).GetMethods().FirstOrDefault(x => x.Name == "ChangeClothesPanst");
                if (m == null) return "no ChangeClothesPanst";
                var ps = m.GetParameters();
                var args = ps.Select((p, i) => i == 0 ? (object)id : p.ParameterType == typeof(bool) ? (object)true : p.DefaultValue).ToArray();
                m.Invoke(cha, args);
                return $"panst {id} via ({string.Join(", ", ps.Select(p => p.ParameterType.Name + " " + p.Name).ToArray())})";
            };
            DevJob.Handlers["garside"] = _ => string.Join(" | ", Controllers().SelectMany(c => c.Garments.Parts.Where(p => p.Off != null).Select(p =>
            {
                // Dev: per garment part and body side (character's local x), the deepest inward and outward offset (mm).
                var tr = c.ChaControl.transform;
                float[] inw = new float[2], outw = new float[2]; int[] n2 = new int[2];
                for (int i = 0; i < p.Off.Length; i++)
                {
                    int sd = tr.InverseTransformPoint(p.Pos[i]).x >= 0f ? 0 : 1;
                    float h = Vector3.Dot(p.Off[i], p.Nrm[i]) * 100f;
                    if (h < -inw[sd]) inw[sd] = -h; if (h > outw[sd]) outw[sd] = h;
                    if (p.Off[i].sqrMagnitude > 1e-4f) n2[sd]++;
                }
                return $"area {p.Area} {p.Name}: +x in {inw[0]:F1} out {outw[0]:F1} moved {n2[0]}, -x in {inw[1]:F1} out {outw[1]:F1} moved {n2[1]}";
            })).ToArray());
            DevJob.Handlers["garoff"] = _ => string.Join(" | ", Controllers().SelectMany(c => c.Garments.Parts.Select(p =>
            {
                // Dev: each garment part's deepest offset (what was last written to it), per area.
                float mx = 0f; if (p.Off != null) foreach (var o in p.Off) mx = Mathf.Max(mx, o.magnitude);
                return $"area {p.Area} slot {p.Slot} {p.Name}: {mx * 100f:F1} mm";
            })).ToArray());
            DevJob.Handlers["clothes"] = _ => string.Join(" | ", Controllers().Select(c =>
                c.ChaControl.fileParam.fullname + $" (rebuilds {c.Garments.Rebuilds}, body changed by others {(c.Body != null ? c.Body.ForeignChanges(out float bl) : -1)}, body dirty {c.Body?.IsDirty}): " +(c.Garments.Parts.Count == 0 ? "no garments in play" : string.Join("; ", c.Garments.Parts.Select(p =>
                {
                    var st = BustSquish.Clothing.Garments.Store.Get(p.Slot, p.Key);
                    int foreign = p.Mesh.ForeignChanges(out float largest);
                    var gm = new Mesh(); p.Mesh.Renderer.BakeMesh(gm); var gv = gm.vertices; Object.Destroy(gm);
                    var gtr = p.Mesh.Renderer.transform.localToWorldMatrix; var rv = p.Mesh.SectionRegion(p.Section).Vertices;
                    float gmx = 0f, gsum = 0f; int gover = 0;
                    var gun = Matrix4x4.TRS(p.Mesh.Renderer.transform.position, p.Mesh.Renderer.transform.rotation, Vector3.one);
                    float su = 0f; for (int i = 0; i < rv.Length; i++) su += (p.Pos[i] + p.Off[i] - gun.MultiplyPoint3x4(gv[rv[i]])).magnitude;
                    float sf = 0f; for (int i = 0; i < rv.Length; i++) sf += (p.Pos[i] + p.Off[i] - gtr.MultiplyPoint3x4(gv[rv[i]])).magnitude;
                    if (su < sf) gtr = gun; // BakeMesh held the scale already
                    for (int i = 0; i < rv.Length; i++) { float d = (p.Pos[i] + p.Off[i] - gtr.MultiplyPoint3x4(gv[rv[i]])).magnitude; gsum += d; if (d > gmx) gmx = d; if (d > 0.02f) gover++; }
                    return $"model vs drawn (scale {p.Mesh.Renderer.transform.lossyScale.x:F2}): mean {gsum / rv.Length * 100f:F2} mm, max {gmx * 100f:F1} mm, over 2 mm {gover}; slot {p.Slot} id {p.Id} key {p.Key} '{p.Name}' {p.Mesh.Renderer.name} area {p.Area}: {rv.Length} candidates, {p.BoundCount} bound, pushed {p.LastPushed}, deepest {p.LastDeepest * 100f:F1} mm, lifted out of the skin {p.LastBelow} (deepest {p.LastBelowDeepest * 100f:F1} mm), skin through {p.LastThrough} (deepest {p.LastThroughDeepest * 100f:F1} mm){(p.Layer ? ", Wardrobi layer" : "")}, changed by others {foreign} (largest {largest:G3} mesh units), in place {p.Mesh.InPlace}, stiffness {st.Stiffness:F2} gap {st.GapMm:F1} mm";
                }).ToArray()))).ToArray());
            DevJob.Handlers["chara"] = a =>
            {
                // Dev: swap the first female for a card (path under UserData/chara/female/), keeping her pose.
                var c = Controllers().FirstOrDefault();
                var oci = c != null ? KKAPI.Studio.StudioObjectExtensions.GetOCIChar(c.ChaControl) : null;
                if (oci == null) return "no female character";
                string path = System.IO.Path.Combine(UserData.Path, "chara/female/" + a.Trim());
                if (!System.IO.File.Exists(path)) return "no card " + path;
                oci.ChangeChara(path);
                return "chara " + path;
            };
            DevJob.Handlers["pose"] = a =>
            {
                var c = Controllers().FirstOrDefault();
                var oci = c != null ? KKAPI.Studio.StudioObjectExtensions.GetOCIChar(c.ChaControl) : null;
                if (oci == null) return "no female character";
                string path = System.IO.Path.Combine(UserData.Path, "studio/pose/" + a.Trim());
                return $"pose {path}: {Studio.PauseCtrl.Load(oci, path)}";
            };
            DevJob.Handlers["force"] = _ => { SquishController.WantMeetInfo = true; return string.Join(" | ", Controllers().Select(c =>
            {
                var sb = new StringBuilder(c.ChaControl.fileParam.fullname + ":");
                var spine = Bone(c.ChaControl, "cf_J_Spine03");
                for (int side = 0; side < 2; side++)
                {
                    var db = BreastForce.Physics(c.ChaControl, side);
                    var nip = Bone(c.ChaControl, "cf_J_Mune_Nip02_s_" + (side == 0 ? "L" : "R"));
                    var nipLocal = spine != null && nip != null ? spine.InverseTransformPoint(nip.position) : Vector3.zero;
                    sb.Append($" {(side == 0 ? "L" : "R")} push {F(side == 0 ? c.PushL : c.PushR)} share {F(side == 0 ? c.Force.ShareL : c.Force.ShareR)}");
                    sb.Append(db == null ? " no physics" : $" force {F(db.Force)} gravity {F(db.Gravity)} runs {BreastForce.Runs(db)}");
                    sb.Append($" nip@spine {F(nipLocal)} target {F(c.Force.LastTarget[side])};");
                }
                sb.Append($" chestFwd {F(c.Force.LastChestForward)} spine fwd {F(spine != null ? spine.forward : Vector3.zero)} up {F(spine != null ? spine.up : Vector3.zero)} right {F(spine != null ? spine.right : Vector3.zero)} giveWay {Plugin.Cfg.GiveWay} overlap {c.LastOverlap * 100f:F0} mm move L turn {c.Move.Turn(0).magnitude * Mathf.Rad2Deg:F1}deg slide {c.Move.Slide(0).magnitude * 100f:F0} mm moved {F(c.Move.Moved(0))} R turn {c.Move.Turn(1).magnitude * Mathf.Rad2Deg:F1}deg slide {c.Move.Slide(1).magnitude * 100f:F0} mm moved {F(c.Move.Moved(1))} | {c.LastMeetInfo}");
                return sb.ToString();
            })); };
            DevJob.Handlers["bust-axes"] = _ =>
            {
                var c = Controllers().FirstOrDefault();
                if (c == null) return "no female";
                var spine = Bone(c.ChaControl, "cf_J_Spine03");
                if (spine == null) return "no spine";
                var sb = new StringBuilder();
                foreach (var n in new[] { "cf_J_Mune00_L", "cf_J_Mune00_s_L", "cf_J_Mune00_t_L", "cf_J_Mune00_d_L", "cf_J_Mune01_L", "cf_J_Mune01_s_L", "cf_J_Mune02_L", "cf_J_Mune_Nip01_L", "cf_J_Mune00_R" })
                {
                    var b = Bone(c.ChaControl, n);
                    if (b == null) { sb.Append(n + " none | "); continue; }
                    sb.Append($"{n} pos {F(spine.InverseTransformPoint(b.position))} fwd {F(spine.InverseTransformDirection(b.forward))} up {F(spine.InverseTransformDirection(b.up))} | ");
                }
                return sb.ToString();
            };
            DevJob.Handlers["force-foreign"] = a =>
            {
                if (_foreign != null) Object.Destroy(_foreign);
                _foreign = null;
                if (a.Trim() == "off" || a.Trim().Length == 0) return "foreign force writer off";
                var v = a.Split(new[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries).Select(DevJob.F).ToArray();
                var c = Controllers().FirstOrDefault();
                if (c == null || v.Length < 3) return "usage: force-foreign x y z | off";
                _foreign = new GameObject("BustSquish foreign force");
                var w = _foreign.AddComponent<ForeignForceWriter>();
                w.Db = BreastForce.Physics(c.ChaControl, 0);
                w.Value = new Vector3(v[0], v[1], v[2]);
                return $"writing Force {w.Value} on the left breast every frame";
            };
            DevJob.Handlers["grip"] = _ => string.Join(" | ", Controllers().Select(c =>
                c.ChaControl.fileParam.fullname + ": " + (c.Grip.Report.Count == 0 ? "no anchors" : string.Join("; ", c.Grip.Report))));
            // bust-bones: the breast bone tree, what the breast physics drives, the Studio FK bones, skin weight per bone.
            DevJob.Handlers["bust-bones"] = _ =>
            {
                var c = Controllers().FirstOrDefault();
                if (c == null) return "no female";
                var sb = new StringBuilder();
                var root = Bone(c.ChaControl, "cf_J_Mune00_L");
                void Tree(Transform t, int d) { sb.Append(new string('.', d) + t.name + " "); foreach (Transform ch in t) if (ch.name.StartsWith("cf_J_Mune")) Tree(ch, d + 1); }
                if (root != null) { sb.Append("parent " + root.parent?.name + " tree: "); Tree(root, 0); }
                var db = BreastForce.Physics(c.ChaControl, 0);
                if (db != null)
                {
                    sb.Append("| physics:");
                    foreach (var f in typeof(DynamicBone_Ver02).GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance))
                    {
                        var v = f.GetValue(db);
                        if (v is Transform tr) sb.Append($" {f.Name}={tr.name}");
                        else if (v is System.Collections.IEnumerable en && !(v is string))
                        {
                            var names = new System.Collections.Generic.List<string>();
                            foreach (var o in en) { if (o is Transform t2) names.Add(t2.name); else if (o != null) { var bf = o.GetType().GetField("Bone") ?? o.GetType().GetField("bone") ?? o.GetType().GetField("m_Transform"); if (bf?.GetValue(o) is Transform t3) names.Add(t3.name); } }
                            if (names.Count > 0) sb.Append($" {f.Name}=[{string.Join(",", names)}]");
                        }
                    }
                }
                var oci = KKAPI.Studio.StudioObjectExtensions.GetOCIChar(c.ChaControl);
                if (oci != null) sb.Append("| FK: " + string.Join(",", oci.listBones.Where(b => b.guideObject?.transformTarget != null && b.guideObject.transformTarget.name.Contains("Mune")).Select(b => b.guideObject.transformTarget.name)));
                var body = c.Body;
                if (body != null)
                {
                    var smr = body.Renderer; var bw = body.Original.boneWeights; var bones = smr.bones;
                    var sum = new System.Collections.Generic.Dictionary<string, float>(); var major = new System.Collections.Generic.Dictionary<string, int>();
                    foreach (int v in body.Region.Vertices)
                    {
                        var w = bw[v];
                        void Add(int bi, float x) { if (x <= 0f || bones[bi] == null) return; var n = bones[bi].name; sum[n] = (sum.TryGetValue(n, out var q) ? q : 0f) + x; if (x > 0.5f) major[n] = (major.TryGetValue(n, out var m) ? m : 0) + 1; }
                        Add(w.boneIndex0, w.weight0); Add(w.boneIndex1, w.weight1); Add(w.boneIndex2, w.weight2); Add(w.boneIndex3, w.weight3);
                    }
                    sb.Append("| region weight (sum, verts>0.5): " + string.Join(" ", sum.Where(kv => kv.Key.EndsWith("_L") || !kv.Key.Contains("Mune")).OrderByDescending(kv => kv.Value).Take(16).Select(kv => $"{kv.Key} {kv.Value:F0}/{(major.TryGetValue(kv.Key, out var m) ? m : 0)}")));
                }
                return sb.ToString();
            };
            // root-rot <L|R|both> <yaw|pitch|roll|slide|lift> <degrees|mm> <pre|post> | root-rot off: turns the breast root
            // bone every frame about the spine's up (yaw: towards the middle), right (pitch: up) or forward (roll) axis, or
            // slides it (slide: towards the middle, lift: up; mm), right before the breast physics step (pre) or after it (post).
            DevJob.Handlers["root-rot"] = a =>
            {
                var v = a.Split(new[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries);
                foreach (var t in _turns) t.Restore();
                _turns.Clear();
                BreastForce.PreStep = null;
                if (_turnPost != null) Object.Destroy(_turnPost.gameObject);
                _turnPost = null;
                if (v.Length == 0 || v[0] == "off") return "root turn off";
                var c = Controllers().FirstOrDefault();
                if (c == null || v.Length < 4) return "usage: root-rot <L|R|both> <yaw|pitch|roll> <deg> <pre|post>";
                var spine = Bone(c.ChaControl, "cf_J_Spine03");
                var axis = v[1] == "yaw" ? Vector3.up : v[1] == "pitch" ? Vector3.right : Vector3.forward;
                foreach (var side in v[0] == "both" ? new[] { "L", "R" } : new[] { v[0].ToUpperInvariant() })
                {
                    var b = Bone(c.ChaControl, "cf_J_Mune00_" + side);
                    if (b == null || spine == null) return "bones not found";
                    // yaw towards the middle for both: mirror the left one
                    float amount = DevJob.F(v[2]);
                    float mirror = side == "L" ? 1f : -1f; // positive: towards the middle
                    if (v[1] == "slide") { _turns.Add(new RootTurner { Bone = b, Spine = spine, Move = new Vector3(mirror * amount * 0.01f, 0f, 0f) }); continue; }
                    if (v[1] == "lift") { _turns.Add(new RootTurner { Bone = b, Spine = spine, Move = new Vector3(0f, amount * 0.01f, 0f) }); continue; }
                    float deg = amount * (v[1] == "pitch" ? -1f : mirror);
                    _turns.Add(new RootTurner { Bone = b, Spine = spine, SpineAxis = axis, Degrees = deg });
                }
                if (v[3] == "pre")
                {
                    var map = new Dictionary<DynamicBone_Ver02, RootTurner>();
                    for (int s2 = 0; s2 < 2; s2++)
                    {
                        var db = BreastForce.Physics(c.ChaControl, s2);
                        var t = _turns.FirstOrDefault(x => x.Bone.name.EndsWith(s2 == 0 ? "_L" : "_R"));
                        if (db != null && t != null) map[db] = t;
                    }
                    BreastForce.PreStep = db => { if (map.TryGetValue(db, out var t)) t.Apply(); };
                    return $"turning {_turns.Count} root(s) before physics ({map.Count} physics found)";
                }
                _turnPost = new GameObject("BustSquish root-rot").AddComponent<RootTurnPost>();
                _turnPost.Turns.AddRange(_turns);
                return $"turning {_turns.Count} root(s) after physics";
            };
            DevJob.Handlers["root-rot-stat"] = _ => string.Join(" ", _turns.Select(t => $"{t.Bone.name} rebased {t.Rebased} local {t.Bone.localEulerAngles}"));
            // parts snap | parts: how far each part of each breast moved since the snapshot (spine space, mm): tip, cleavage
            // side, outer side, top, bottom, base (breast tissue), and the chest skin around it (should stay).
            DevJob.Handlers["parts"] = a =>
            {
                var c = Controllers().FirstOrDefault();
                var body = c?.Body;
                var spine = c != null ? Bone(c.ChaControl, "cf_J_Spine03") : null;
                if (c == null || body == null || spine == null) return "no body";
                var rest = c.RestPositions;
                if (a.Trim() == "snap") { _snap = (Vector3[])rest.Clone(); return "snapshot " + rest.Length; }
                if (_snap == null || _snap.Length != rest.Length) return "no snapshot";
                var reg = body.Region; var sb = new StringBuilder();
                for (int side = 0; side < 2; side++)
                {
                    // breast tissue of this side in spine space, at the snapshot
                    var idx = new List<int>();
                    for (int i = 0; i < rest.Length; i++) if (reg.Side[i] == side && reg.BustWeight[i] >= 0.5f) idx.Add(i);
                    if (idx.Count == 0) continue;
                    var loc = idx.ToDictionary(i => i, i => spine.InverseTransformPoint(_snap[i]));
                    float Q(System.Func<Vector3, float> f, float q) { var l = idx.Select(i => f(loc[i])).OrderBy(x => x).ToList(); return l[(int)(q * (l.Count - 1))]; }
                    float inward = side == 0 ? 1f : -1f; // spine x: left breast at -x, middle towards +x
                    float xIn = Q(p => p.x * inward, 0.8f), xOut = Q(p => p.x * inward, 0.2f);
                    float yTop = Q(p => p.y, 0.8f), yBot = Q(p => p.y, 0.2f), zTip = Q(p => p.z, 0.85f), zBase = Q(p => p.z, 0.2f);
                    var parts = new (string, System.Func<Vector3, bool>)[]
                    {
                        ("tip", p => p.z >= zTip), ("cleavage", p => p.x * inward >= xIn), ("outer", p => p.x * inward <= xOut),
                        ("top", p => p.y >= yTop), ("bottom", p => p.y <= yBot), ("base", p => p.z <= zBase),
                    };
                    sb.Append(side == 0 ? "L:" : " | R:");
                    foreach (var (name, f) in parts)
                    {
                        var sel = idx.Where(i => f(loc[i])).ToList();
                        var d = sel.Aggregate(Vector3.zero, (acc, i) => acc + spine.InverseTransformVector(rest[i] - _snap[i])) / Mathf.Max(sel.Count, 1);
                        sb.Append($" {name} ({d.x * inward * 100f:F0} in,{d.y * 100f:F0} up,{d.z * 100f:F0} fwd)");
                    }
                    var chest = Enumerable.Range(0, rest.Length).Where(i => reg.Side[i] == side && reg.BustWeight[i] < 0.05f && reg.Mask[i] > 0f).ToList();
                    float cm = chest.Count > 0 ? chest.Max(i => (rest[i] - _snap[i]).magnitude) : 0f;
                    float cmean = chest.Count > 0 ? chest.Average(i => (rest[i] - _snap[i]).magnitude) : 0f;
                    sb.Append($" chest skin mean {cmean * 100f:F1} max {cm * 100f:F1}");
                }
                return sb.ToString() + " (mm)";
            };
            DevJob.Handlers["bone-rot"] = a =>
            {
                // bone-rot <bone> dx dy dz seconds: turns a Studio FK bone by that many degrees over the time.
                var parts = a.Split(new[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries);
                var c = Controllers().FirstOrDefault();
                var oci = c != null ? KKAPI.Studio.StudioObjectExtensions.GetOCIChar(c.ChaControl) : null;
                if (oci == null || parts.Length < 5) return "usage: bone-rot <bone> dx dy dz seconds";
                var bi = oci.listBones.FirstOrDefault(b => b.guideObject != null && b.guideObject.transformTarget != null
                    && b.guideObject.transformTarget.name == parts[0]);
                if (bi == null) return "no FK bone " + parts[0];
                var go = new GameObject("BustSquish bone-rot");
                var t = go.AddComponent<FkTurner>();
                t.Amount = bi.guideObject.changeAmount;
                t.PerSecond = new Vector3(DevJob.F(parts[1]), DevJob.F(parts[2]), DevJob.F(parts[3])) / Mathf.Max(DevJob.F(parts[4]), 0.01f);
                t.Left = DevJob.F(parts[4]);
                return $"turning {parts[0]} (FK {oci.oiCharInfo.enableFK}, IK {oci.oiCharInfo.enableIK}) from {t.Amount.rot}";
            };
            DevJob.Handlers["arms"] = _ => string.Join(" | ", Object.FindObjectsOfType<ChaControl>().Select(ch =>
            {
                var f = ArmCapsules.Get(ch);
                return ch.fileParam.fullname + (f == null ? ": no body" : $": radius mm upper/forearm/hand L {ArmCapsules.Mm(f, 0)} R {ArmCapsules.Mm(f, 1)}");
            }));
            DevJob.Handlers["arm-colliders"] = _ => string.Join(" | ", Object.FindObjectsOfType<ChaControl>().Select(ch =>
            {
                // The character's own colliders on arm and hand bones, with radius in mm.
                var sb = new StringBuilder(ch.fileParam.fullname + ":");
                foreach (var dbc in ch.GetComponentsInChildren<DynamicBoneCollider>(true))
                    if (IsArm(dbc.transform, ch.transform)) sb.Append($" db {dbc.name} {dbc.m_Radius * Mathf.Abs(dbc.transform.lossyScale.x) * 100f:F0}");
                foreach (var col in ch.GetComponentsInChildren<Collider>(true))
                {
                    if (!IsArm(col.transform, ch.transform)) continue;
                    float r = col is SphereCollider sc ? sc.radius : col is CapsuleCollider cc ? cc.radius : -1f;
                    var ls = col.transform.lossyScale;
                    sb.Append($" {col.GetType().Name} {col.name} {(r < 0 ? "?" : (r * Mathf.Max(Mathf.Abs(ls.x), Mathf.Abs(ls.y), Mathf.Abs(ls.z)) * 100f).ToString("F0"))}");
                }
                return sb.ToString();
            }));
            DevJob.Handlers["fps"] = a =>
            {
                int n = (int)DevJob.F(a.Trim().Length == 0 ? "0" : a.Trim());
                QualitySettings.vSyncCount = 0;
                Application.targetFrameRate = n > 0 ? n : -1;
                return "target frame rate " + Application.targetFrameRate;
            };
            DevJob.Handlers["physics"] = a =>
            {
                var c = Controllers().FirstOrDefault();
                var db = c != null ? BreastForce.Physics(c.ChaControl, 0) : null;
                if (db == null) return "no physics";
                db.enabled = a.Trim() != "off";
                return "left breast physics enabled " + db.enabled;
            };
            DevJob.Handlers["probe-move"] = a =>
            {
                var v = a.Split(new[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries).Select(DevJob.F).ToArray();
                var f = _probe != null ? _probe.GetComponent<ProbeFollower>() : null;
                if (f == null || f.Anchor == null || v.Length < 4) return "usage: probe-move dx dy dz seconds (needs a below/side/front probe)";
                var local = f.Anchor.InverseTransformVector(new Vector3(v[0], v[1], v[2]));
                f.MoveLocalPerSecond = local / Mathf.Max(v[3], 0.01f);
                f.MoveLeft = v[3];
                return $"moving probe by ({v[0]}, {v[1]}, {v[2]}) over {v[3]} s";
            };
            DevJob.Handlers["keep-side"] = a => { SquishSolver.KeepSide = a.Trim() != "off"; return "keep side " + SquishSolver.KeepSide; };
            DevJob.Handlers["contacts"] = a =>
            {
                // contacts L|R: per source, groups in contact by bust weight band, with their mean and max depth (mm).
                var c = Controllers().FirstOrDefault();
                if (c == null || c.Solver == null || c.Topology == null) return "no solver";
                byte want = (byte)(a.Trim().ToUpperInvariant() == "R" ? 1 : 0);
                var raw = c.Solver.RawPush; var rs = c.Solver.RawShape; var fol = c.GroupFollow; var sd = c.GroupSide;
                var shp = c.LastShapeList; var srcs = c.GatherSources;
                var rows = new Dictionary<string, float[]>();
                for (int g = 0; g < raw.Length && g < fol.Length; g++)
                {
                    if (sd[g] != want || rs[g] < 0) continue;
                    var t = rs[g] < shp.Count ? srcs.Get(shp[rs[g]].SourceId) : null;
                    string src = t != null ? t.name : "?";
                    int band = fol[g] < 0.2f ? 0 : fol[g] < 0.5f ? 1 : fol[g] < 0.8f ? 2 : 3;
                    string key = src + " f" + new[] { "<.2", "<.5", "<.8", ">=.8" }[band];
                    if (!rows.TryGetValue(key, out var r)) rows[key] = r = new float[3];
                    float d = raw[g].magnitude * 100f;
                    r[0]++; r[1] += d; r[2] = Mathf.Max(r[2], d);
                }
                return string.Join(" | ", rows.OrderBy(k => k.Key).Select(k => $"{k.Key}: n {k.Value[0]} mean {k.Value[1] / k.Value[0]:F1} max {k.Value[2]:F1}"));
            };
            DevJob.Handlers["offsets"] = _ =>
            {
                var c = Controllers().FirstOrDefault();
                if (c == null || c.Body == null) return "no body";
                var o = c.CurrentOffsets; var n = c.LastNormals;
                int outN = 0; float outMax = 0f; int inN = 0;
                for (int i = 0; i < o.Length && i < n.Length; i++)
                {
                    float d = Vector3.Dot(o[i], n[i]);
                    if (d > 0.005f) { outN++; outMax = Mathf.Max(outMax, d); }
                    if (d < -0.005f) inN++;
                }
                return $"out > 0.5 mm: {outN} (max {outMax * 100f:F1} mm), in: {inN}";
            };
            DevJob.Handlers["chestdent"] = _ => string.Join(" | ", Controllers().Where(c => c.Body != null).Select(c =>
            {
                // Deepest inward offset by breast-bone weight: chest skin (< 0.05), the breast's base (0.05..0.35), breast.
                var o = c.CurrentOffsets; var n = c.LastNormals; var w = c.Body!.Region.BustWeight;
                float chest = 0f, bsse = 0f, breast = 0f;
                for (int i = 0; i < o.Length && i < n.Length && i < w.Length; i++)
                {
                    float d = -Vector3.Dot(o[i], n[i]);
                    if (w[i] < RegionSelect.MinBustWeight) chest = Mathf.Max(chest, d);
                    else if (w[i] < RegionSelect.FullBustWeight) bsse = Mathf.Max(bsse, d);
                    else breast = Mathf.Max(breast, d);
                }
                return $"{c.ChaControl.fileParam.fullname}: deepest chest {chest * 100f:F1} mm, base {bsse * 100f:F1} mm, breast {breast * 100f:F1} mm";
            }).ToArray());
            DevJob.Handlers["rootplane"] = _ => string.Join(" | ", Controllers().Where(c => c.Body != null).Select(c =>
            {
                // Dev: height of the skin in front of the plane through each breast root along its wall direction.
                c.DevWall(out var rl, out var rr, out var wl, out var wr);
                var w = c.Body!.Region.BustWeight; var side = c.Body.Region.Side; var pos = c.LastPositions;
                var o = c.CurrentOffsets; var nrm = c.LastNormals;
                float H(int i) => side[i] == 0 ? Vector3.Dot(pos[i] - rl, wl) : Vector3.Dot(pos[i] - rr, wr);
                string Q(IEnumerable<float> v) { var a = v.OrderBy(x => x).ToArray(); return a.Length == 0 ? "-" : $"min {a[0] * 100f:F0} q10 {a[a.Length / 10] * 100f:F0} med {a[a.Length / 2] * 100f:F0} q90 {a[a.Length * 9 / 10] * 100f:F0} max {a[a.Length - 1] * 100f:F0} mm (n {a.Length})"; }
                var idx = Enumerable.Range(0, Mathf.Min(pos.Length, Mathf.Min(o.Length, nrm.Length))).ToList();
                var deep = idx.Select(i => (i, d: -Vector3.Dot(o[i], nrm[i]))).Where(x => x.d > 0.05f).OrderByDescending(x => x.d).Take(60).ToList();
                return $"{c.ChaControl.fileParam.fullname}: halo/chest skin (w<0.05) {Q(idx.Where(i => w[i] < 0.05f).Select(H))}; breast (w>=0.35) {Q(idx.Where(i => w[i] >= 0.35f).Select(H))}; "
                    + $"deepest dents: {string.Join(", ", deep.Take(12).Select(x => $"{x.d * 100f:F0}mm@h{H(x.i) * 100f:F0} w{w[x.i]:F2}").ToArray())}";
            }).ToArray());
            DevJob.Handlers["window"] = a =>
            {
                // window off | window <tab index>
                var t = a.Trim();
                if (t == "off") { SettingsWindow.DevShow(false, -1); return "window off"; }
                SettingsWindow.DevShow(true, int.TryParse(t, out int i) ? i : -1);
                return "window on " + t;
            };
            DevJob.Handlers["profile"] = _ =>
            {
                // Mean inward displacement (mm) of the skin by distance from the probe's surface: how far a dent spreads.
                var c = Controllers().FirstOrDefault();
                if (c == null || c.Body == null || _probe == null) return "no body or probe";
                var o = c.CurrentOffsets; var n = c.LastNormals; var pts = c.LastPositions;
                var sc = _probe.GetComponent<SphereCollider>();
                float rad = sc != null ? sc.radius * _probe.transform.lossyScale.x : 0f;
                var center = _probe.transform.position;
                float[] edges = { 0f, 0.05f, 0.1f, 0.2f, 0.3f, 0.4f, 0.6f, 0.8f };
                var sum = new float[edges.Length]; var cnt = new int[edges.Length];
                for (int i = 0; i < o.Length && i < n.Length && i < pts.Length; i++)
                {
                    float d = (pts[i] - center).magnitude - rad;
                    int b = -1;
                    for (int k = edges.Length - 1; k >= 0; k--) if (d >= edges[k]) { b = k; break; }
                    if (b < 0) b = 0;
                    sum[b] += -Vector3.Dot(o[i], n[i]); cnt[b]++;
                }
                var parts = new List<string>();
                for (int k = 0; k < edges.Length; k++)
                    if (cnt[k] > 0) parts.Add($"{edges[k] * 100f:F0}+ mm: {sum[k] / cnt[k] * 100f:F2} (n {cnt[k]})");
                return string.Join(" | ", parts);
            };
            DevJob.Handlers["ease"] = _ => string.Join(" || ", Controllers().Select(c => c.Solver == null ? "-" : string.Join("; ", c.Solver.EaseLog)));
            DevJob.Handlers["clones"] = _ => $"mesh clones alive {CloneCount()}, controllers {SquishController.All.Count}";
            DevJob.Handlers["state"] = _ => string.Join(" | ", Controllers().Select(State));
            // preset-save <name> | preset-delete | preset-value <index 0-8> <value> | picker <id>|off: the Breasts card's actions.
            DevJob.Handlers["preset-save"] = a => string.Join(" | ", Controllers().Take(1).Select(c => AreaPresetCard.For(Core.AreaKind.Breasts).SaveAs(c, a) + " " + State(c)));
            DevJob.Handlers["preset-delete"] = _ => string.Join(" | ", Controllers().Take(1).Select(c => AreaPresetCard.For(Core.AreaKind.Breasts).Delete(c) + " " + State(c)));
            DevJob.Handlers["preset-value"] = a =>
            {
                var f = a.Trim().Split(' ');
                var c = Controllers().FirstOrDefault();
                if (c == null || !c.Preset.Has || f.Length < 2) return "needs a character with a preset, index and value";
                var s = c.Preset.Shape;
                s.Set(int.Parse(f[0]), float.Parse(f[1], System.Globalization.CultureInfo.InvariantCulture));
                c.Preset.Shape = s;
                return State(c);
            };
            // garment-preset <slot> <name>|custom: the first character's worn garment in that slot takes the preset.
            DevJob.Handlers["garment-preset"] = a =>
            {
                var f = a.Trim().Split(new[] { ' ' }, 2);
                var c = Controllers().FirstOrDefault();
                if (c == null || f.Length < 2 || !int.TryParse(f[0], out int slot)) return "garment-preset <slot> <name>|custom";
                var w = c.Garments.WornNow(c.ChaControl).FirstOrDefault(g => g.Slot == slot);
                if (w.Key == null) return "nothing worn in slot " + slot;
                bool ok = Clothing.ClothingTab.ApplyPreset(w.Slot, w.Key, w.Name, f[1] == "custom" ? "" : f[1]);
                var s = Clothing.Garments.Store.Get(w.Slot, w.Key);
                return $"{w.Name} ({w.Key}): {ok}, preset '{s.Preset}', stiffness {s.Stiffness} gap {s.GapMm} hold {s.Hold}";
            };
            DevJob.Handlers["picker"] = a => { Ui.Rows.OpenPicker = a.Trim() == "off" ? null : a.Trim(); return "picker " + a; };
            // area-preset <butt|thighs|breasts> <name>|none: every character takes that area's preset (or none: the global config).
            DevJob.Handlers["area-preset"] = a =>
            {
                var f = a.Trim().Split(new[] { ' ' }, 2);
                if (f.Length < 1 || !System.Enum.TryParse<Core.AreaKind>(f[0], true, out var kind)) return "area-preset <butt|thighs|breasts> <name>|none";
                string name = f.Length > 1 ? f[1].Trim() : "";
                bool none = name.Length == 0 || name == "none";
                return string.Join(" | ", Controllers().Select(c => c.ApplyPreset(kind, none ? null : name) ? State(c) : c.ChaControl.fileParam.fullname + ": unknown preset " + name));
            };
            // area-global <butt|thighs|breasts> <name>: the global values of that area take the preset.
            DevJob.Handlers["area-global"] = a =>
            {
                var f = a.Trim().Split(new[] { ' ' }, 2);
                if (f.Length < 2 || !System.Enum.TryParse<Core.AreaKind>(f[0], true, out var kind)) return "area-global <butt|thighs|breasts> <name>";
                string msg = AreaPresetCard.GlobalFor(kind).ApplyGlobal(f[1].Trim());
                var g = Plugin.Cfg.Area(kind);
                return (msg.Length > 0 ? msg + " " : "") + $"{kind} global softness {g.Softness:0.###} depth {g.MaxDepthMm:0.#} give way {g.GiveWay:0.###}";
            };
            // settings-preset save|load <name>: all config values as a settings preset.
            DevJob.Handlers["settings-preset"] = a =>
            {
                var f = a.Trim().Split(new[] { ' ' }, 2);
                if (f.Length < 2) return "settings-preset save|load <name>";
                var cfg = Plugin.Instance.Config;
                string msg = f[0] == "save" ? SettingsPresetCard.SaveAs(f[1], cfg, "Window") : SettingsPresetCard.Load(f[1].Trim(), cfg, "Window");
                var g = Plugin.Cfg.Global();
                return (msg.Length > 0 ? msg + " " : "") + $"breasts softness {g.Softness:0.###}, butt softness {Plugin.Cfg.Area(Core.AreaKind.Butt).Softness:0.###}, enabled {Plugin.Cfg.Enabled}";
            };
            // preset <name>|none: every character takes the breast preset (or none: the global config).
            DevJob.Handlers["preset"] = a =>
            {
                string name = string.Join(" ", a).Trim();
                bool none = name.Length == 0 || name == "none";
                return string.Join(" | ", Controllers().Select(c => c.ApplyPreset(none ? null : name) ? State(c) : c.ChaControl.fileParam.fullname + ": unknown preset " + name));
            };
        }

        private static GameObject? _foreign;

        private static bool IsArm(Transform t, Transform root)
        {
            var names = new List<string>();
            for (var x = t; x != null && x != root; x = x.parent) names.Add(x.name);
            return ColliderFilter.IsOwnArmOrHand(names);
        }

        private static string F(Vector3 v) => $"({v.x:F4}, {v.y:F4}, {v.z:F4})";

        private static Transform? Bone(ChaControl cha, string name) =>
            cha.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == name);

        private static int CloneCount() =>
            Resources.FindObjectsOfTypeAll<Mesh>().Count(m => m != null && m.name.EndsWith(BodyMesh.CloneSuffix, System.StringComparison.Ordinal));

        private static void Dump(SquishController c, string file)
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            string V(Vector3 v) => string.Format(inv, "{0:R} {1:R} {2:R}", v.x, v.y, v.z);
            var sb = new StringBuilder();
            var p = Plugin.Cfg.Params;
            sb.AppendLine(string.Format(inv, "M {0:R} {1:R} {2:R} {3:R}", p.Skin, p.MaxDepth, p.Softness, p.BulgeShare));
            for (int i = 0; i < c.RestPositions.Length; i++) sb.AppendLine("P " + V(c.RestPositions[i]) + " " + V(c.LastNormals[i])); // unshifted: P + O is the skin as shown
            for (int i = 0; i < c.LastTargets.Length; i++) sb.AppendLine("O " + V(c.LastTargets[i]));
            if (c.Body != null)
            {
                var local = new System.Collections.Generic.Dictionary<int, int>();
                var rv = c.Body.Region.Vertices;
                for (int i = 0; i < rv.Length; i++) local[rv[i]] = i;
                var tr = c.Body.Triangles;
                for (int t = 0; t + 2 < tr.Length; t += 3)
                    if (local.TryGetValue(tr[t], out int a) && local.TryGetValue(tr[t + 1], out int b) && local.TryGetValue(tr[t + 2], out int d))
                        sb.AppendLine($"T {a} {b} {d}");
            }
            foreach (var sh in c.LastShapes)
                switch (sh)
                {
                    case Core.SphereShape sp: sb.AppendLine("S " + V(sp.Center) + string.Format(inv, " {0:R} {1} {2}", sp.Radius, sp.SourceId, sp.Part)); break;
                    case Core.CapsuleShape cp: sb.AppendLine("C " + V(cp.A) + " " + V(cp.B) + string.Format(inv, " {0:R} {1} {2}", cp.Radius, cp.SourceId, cp.Part)); break;
                    case Core.BoxShape bx: sb.AppendLine("B " + V(bx.Center) + " " + V(bx.AxisX) + " " + V(bx.AxisY) + " " + V(bx.AxisZ) + " " + V(bx.HalfExtents)); break;
                    default: sb.AppendLine("U " + sh.GetType().Name); break;
                }
            System.IO.File.WriteAllText(file, sb.ToString());
        }

        private static string BodySpheresInfo(SquishController c)
        {
            var f = BodyShapes.Get(c.ChaControl);
            return f == null ? "spheres -" : $"spheres breast {BodyShapes.Mm(f, 0)}/{BodyShapes.Mm(f, 1)} cheek {BodyShapes.Mm(f, 2)}/{BodyShapes.Mm(f, 3)} mm";
        }

        private static SquishController[] Controllers() =>
            Object.FindObjectsOfType<SquishController>().Where(c => c.ChaControl != null && c.ChaControl.sex == 1).ToArray();

        private static string State(SquishController c)
        {
            var sb = new StringBuilder(c.ChaControl.fileParam.fullname);
            sb.Append($": enabled {c.SquishEnabled}, stood down {c.StoodDown}, built {c.Body != null}, shapes {c.LastShapes.Count}");
            sb.Append(c.Preset.Has ? $", preset {c.Preset.Name}{(c.Preset.Changed(Plugin.Cfg.Presets) ? " (changed)" : "")} softness {c.Shape.Softness:0.###} give way {c.Shape.GiveWay:0.###}" : ", preset none");
            foreach (var p in new[] { c.ButtPreset, c.ThighPreset })
                if (p.Has) sb.Append($", {p.Kind} preset {p.Name}{(p.Changed(Plugin.Cfg.Presets) ? " (changed)" : "")} softness {c.AreaShape(p.Kind, Plugin.Cfg).Softness:0.###}");
            if (c.Body != null)
            {
                float max = c.CurrentOffsets.Length == 0 ? 0f : c.CurrentOffsets.Max(o => o.magnitude);
                sb.Append($", max offset {max * 100f:F1} mm, mesh '{c.Body.Renderer.sharedMesh.name}' ({(c.Body.InPlace ? "in place" : "clone")})");
            }
            if (c.LastError.Length > 0) sb.Append(", error " + c.LastError);
            return sb.ToString();
        }

        /// <summary>probe &lt;sphere|capsule|box|mesh&gt; &lt;depthMm&gt; [L|R] [below|side|front] | probe off.
        /// With a direction the probe rides on the chest instead of chasing the nipple.</summary>
        private static string Probe(string args)
        {
            var a = args.Split(new[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries);
            if (_probe != null) Object.Destroy(_probe);
            _probe = null;
            if (a.Length == 0 || a[0] == "off") return "probe removed";
            var c = Controllers().FirstOrDefault();
            if (c == null) return "no female character";
            float depth = a.Length > 1 ? DevJob.F(a[1]) * 0.01f : 0.15f;
            string side = a.Length > 2 ? a[2].ToUpperInvariant() : "L";
            string from = a.Length > 3 ? a[3].ToLowerInvariant() : "";
            var bones = c.ChaControl.GetComponentsInChildren<Transform>(true);
            var nip = bones.FirstOrDefault(t => t.name == "cf_J_Mune_Nip02_s_" + side);
            var root = bones.FirstOrDefault(t => t.name == "cf_J_Mune00_s_" + side);
            if (nip == null || root == null) return "bust bones not found";
            var dir = (nip.position - root.position).normalized;
            var rot = Quaternion.LookRotation(dir, Vector3.up); // local z = outward

            _probe = new GameObject("BustSquish probe");
            switch (a[0])
            {
                case "sphere":
                {
                    var col = _probe.AddComponent<SphereCollider>();
                    col.radius = 0.3f;
                    _probe.transform.position = nip.position + dir * (0.3f - depth);
                    break;
                }
                case "finger":
                {
                    // A fingertip: 9 mm sphere.
                    var col = _probe.AddComponent<SphereCollider>();
                    col.radius = 0.09f;
                    _probe.transform.position = nip.position + dir * (0.09f - depth);
                    break;
                }
                case "capsule":
                {
                    var col = _probe.AddComponent<CapsuleCollider>();
                    col.radius = 0.2f; col.height = 1.6f; col.direction = 0; // across the breast
                    _probe.transform.SetPositionAndRotation(nip.position + dir * (0.2f - depth), rot);
                    break;
                }
                case "arm":
                {
                    // An upper arm: vertical capsule, 25 mm radius, 25 cm long.
                    var col = _probe.AddComponent<CapsuleCollider>();
                    col.radius = 0.25f; col.height = 2.5f; col.direction = 1;
                    _probe.transform.position = nip.position + dir * (0.25f - depth);
                    break;
                }
                case "box":
                {
                    var col = _probe.AddComponent<BoxCollider>();
                    col.size = new Vector3(0.8f, 0.8f, 0.4f);
                    _probe.transform.SetPositionAndRotation(nip.position + dir * (0.2f - depth), rot);
                    break;
                }
                case "mesh":
                {
                    var prim = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    var mesh = prim.GetComponent<MeshFilter>().sharedMesh;
                    Object.Destroy(prim);
                    var col = _probe.AddComponent<MeshCollider>();
                    col.sharedMesh = mesh;
                    col.convex = true; // non-convex mesh colliders are not supported (see MeshColliderShape)
                    _probe.transform.localScale = Vector3.one * 0.6f; // unit sphere mesh has radius 0.5 → 0.3
                    _probe.transform.position = nip.position + dir * (0.3f - depth);
                    break;
                }
                default:
                    Object.Destroy(_probe);
                    _probe = null;
                    return "unknown probe " + a[0];
            }
            var f = _probe.AddComponent<ProbeFollower>();
            float pr = a[0] == "sphere" || a[0] == "mesh" ? 0.3f : a[0] == "arm" ? 0.25f : a[0] == "finger" ? 0.09f : 0.2f;
            f.Nip = nip; f.Root = root; f.Offset = pr - depth;
            if (from.Length > 0)
            {
                // Rides on the chest (cf_J_Spine03), not on the breast: the breast can give way under it.
                float r = pr;
                var spine = bones.FirstOrDefault(t => t.name == "cf_J_Spine03");
                var pts = c.LastPositions;
                var sides = c.Body?.Region.Side;
                if (spine == null || pts.Length == 0 || sides == null) { Object.Destroy(_probe); _probe = null; return "no spine or region (touch the breast once first)"; }
                byte want = (byte)(side == "L" ? 0 : 1);
                Vector3 dirOut; Vector3 surface = nip.position;
                float best = float.MinValue;
                var follow = c.Body!.Region.BustWeight;
                var lateral = side == "L" ? -spine.right : spine.right;
                Vector3 outward = from == "below" ? Vector3.down : from == "side" ? lateral
                    : from == "rear" ? (lateral - spine.forward).normalized : dir;
                // The region point furthest along the probing direction (lowest, outermost, frontmost), core breast only.
                for (int i = 0; i < pts.Length; i++)
                {
                    if (sides[i] != want || follow[i] < 0.8f) continue;
                    float d = Vector3.Dot(pts[i], outward);
                    if (d > best) { best = d; surface = pts[i]; }
                }
                dirOut = outward;
                f.Anchor = spine;
                f.AnchorLocal = spine.InverseTransformPoint(surface + dirOut * (r - depth));
                _probe.transform.position = f.Anchor.TransformPoint(f.AnchorLocal);
            }
            return $"{a[0]} at {_probe.transform.position} pressing {depth * 100f:F0} mm into {side}";
        }

        private static string BustSize(string args)
        {
            var c = Controllers().FirstOrDefault();
            if (c == null) return "no female character";
            float before = c.ChaControl.GetShapeBodyValue(1);
            if (args.Trim().Length == 0) return $"bust size {before:F3}";
            c.ChaControl.SetShapeBodyValue(1, DevJob.F(args.Trim()));
            return $"bust size {before:F3} -> {c.ChaControl.GetShapeBodyValue(1):F3}";
        }
    }

    /// <summary>Dev: writes a fixed Force every frame, like HS2PE may.</summary>
    internal sealed class ForeignForceWriter : MonoBehaviour
    {
        public DynamicBone_Ver02? Db;
        public Vector3 Value;
        private void Update() { if (Db != null) Db.Force = Value; }
    }

    /// <summary>Dev: turns a Studio FK bone over time, then removes itself.</summary>
    internal sealed class FkTurner : MonoBehaviour
    {
        public Studio.ChangeAmount Amount = null!;
        public Vector3 PerSecond;
        public float Left;
        private void Update()
        {
            float dt = Mathf.Min(Time.deltaTime, Left);
            Amount.rot += PerSecond * dt;
            Left -= dt;
            if (Left <= 0f) Destroy(gameObject);
        }
    }
}
