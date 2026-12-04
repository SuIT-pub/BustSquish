using System.Collections.Generic;
using BustSquish.Core;
using UnityEngine;

namespace BustSquish.Unity
{
    /// <summary>What each shape of one gather stands for: SourceId = instance id of the Transform it moves with
    /// (a collider's own transform; the wrist for all capsules of a hand; the bone an arm capsule starts at).</summary>
    internal sealed class GripSources
    {
        private readonly Dictionary<int, Transform> _map = new Dictionary<int, Transform>();

        public void Clear() => _map.Clear();

        public Shape Tag(Shape shape, Transform movesWith)
        {
            int id = movesWith.GetInstanceID();
            _map[id] = movesWith;
            shape.SourceId = id;
            return shape;
        }

        public Transform? Get(int id) => _map.TryGetValue(id, out var t) && t != null ? t : null;
    }
}
