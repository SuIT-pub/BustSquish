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
        private float _depth;
        private float _sigma = 0.25f;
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
            DevJob.Handlers["dent-timing"] = _ => spike._frames == 0 ? "no frames" :
                $"total mean {spike._sumMs / spike._frames:F3} ms (skin {spike._sumSkin / spike._frames:F3}, write {spike._sumWrite / spike._frames:F3}), max {spike._maxMs:F3} ms over {spike._frames} frames after warm-up; clone still on renderer: {spike._body != null && spike._body.IsCurrent}";
        }

        internal static ChaControl? FirstFemale() =>
            FindObjectsOfType<ChaControl>().FirstOrDefault(c => c.sex != 0 && c.cmpBody != null);

        private bool Ensure(out string error)
        {
            error = "";
            if (_body != null && _body.IsCurrent) return true;
            _body?.Dispose();
            _body = null;
            var cha = FirstFemale();
            if (cha == null) { error = "no female character"; return false; }
            var smr = cha.cmpBody.targetCustom.rendBody as SkinnedMeshRenderer;
            _body = BodyMesh.TryCreate(smr!, out error);
            if (_body == null) return false;
            _pos = new Vector3[_body.Count];
            _nrm = new Vector3[_body.Count];
            _off = new Vector3[_body.Count];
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

        private string Dent(float mm)
        {
            _depth = mm / 1000f;
            _sumMs = _maxMs = _sumSkin = _sumWrite = 0; _frames = -30;
            if (_depth <= 0f)
            {
                _body?.Restore();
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
                if (best < 0) continue;
                var center = _pos[best];
                float sigma = _sigma;
                for (int i = 0; i < _body.Count; i++)
                {
                    if (_body.Region.Side[i] != side) continue;
                    float r2 = (_pos[i] - center).sqrMagnitude;
                    _off[i] = -_nrm[i] * (_depth * Mathf.Exp(-r2 / (2f * sigma * sigma)) * _body.Region.Mask[i]);
                }
            }
            _swWrite.Reset(); _swWrite.Start();
            _body.Write(_off, null);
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

        private void OnDestroy() => _body?.Dispose();
    }
}
