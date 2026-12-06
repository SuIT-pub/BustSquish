using BustSquish.Core;
using UnityEngine;

namespace BustSquish.Unity
{
    /// <summary>Puts each breast's give-way (<see cref="BreastMove"/>) on its root bone (cf_J_Mune00_L/R): a turn about
    /// the root and a slide, both kept in chest (cf_J_Spine03) space. Written every frame right after the breast
    /// physics (the physics sets the root itself every step, so before it the turn is lost); the physics chain hangs
    /// below the root and keeps swinging. The base is what the bone held before we wrote, unless someone wrote it
    /// since: a bone nobody resets does not add our turn up.</summary>
    internal sealed class BreastRoots
    {
        private readonly Transform?[] _bone = new Transform?[2], _tip = new Transform?[2];
        private Transform? _chest;
        private readonly Quaternion[] _base = new Quaternion[2], _written = new Quaternion[2];
        private readonly Vector3[] _basePos = new Vector3[2], _writtenPos = new Vector3[2];
        private readonly bool[] _has = new bool[2];

        public Transform? Bone(int side) => _bone[side];
        /// <summary>The root as it would be without our move (world): where it sits and which way it faces.</summary>
        public Vector3 RestPosition(int side)
        {
            var b = _bone[side];
            if (b == null) return Vector3.zero;
            return _has[side] && b.parent != null ? b.parent.TransformPoint(_basePos[side]) : b.position;
        }

        public Vector3 RestForward(int side)
        {
            var b = _bone[side];
            if (b == null) return Vector3.forward;
            return _has[side] && b.parent != null ? b.parent.rotation * _base[side] * Vector3.forward : b.forward;
        }

        /// <summary>The nipple bone: the breast's tip.</summary>
        public Transform? Tip(int side) => _tip[side];
        public Transform? Chest => _chest;

        public void Find(AIChara.ChaControl cha)
        {
            Restore();
            _bone[0] = _bone[1] = _tip[0] = _tip[1] = null; _chest = null;
            foreach (var t in cha.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == "cf_J_Mune00_L") _bone[0] = t;
                else if (t.name == "cf_J_Mune00_R") _bone[1] = t;
                else if (t.name == "cf_J_Spine03") _chest = t;
                else if (t.name == "cf_J_Mune_Nip02_s_L") _tip[0] = t;
                else if (t.name == "cf_J_Mune_Nip02_s_R") _tip[1] = t;
            }
        }

        /// <summary>Writes the moves (chest space): turn = rotation vector (axis × radians) about the root, slide = how far
        /// the root moves.</summary>
        public void Apply(BreastMove move)
        {
            if (_chest == null) return;
            for (int s = 0; s < 2; s++)
            {
                var b = _bone[s];
                if (b == null || b.parent == null) continue;
                var turn = move.Turn(s); var slide = move.Slide(s);
                var cur = b.localRotation; var curPos = b.localPosition;
                bool ours = _has[s] && cur == _written[s] && curPos == _writtenPos[s];
                if (turn == Vector3.zero && slide == Vector3.zero)
                {
                    if (ours) { b.localRotation = _base[s]; b.localPosition = _basePos[s]; }
                    _has[s] = false;
                    continue;
                }
                if (!ours) { _base[s] = cur; _basePos[s] = curPos; }
                float rad = turn.magnitude;
                var q = rad > 1e-7f ? Quaternion.AngleAxis(rad * Mathf.Rad2Deg, _chest.TransformDirection(turn / rad)) : Quaternion.identity;
                b.localRotation = Quaternion.Inverse(b.parent.rotation) * (q * (b.parent.rotation * _base[s]));
                b.localPosition = _basePos[s] + b.parent.InverseTransformVector(_chest.TransformVector(slide));
                _written[s] = b.localRotation; _writtenPos[s] = b.localPosition; _has[s] = true;
            }
        }

        /// <summary>Gives the bones back what they held, where still as we wrote.</summary>
        public void Restore()
        {
            for (int s = 0; s < 2; s++)
            {
                var b = _bone[s];
                if (_has[s] && b != null && b.localRotation == _written[s] && b.localPosition == _writtenPos[s]) { b.localRotation = _base[s]; b.localPosition = _basePos[s]; }
                _has[s] = false;
            }
        }
    }

    /// <summary>Runs <see cref="BreastRoots"/> of every character right after the breast physics and before the
    /// squish update (which skins the moved breast).</summary>
    [DefaultExecutionOrder(29000)]
    internal sealed class BreastRootsDriver : MonoBehaviour
    {
        private void LateUpdate()
        {
            foreach (var c in SquishController.All) if (c != null) c.DriveRoots();
        }
    }
}
