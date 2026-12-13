using BustSquish.Core;
using UnityEngine;

namespace BustSquish.Unity
{
    /// <summary>The butt: both cheeks with the crease below them (picked before the thighs, whose bones reach into the cheeks). Dents, and gives way a
    /// little by each cheek's bone cf_J_Siri_L/R (see <see cref="ButtGive"/>): not moved by the game's physics, a child of
    /// the jiggling cf_J_SiriDam bones, so the cheek still jiggles.</summary>
    internal sealed class ButtArea : Area
    {
        public override bool GarmentBone(string bone)
        {
            var b = BaseBone(bone);
            return b.StartsWith("cf_J_Siri", System.StringComparison.Ordinal); // not the hips (Kosi02): they carry the front too
        }

        protected override bool Unmoved => _move[0] == Vector3.zero && _move[1] == Vector3.zero;

        public override AreaKind Kind => AreaKind.Butt;
        protected override string[] AnchorBones => new[] { "cf_J_Siri_L", "cf_J_Siri_R", "cf_J_Kosi02" };

        /// <summary>How far past the cheek's own skin the area reaches across it (world units: 20 mm).</summary>
        private const float Band = 0.2f;
        /// <summary>Farthest a cheek's bone moves (world units: 40 mm); the skin moves a fraction of it.</summary>
        private const float MaxMove = 0.4f;
        /// <summary>A new target closer than this to the old one is ignored (world units: 1 mm).</summary>
        private const float DeadBand = 0.1f;
        /// <summary>How fast the cheek follows a press and springs back, per second (firm).</summary>
        private const float Speed = 8f;

        private readonly Transform?[] _bone = new Transform?[2];
        private readonly Vector3[] _move = new Vector3[2], _target = new Vector3[2];
        private readonly Vector3[] _baseLocal = new Vector3[2], _lastSet = new Vector3[2];
        private readonly bool[] _applied = new bool[2];
        private float[] _follow = new float[0];
        private readonly float[] _skinFollow = new float[2];
        private byte[] _side = new byte[0];

        protected override RegionResult? Select(BodyMesh body) => body.SelectArea(
            n => n.StartsWith("cf_J_Siri_s_", System.StringComparison.Ordinal),
            n => n.StartsWith("cf_J_Kokan", System.StringComparison.Ordinal) || n.StartsWith("cf_J_Ana", System.StringComparison.Ordinal)
                || n.StartsWith("cf_J_LegKnee", System.StringComparison.Ordinal) || n.StartsWith("cf_J_LegLow", System.StringComparison.Ordinal),
            Band, null, 0.03f, 0.12f);

        protected override void OnBuilt(BodyMesh body)
        {
            // A move still held from the last build (the body mesh was swapped): back to where it was first.
            for (int s = 0; s < 2; s++)
                if (_applied[s] && _bone[s] != null && _bone[s]!.localPosition == _lastSet[s]) _bone[s]!.localPosition = _baseLocal[s];
            _bone[0] = Anchor("cf_J_Siri_L");
            _bone[1] = Anchor("cf_J_Siri_R");
            // The give-way reads the coarse net: it solves every press (the fine one only under hands).
            var cr = Skin!.CoarseRegion;
            var bust = new float[cr.Length]; var side = new byte[cr.Length];
            for (int k = 0; k < cr.Length; k++) { bust[k] = Region.BustWeight[cr[k]]; side[k] = Region.Side[cr[k]]; }
            _follow = BreastPush.GroupValues(Skin.Coarse, bust);
            _side = BreastPush.GroupSides(Skin.Coarse, side);
            _move[0] = _move[1] = _target[0] = _target[1] = Vector3.zero;
            _applied[0] = _applied[1] = false;
        }

        protected override bool Moved => _move[0] != Vector3.zero || _move[1] != Vector3.zero;

        protected override bool MoveSettled =>
            _move[0] == _target[0] && _move[1] == _target[1];

        protected override void AfterSolve(BodyMesh body, bool contact, SquishParams p, float dt)
        {
            if (contact && GiveWay > 0f)
            {
                var raw = Skin!.CoarseNet.RawPush;
                ButtGive.Deepest(raw, _side, out var dl, out var dr);
                ButtGive.ContactFollow(raw, Skin.Coarse.Area, _side, _follow, out float fl, out float fr);
                if (fl > 0f) _skinFollow[0] = fl;
                if (fr > 0f) _skinFollow[1] = fr;
                _target[0] = ButtGive.Hold(_target[0], ButtGive.Target(ButtGive.Unmoved(dl, _move[0], fl), fl, GiveWay, MaxMove), DeadBand);
                _target[1] = ButtGive.Hold(_target[1], ButtGive.Target(ButtGive.Unmoved(dr, _move[1], fr), fr, GiveWay, MaxMove), DeadBand);
#if DEVTOOLS
                _dev = $"depth {dl.magnitude * 100f:F1}/{dr.magnitude * 100f:F1} mm follow {fl:F2}/{fr:F2} target {_target[0].magnitude * 100f:F1}/{_target[1].magnitude * 100f:F1} mm give {GiveWay:F2}";
#endif
            }
            else _target[0] = _target[1] = Vector3.zero;
            float d = Mathf.Clamp(dt, 0f, 0.1f);
            for (int s = 0; s < 2; s++)
            {
                _move[s] = ButtGive.Ease(_move[s], _target[s], d, Speed);
                if ((_move[s] - _target[s]).sqrMagnitude < 1e-4f) _move[s] = _target[s]; // within 1 mm: there (rests; the skin moves a third of that)
                Apply(s);
            }
        }

        /// <summary>How far cheek <paramref name="s"/>'s pressed skin has moved with the give-way (world): the bone's move
        /// times how much that skin follows it. Another body meets the cheek there.</summary>
        public Vector3 SkinShift(int s) => Built && _applied[s] ? _move[s] * _skinFollow[s] : Vector3.zero;

        /// <summary>Every frame, before anything skins: the cheek bones keep the current move over whatever the game
        /// wrote into them this frame (see <see cref="Apply"/>).</summary>
        public void HoldMove()
        {
            if (!Built) return;
            for (int s = 0; s < 2; s++) if (_applied[s]) Apply(s);
        }

        /// <summary>Puts cheek <paramref name="s"/>'s bone at its own pose plus our move. What someone else wrote into the
        /// bone since our last write becomes its own pose.</summary>
        private void Apply(int s)
        {
            var b = _bone[s];
            if (b == null) return;
            if (!_applied[s]) { if (_move[s] == Vector3.zero) return; _baseLocal[s] = b.localPosition; }
            else if (b.localPosition != _lastSet[s]) _baseLocal[s] = b.localPosition; // someone else wrote it: their pose now
            if (_move[s] == Vector3.zero) { b.localPosition = _baseLocal[s]; _applied[s] = false; return; }
            var set = _baseLocal[s] + (b.parent != null ? b.parent.InverseTransformVector(_move[s]) : _move[s]);
            b.localPosition = set;
            _lastSet[s] = set;
            _applied[s] = true;
        }

        protected override void OnRelease()
        {
            for (int s = 0; s < 2; s++)
            {
                if (_applied[s] && _bone[s] != null && _bone[s]!.localPosition == _lastSet[s]) _bone[s]!.localPosition = _baseLocal[s];
                _applied[s] = false;
                _move[s] = _target[s] = Vector3.zero;
            }
        }

        /// <summary>Dev: each cheek's bone move now (mm).</summary>
        public string MoveMm => $"{_move[0].magnitude * 100f:F1}/{_move[1].magnitude * 100f:F1} ({_dev})";
        private string _dev = "";
    }
}
