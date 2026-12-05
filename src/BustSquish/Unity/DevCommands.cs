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

    /// <summary>Dev-job commands for in-game checks (BepInEx/config/BustSquish.devjob.txt).</summary>
    internal static class DevCommands
    {
        private static GameObject? _probe;

        public static void Register()
        {
            DevJob.Handlers["probe"] = Probe;
            DevJob.Handlers["timing"] = _ => string.Join(" | ", Controllers().Select(c => $"{c.ChaControl.fileParam.fullname}: {c.Timing}"));
            DevJob.Handlers["timing-reset"] = _ => { foreach (var c in Controllers()) { c.Timing.Clear(); System.Array.Clear(c.Phase, 0, 6); c.PhaseFrames = 0; } System.Array.Clear(ColliderGather.PartMs, 0, 3); foreach (var c in Controllers()) if (c.Solver != null) System.Array.Clear(c.Solver.SectionTicks, 0, 6); return "ok"; };
            DevJob.Handlers["solver"] = _ => string.Join(" | ", Controllers().Where(c => c.Solver != null).Select(c =>
                $"near {c.Solver!.LastNear} active {c.Solver.LastActive} iters {c.Solver.LastIters}; sections prep/contact/hops/relax/bulge/out ms total {string.Join(" ", c.Solver.SectionTicks.Select(t => (t * 1000.0 / System.Diagnostics.Stopwatch.Frequency).ToString("F1")))}; gather parts db/unity/fingers total ms {string.Join(" ", ColliderGather.PartMs.Select(x => x.ToString("F2")))}"));
            DevJob.Handlers["phases"] = _ => string.Join(" | ", Controllers().Select(c => c.PhaseFrames == 0 ? "no busy frames"
                : "gather/skin/solve/ease/normals/write ms per busy frame: " + string.Join(" ", c.Phase.Select(x => (x / c.PhaseFrames).ToString("F3"))) + $" (n {c.PhaseFrames})"));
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
            DevJob.Handlers["move-last"] = a =>
            {
                var v = a.Split(new[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries).Select(DevJob.F).ToArray();
                var last = Studio.Studio.Instance.dicObjectCtrl.Values.OfType<Studio.OCIChar>().LastOrDefault();
                if (last == null || v.Length < 4) return "usage: move-last x y z rotY";
                last.objectInfo.changeAmount.pos = new Vector3(v[0], v[1], v[2]);
                last.objectInfo.changeAmount.rot = new Vector3(0f, v[3], 0f);
                return $"moved {last.charInfo.fileParam.fullname} to {last.objectInfo.changeAmount.pos}, rot {v[3]}";
            };
            DevJob.Handlers["pose"] = a =>
            {
                var c = Controllers().FirstOrDefault();
                var oci = c != null ? KKAPI.Studio.StudioObjectExtensions.GetOCIChar(c.ChaControl) : null;
                if (oci == null) return "no female character";
                string path = System.IO.Path.Combine(UserData.Path, "studio/pose/" + a.Trim());
                return $"pose {path}: {Studio.PauseCtrl.Load(oci, path)}";
            };
            DevJob.Handlers["force"] = _ => string.Join(" | ", Controllers().Select(c =>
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
                sb.Append($" chestFwd {F(c.Force.LastChestForward)} spine fwd {F(spine != null ? spine.forward : Vector3.zero)} up {F(spine != null ? spine.up : Vector3.zero)} right {F(spine != null ? spine.right : Vector3.zero)} giveWay {Plugin.Cfg.GiveWay} room {c.Room * 100f:F0} mm");
                return sb.ToString();
            }));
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
            for (int i = 0; i < c.LastPositions.Length; i++) sb.AppendLine("P " + V(c.LastPositions[i]) + " " + V(c.LastNormals[i]));
            for (int i = 0; i < c.LastTargets.Length; i++) sb.AppendLine("O " + V(c.LastTargets[i]));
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

        private static SquishController[] Controllers() =>
            Object.FindObjectsOfType<SquishController>().Where(c => c.ChaControl != null && c.ChaControl.sex == 1).ToArray();

        private static string State(SquishController c)
        {
            var sb = new StringBuilder(c.ChaControl.fileParam.fullname);
            sb.Append($": enabled {c.SquishEnabled}, stood down {c.StoodDown}, built {c.Body != null}, shapes {c.LastShapes.Count}");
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
