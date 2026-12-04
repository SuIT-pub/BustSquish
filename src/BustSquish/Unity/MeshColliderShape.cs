using BustSquish.Core;
using UnityEngine;

namespace BustSquish.Unity
{
    /// <summary>A convex MeshCollider as a squish shape (non-convex ones report nothing for points inside them): each test asks PhysX for the minimum translation of a
    /// probe sphere of radius skin + <see cref="Reach"/> centred on the point. Moving the sphere by it leaves it touching
    /// the surface, so the point itself belongs at distance skin: target = p + dir · (dist − radius + skin). Points
    /// deeper than <see cref="Reach"/> are not found. The number of tests per frame is capped.</summary>
    internal sealed class MeshColliderShape : Shape
    {
        /// <summary>Deepest detected penetration (world units, 6 cm = the default max depth).</summary>
        public const float Reach = 0.6f;
        private static SphereCollider? _probe;
        private MeshCollider _collider = null!;
        private Box3 _bounds;
        private int _budget;
        private float _scale = 1f;

        public static SphereCollider Probe
        {
            get
            {
                if (_probe == null)
                {
                    var go = new GameObject("BustSquish penetration probe") { hideFlags = HideFlags.HideAndDontSave, layer = 2 };
                    go.transform.position = new Vector3(0f, -10000f, 0f); // ComputePenetration takes the pose as arguments
                    Object.DontDestroyOnLoad(go);
                    _probe = go.AddComponent<SphereCollider>();
                    _probe.isTrigger = true;
                }
                return _probe;
            }
        }

        public void Set(MeshCollider collider, int budget)
        {
            _collider = collider;
            var b = collider.bounds;
            _bounds = new Box3(b.min, b.max);
            _budget = budget;
            var ls = collider.transform.lossyScale;
            _scale = Mathf.Max(1e-6f, (Mathf.Abs(ls.x) + Mathf.Abs(ls.y) + Mathf.Abs(ls.z)) / 3f);
        }

        public override Box3 Bounds => _bounds;

        public override bool Push(Vector3 p, float skin, out Vector3 target)
        {
            target = p;
            if (_budget <= 0 || _collider == null) return false;
            _budget--;
            var probe = Probe;
            float radius = skin + Reach;
            var t = _collider.transform;
            var at = t.position;
            // ComputePenetration ignores the mesh collider's transform scale (measured in Studio): query in the
            // collider's unscaled space and scale the answer back (uniform scale; non-uniform is averaged).
            float sc = _scale;
            probe.radius = radius / sc;
            var q = at + (p - at) / sc;
            if (!Physics.ComputePenetration(probe, q, Quaternion.identity, _collider, at, t.rotation, out var dir, out float dist))
                return false;
            dist *= sc;
            float move = dist - radius + skin;
            if (move <= 0f) return false;
            target = p + dir * move;
            return true;
        }
    }
}
