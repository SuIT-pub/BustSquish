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

        private void LateUpdate()
        {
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
                var inv = System.Globalization.CultureInfo.InvariantCulture;
                string V(Vector3 v) => string.Format(inv, "{0:R} {1:R} {2:R}", v.x, v.y, v.z);
                var cs = Controllers();
                for (int k = 0; k < cs.Length; k++)
                {
                    var c = cs[k];
                    var sb = new StringBuilder();
                    var p = Plugin.Cfg.Params;
                    sb.AppendLine(string.Format(inv, "M {0:R} {1:R} {2:R} {3:R}", p.Skin, p.MaxDepth, p.Softness, p.BulgeShare));
                    for (int i = 0; i < c.LastPositions.Length; i++) sb.AppendLine("P " + V(c.LastPositions[i]) + " " + V(c.LastNormals[i]));
                    for (int i = 0; i < c.LastTargets.Length; i++) sb.AppendLine("O " + V(c.LastTargets[i]));
                    foreach (var sh in c.LastShapes)
                        switch (sh)
                        {
                            case Core.SphereShape sp: sb.AppendLine("S " + V(sp.Center) + string.Format(inv, " {0:R}", sp.Radius)); break;
                            case Core.CapsuleShape cp: sb.AppendLine("C " + V(cp.A) + " " + V(cp.B) + string.Format(inv, " {0:R}", cp.Radius)); break;
                            case Core.BoxShape bx: sb.AppendLine("B " + V(bx.Center) + " " + V(bx.AxisX) + " " + V(bx.AxisY) + " " + V(bx.AxisZ) + " " + V(bx.HalfExtents)); break;
                            default: sb.AppendLine("U " + sh.GetType().Name); break;
                        }
                    System.IO.File.WriteAllText(path.Trim() + "." + k + ".txt", sb.ToString());
                }
                int nan = cs.Sum(c => c.CurrentOffsets.Count(o => float.IsNaN(o.x) || float.IsNaN(o.y) || float.IsNaN(o.z)));
                return $"dumped {cs.Length} controllers, NaN offsets {nan}";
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
            DevJob.Handlers["clones"] = _ => $"mesh clones alive {CloneCount()}, controllers {SquishController.All.Count}";
            DevJob.Handlers["state"] = _ => string.Join(" | ", Controllers().Select(State));
        }

        private static int CloneCount() =>
            Resources.FindObjectsOfTypeAll<Mesh>().Count(m => m != null && m.name.EndsWith(BodyMesh.CloneSuffix, System.StringComparison.Ordinal));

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

        /// <summary>probe &lt;sphere|capsule|box|mesh&gt; &lt;depthMm&gt; [L|R] | probe off</summary>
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
                case "capsule":
                {
                    var col = _probe.AddComponent<CapsuleCollider>();
                    col.radius = 0.2f; col.height = 1.6f; col.direction = 0; // across the breast
                    _probe.transform.SetPositionAndRotation(nip.position + dir * (0.2f - depth), rot);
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
            // Keep pressing the same depth into the nipple every frame (the scene animates, the breast jiggles).
            var f = _probe.AddComponent<ProbeFollower>();
            f.Nip = nip; f.Root = root; f.Offset = a[0] == "sphere" || a[0] == "mesh" ? 0.3f - depth : 0.2f - depth;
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
}
