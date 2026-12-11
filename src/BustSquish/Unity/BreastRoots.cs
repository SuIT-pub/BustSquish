using System.Collections.Generic;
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

        /// <summary>Whether we hold either root moved now (give-way).</summary>
        public bool AnyMoved => _has[0] || _has[1];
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
        public void Apply(SteadyMove move)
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

        private readonly List<Transform> _back = new List<Transform>();
        private readonly List<int> _backSide = new List<int>();
        private readonly List<Transform>[] _twins = { new List<Transform>(), new List<Transform>() };

        /// <summary>Finds copies of the root bones that other rigs keep in step by their local transform (Bone
        /// Visualizer's clothing shadow rig: the body's bone name plus a suffix, e.g. cf_J_Mune00_L_cloth_top).</summary>
        public void FindTwins(AIChara.ChaControl cha)
        {
            _twins[0].Clear(); _twins[1].Clear();
            foreach (var t in cha.GetComponentsInChildren<Transform>(true))
            {
                if (t == _bone[0] || t == _bone[1]) continue;
                if (Twin(t.name, "cf_J_Mune00_L")) _twins[0].Add(t);
                else if (Twin(t.name, "cf_J_Mune00_R")) _twins[1].Add(t);
            }
        }

        private static bool Twin(string name, string root) =>
            name.Length > root.Length + 1 && name.StartsWith(root, System.StringComparison.Ordinal)
            && name[root.Length] == '_' && !char.IsDigit(name[root.Length + 1]);

        /// <summary>Runs <paramref name="what"/> with the root bones (and their twins, see <see cref="FindTwins"/>) as
        /// they were before our move, then puts our move back.</summary>
        public void Unmoved(System.Action what)
        {
            _back.Clear(); _backSide.Clear();
            for (int s = 0; s < 2; s++)
            {
                if (!_has[s]) continue;
                Reset(_bone[s], s);
                foreach (var t in _twins[s]) Reset(t, s);
            }
            try { what(); }
            finally
            {
                for (int i = 0; i < _back.Count; i++)
                {
                    int s = _backSide[i];
                    _back[i].localRotation = _written[s]; _back[i].localPosition = _writtenPos[s];
                }
            }
        }

        private void Reset(Transform? t, int s)
        {
            if (t == null || t.localRotation != _written[s] || t.localPosition != _writtenPos[s]) return;
            t.localRotation = _base[s]; t.localPosition = _basePos[s];
            _back.Add(t); _backSide.Add(s);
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
