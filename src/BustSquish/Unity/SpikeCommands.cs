using System.Diagnostics;
using System.Linq;
using System.Text;
using AIChara;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace BustSquish.Unity
{
    /// <summary>Task 2 spike: <c>dump</c> and a static <c>dent &lt;mm&gt;</c> through <see cref="BodyMesh"/>.
    /// Replaced by the controller's dev commands in Task 6.</summary>
    [DefaultExecutionOrder(30000)]
    internal sealed class SpikeCommands : MonoBehaviour
    {
        private BodyMesh? _body;
        private readonly System.Collections.Generic.List<AttachedMesh> _attached = new System.Collections.Generic.List<AttachedMesh>();
        private string _attachInfo = "";
        private readonly string[] _sideInfo = new string[2];
        private int _rebuilds;
        private int[] _group = new int[0];      // per region vertex: index of the first region vertex at the same position
        private Vector3[] _gNrm = new Vector3[0];
        private float _depth;
        private float _sigma = 0.25f;
        private bool _weld = true;
        private readonly Transform?[] _nips = new Transform?[2];
        private readonly Stopwatch _swSkin = new Stopwatch(), _swWrite = new Stopwatch();
        private double _sumSkin, _sumWrite;
        private Vector3[] _pos = new Vector3[0], _nrm = new Vector3[0], _off = new Vector3[0];
        private readonly Stopwatch _sw = new Stopwatch();
        private double _sumMs, _maxMs;
        private int _frames;

        public static void Register(GameObject host)
        {
            var spike = host.AddComponent<SpikeCommands>();
            DevJob.Handlers["dump"] = _ => spike.Dump();
            DevJob.Handlers["dent"] = a =>
            {
                var parts = a.Split(' ');
                if (parts.Length > 1) spike._sigma = DevJob.F(parts[1]);
                return spike.Dent(DevJob.F(parts[0]));
            };
            DevJob.Handlers["nipinfo"] = _ => spike.NipInfo();
            DevJob.Handlers["near-nip"] = _ => spike.NearNip();
            DevJob.Handlers["export"] = a => spike.Export(a);
            DevJob.Handlers["weld"] = a => { spike._weld = a != "off"; return "weld " + spike._weld; };
            DevJob.Handlers["dent-timing"] = _ => spike._frames == 0 ? "no frames" :
                $"total mean {spike._sumMs / spike._frames:F3} ms (skin {spike._sumSkin / spike._frames:F3}, write {spike._sumWrite / spike._frames:F3}), max {spike._maxMs:F3} ms over {spike._frames} frames after warm-up; clone still on renderer: {spike._body != null && spike._body.IsCurrent}";
        }

        internal static ChaControl? FirstFemale() =>
            FindObjectsOfType<ChaControl>().FirstOrDefault(c => c.sex != 0 && c.cmpBody != null);

        private bool Ensure(out string error)
        {
            error = "";
            if (_body != null && _body.IsCurrent) return true;
            if (_body != null)
            {
                _rebuilds++;
                Plugin.Log.LogWarning($"Spike: rebuilding, renderer mesh is now '{(_body.Renderer != null && _body.Renderer.sharedMesh != null ? _body.Renderer.sharedMesh.name : "null")}'");
            }
            _body?.Dispose();
            _body = null;
            foreach (var a in _attached) a.Mesh.Dispose();
            _attached.Clear();
            var cha = FirstFemale();
            if (cha == null) { error = "no female character"; return false; }
            var smr = cha.cmpBody.targetCustom.rendBody as SkinnedMeshRenderer;
            _body = BodyMesh.TryCreate(smr!, out error);
            if (_body == null) return false;
            var info = new StringBuilder();
            var root = cha.objRoot != null ? cha.objRoot.transform : cha.transform;
            foreach (var r in Attachments.Find(cha, smr!))
            {
                var m = BodyMesh.TryCreate(r, out var e);
                info.Append($" [{Attachments.Path(r.transform, root)}: {r.sharedMesh.vertexCount} verts, enabled {r.enabled && r.gameObject.activeInHierarchy}, ");
                if (m == null) info.Append("skipped: " + e + "]");
                else { _attached.Add(new AttachedMesh(m)); info.Append($"region {m.Count}]"); }
            }
            _attachInfo = info.Length == 0 ? " none" : info.ToString();
            _pos = new Vector3[_body.Count];
            _nrm = new Vector3[_body.Count];
            _off = new Vector3[_body.Count];
            _gNrm = new Vector3[_body.Count];
            _group = new int[_body.Count];
            var firstAt = new System.Collections.Generic.Dictionary<Vector3Int, int>();
            for (int i = 0; i < _body.Count; i++)
            {
                var p = _body.RestVertices[_body.Region.Vertices[i]];
                var k = new Vector3Int(Mathf.RoundToInt(p.x * 1e4f), Mathf.RoundToInt(p.y * 1e4f), Mathf.RoundToInt(p.z * 1e4f));
                if (!firstAt.TryGetValue(k, out int g)) { g = i; firstAt[k] = i; }
                _group[i] = g;
            }
            return true;
        }

        private string Dump()
        {
            if (!Ensure(out var error)) return error;
            var b = _body!;
            var sb = new StringBuilder();
            int left = b.Region.Side.Count(s => s == 0), right = b.Count - left;
            int halo = b.Region.Mask.Count(m => m == 0f);
            sb.Append($"renderer {b.Renderer.name}, mesh {b.Original.name}, {b.Original.vertexCount} verts, region {b.Count} (L {left}, R {right}, mask0 {halo}), blendshapes {b.Original.blendShapeCount} ({b.BlendShapeCountInRegion} touch region)");
            sb.Append("; attached meshes:").Append(_attachInfo);
            var chaRoot = b.Renderer.transform.root;
            var underMune = chaRoot.GetComponentsInChildren<Renderer>(true)
                .Where(r => { for (var x = r.transform; x != null; x = x.parent) if (x.name.StartsWith("cf_J_Mune")) return true; return false; })
                .Select(r => r.GetType().Name + ":" + Attachments.Path(r.transform, chaRoot));
            sb.Append("; renderers under Mune bones: ").Append(string.Join(", ", underMune.ToArray()));
            var allSkinned = chaRoot.GetComponentsInChildren<SkinnedMeshRenderer>(true).Select(r => r.name + "(" + (r.sharedMesh != null ? r.sharedMesh.vertexCount : 0) + ")");
            sb.Append("; all skinned: ").Append(string.Join(", ", allSkinned.ToArray()));
            sb.Append("; bones: ").Append(string.Join(",", b.Renderer.bones.Where(t => t != null && (t.name.Contains("Mune") || t.name.Contains("Hand"))).Select(t => t.name).ToArray()));
            var hands = b.Renderer.transform.root.GetComponentsInChildren<Transform>().Where(t => t.name.StartsWith("cf_J_Hand")).Select(t => t.name);
            sb.Append("; hand transforms: ").Append(string.Join(",", hands.ToArray()));

            b.Skin(_pos, _nrm);
            var baked = new Mesh();
            b.Renderer.BakeMesh(baked);
            var bv = baked.vertices;
            var tr = b.Renderer.transform;
            float errA = 0f, errB = 0f;
            for (int i = 0; i < b.Count; i++)
            {
                var local = bv[b.Region.Vertices[i]];
                errA = Mathf.Max(errA, (tr.TransformPoint(local) - _pos[i]).magnitude);
                errB = Mathf.Max(errB, (tr.position + tr.rotation * local - _pos[i]).magnitude);
            }
            Destroy(baked);
            var all = b.Renderer.transform.root.GetComponentsInChildren<Transform>();
            Transform? Find(string n) => all.FirstOrDefault(t => t.name == n);
            var head = Find("cf_J_Head"); var foot = Find("cf_J_Foot01_L"); var ml = Find("cf_J_Mune00_L"); var mr = Find("cf_J_Mune00_R");
            if (head != null && foot != null) sb.Append($"; head-foot {(head.position - foot.position).magnitude:F3} units");
            if (ml != null && mr != null) sb.Append($"; Mune00 L-R {(ml.position - mr.position).magnitude:F3} units");
            sb.Append($"; cpu-skin vs BakeMesh max error {errA * 1000f:F3} mm (TransformPoint) / {errB * 1000f:F3} mm (unscaled); renderer lossyScale {tr.lossyScale}");
            return sb.ToString();
        }

        /// <summary>Who is near the left nipple: region membership, mask, bone weights, normals, applied offset.</summary>
        private string NipInfo()
        {
            if (!Ensure(out var error)) return error;
            var b = _body!;
            var nip = _nips[0];
            if (nip == null) return "no nipple bone yet (run dent first)";
            var baked = new Mesh();
            b.Renderer.BakeMesh(baked);
            var bv = baked.vertices;
            var bn = baked.normals;
            Destroy(baked);
            var tr = b.Renderer.transform;
            var inRegion = new System.Collections.Generic.Dictionary<int, int>();
            for (int i = 0; i < b.Count; i++) inRegion[b.Region.Vertices[i]] = i;
            var weights = b.Original.boneWeights;
            var bones = b.Renderer.bones;
            var outward = (nip.position - bones.First(t => t != null && t.name.StartsWith("cf_J_Mune00") && t.name.EndsWith("_L")).position).normalized;
            var sb = new StringBuilder();
            int near = 0, notIn = 0;
            var lines = new System.Collections.Generic.List<string>();
            for (int v = 0; v < bv.Length; v++)
            {
                var wp = tr.TransformPoint(bv[v]);
                float d = (wp - nip.position).magnitude;
                if (d > 0.35f) continue;
                near++;
                bool reg = inRegion.TryGetValue(v, out int ri);
                if (!reg) notIn++;
                var w = weights[v];
                string Bn(int idx) => idx >= 0 && idx < bones.Length && bones[idx] != null ? bones[idx].name : "?";
                float ndot = Vector3.Dot(tr.TransformDirection(bn[v]), outward);
                if (lines.Count < 60 && (v % 3 == 0 || !reg))
                    lines.Add($"v{v} d{d:F3} reg{(reg ? 1 : 0)} mask{(reg ? b.Region.Mask[ri] : -1):F2} off{(reg ? _off[ri].magnitude : 0):F3} n.out{ndot:F2} w[{Bn(w.boneIndex0)}:{w.weight0:F2},{Bn(w.boneIndex1)}:{w.weight1:F2},{Bn(w.boneIndex2)}:{w.weight2:F2}]");
            }
            float maxL = 0, maxR = 0; int cntL = 0;
            for (int i = 0; i < b.Count; i++) { float m = _off[i].magnitude; if (b.Region.Side[i] == 0) { maxL = Mathf.Max(maxL, m); if (m > 0.01f) cntL++; } else maxR = Mathf.Max(maxR, m); }
            sb.Append($"rebuilds {_rebuilds}, frame {Time.frameCount}; L: {_sideInfo[0]}, max off {maxL:F3}, {cntL} verts > 0.01; R: {_sideInfo[1]}, max off {maxR:F3}; ");
            sb.Append($"near L nipple (0.35 units): {near} verts, {notIn} not in region; ").Append(string.Join(" | ", lines.ToArray()));
            return sb.ToString();
        }

        /// <summary>Every renderer in the scene whose bounds come within 0.5 units of the left nipple bone.</summary>
        private string NearNip()
        {
            if (!Ensure(out var error)) return error;
            var nip = _nips[0] ?? _body!.Renderer.bones.Where(t => t != null && t.name.StartsWith("cf_J_Mune_Nip") && t.name.EndsWith("_L")).OrderBy(t => t.name).LastOrDefault();
            if (nip == null) return "no nipple bone";
            var hits = new System.Collections.Generic.List<string>();
            foreach (var r in FindObjectsOfType<Renderer>())
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
                var bb = r.bounds;
                float d = (bb.ClosestPoint(nip.position) - nip.position).magnitude;
                if (d > 0.5f) continue;
                var path = new System.Collections.Generic.List<string>();
                for (var x = r.transform; x != null; x = x.parent) path.Add(x.name);
                path.Reverse();
                string mesh = r is SkinnedMeshRenderer sk ? (sk.sharedMesh != null ? sk.sharedMesh.name + "/" + sk.sharedMesh.vertexCount : "-")
                    : r.GetComponent<MeshFilter>() is MeshFilter mf && mf.sharedMesh != null ? mf.sharedMesh.name + "/" + mf.sharedMesh.vertexCount : "-";
                hits.Add($"{r.GetType().Name} {string.Join("/", path.ToArray())} mesh {mesh} boundsSize {bb.size.magnitude:F2} mats {string.Join(",", r.sharedMaterials.Where(m => m != null).Select(m => m.name + "(" + m.shader.name + ")").ToArray())}");
            }
            return $"nip {nip.name} at {nip.position}: " + string.Join(" || ", hits.ToArray());
        }

        /// <summary>Writes the posed (skinned, undented) body mesh as text: "v x y z" per vertex (world), "n x y z",
        /// "f a b c" per triangle, "r index mask side" per region vertex, "b name x y z" for bust bones.</summary>
        private string Export(string path)
        {
            if (!Ensure(out var error)) return error;
            var b = _body!;
            float keep = _depth;
            b.Restore();
            var baked = new Mesh();
            b.Renderer.BakeMesh(baked);
            var tr = b.Renderer.transform;
            var sb = new StringBuilder();
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            foreach (var v in baked.vertices) { var w = tr.TransformPoint(v); sb.Append("v ").Append(w.x.ToString("R", inv)).Append(' ').Append(w.y.ToString("R", inv)).Append(' ').Append(w.z.ToString("R", inv)).AppendLine(); }
            foreach (var v in baked.normals) { var w = tr.TransformDirection(v); sb.Append("n ").Append(w.x.ToString("R", inv)).Append(' ').Append(w.y.ToString("R", inv)).Append(' ').Append(w.z.ToString("R", inv)).AppendLine(); }
            for (int sm = 0; sm < b.Original.subMeshCount; sm++)
            {
                var t = b.Original.GetTriangles(sm);
                for (int i = 0; i + 2 < t.Length; i += 3) sb.Append("f ").Append(sm).Append(' ').Append(t[i]).Append(' ').Append(t[i + 1]).Append(' ').Append(t[i + 2]).AppendLine();
            }
            for (int i = 0; i < b.Count; i++) sb.Append("r ").Append(b.Region.Vertices[i]).Append(' ').Append(b.Region.Mask[i].ToString("R", inv)).Append(' ').Append(b.Region.Side[i]).AppendLine();
            foreach (var bone in b.Renderer.bones)
                if (bone != null && (bone.name.Contains("Mune") || bone.name.Contains("Spine"))) sb.Append("b ").Append(bone.name).Append(' ').Append(bone.position.x.ToString("R", inv)).Append(' ').Append(bone.position.y.ToString("R", inv)).Append(' ').Append(bone.position.z.ToString("R", inv)).AppendLine();
            Destroy(baked);
            System.IO.File.WriteAllText(path, sb.ToString());
            return $"wrote {path} ({b.Original.vertexCount} verts, {b.Original.subMeshCount} submeshes)";
        }

        private string Dent(float mm)
        {
            _depth = mm / 1000f;
            _sumMs = _maxMs = _sumSkin = _sumWrite = 0; _frames = -30;
            if (_depth <= 0f)
            {
                _body?.Restore();
                foreach (var a in _attached) a.Restore();
                return "restored";
            }
            return Ensure(out var error) ? "denting" : error;
        }

        private void LateUpdate()
        {
            if (_depth <= 0f || _body == null || !_body.IsCurrent) return;
            _sw.Reset(); _sw.Start();
            _swSkin.Reset(); _swSkin.Start();
            _body.Skin(_pos, _nrm);
            _swSkin.Stop();
            if (_nips[0] == null)
            {
                var bones = _body.Renderer.bones;
                for (int k = 0; k < 2; k++)
                {
                    string suffix = k == 0 ? "_L" : "_R";
                    _nips[k] = bones.Where(t => t != null && t.name.StartsWith("cf_J_Mune_Nip") && t.name.EndsWith(suffix)).OrderBy(t => t.name).LastOrDefault();
                }
            }
            if (_weld)
            {
                for (int i = 0; i < _body.Count; i++) _gNrm[i] = Vector3.zero;
                for (int i = 0; i < _body.Count; i++) _gNrm[_group[i]] += _nrm[i];
                for (int i = 0; i < _body.Count; i++) _nrm[i] = _gNrm[_group[i]].normalized;
            }
            for (int side = 0; side < 2; side++)
            {
                var nip = _nips[side];
                if (nip == null) continue;
                int best = -1; float bestD = float.MaxValue;
                for (int i = 0; i < _body.Count; i++)
                {
                    if (_body.Region.Side[i] != side) continue;
                    float d = (_pos[i] - nip.position).sqrMagnitude;
                    if (d < bestD) { bestD = d; best = i; }
                }
                if (best < 0) { _sideInfo[side] = "no vertex"; continue; }
                var center = _pos[best];
                _sideInfo[side] = $"nip {nip.name} center v{_body.Region.Vertices[best]} at {Mathf.Sqrt(bestD):F3} from bone";
                float sigma = _sigma;
                for (int i = 0; i < _body.Count; i++)
                {
                    if (_body.Region.Side[i] != side) continue;
                    float r2 = (_pos[i] - center).sqrMagnitude;
                    _off[i] = -_nrm[i] * (_depth * Mathf.Exp(-r2 / (2f * sigma * sigma)) * _body.Region.Mask[i]);
                }
                float mx = 0f;
                for (int i = 0; i < _body.Count; i++) if (_body.Region.Side[i] == side) mx = Mathf.Max(mx, _off[i].magnitude);
                _sideInfo[side] += $", LateUpdate max off {mx:F3}, frame {Time.frameCount}";
            }
            _swWrite.Reset(); _swWrite.Start();
            _body.Write(_off, null);
            foreach (var a in _attached) a.Follow(_pos, _off);
            _swWrite.Stop();
            _sw.Stop();
            double ms = _sw.Elapsed.TotalMilliseconds;
            if (_frames < 0) { _frames++; return; }
            if (_frames < 120)
            {
                _sumMs += ms; _sumSkin += _swSkin.Elapsed.TotalMilliseconds; _sumWrite += _swWrite.Elapsed.TotalMilliseconds;
                _frames++; if (ms > _maxMs) _maxMs = ms;
            }
        }

        private void OnDestroy()
        {
            _body?.Dispose();
            foreach (var a in _attached) a.Mesh.Dispose();
        }
    }
}
