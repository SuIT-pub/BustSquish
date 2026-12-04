using System.Collections.Generic;
using UnityEngine;

namespace BustSquish.Core
{
    /// <summary>Static friction between one breast and what touches it. Each touching source holds two anchors: the contact
    /// point in the source's space (it moves with the hand) and in the breast's space (it moves with the breast). The gap
    /// across the push direction drags the breast along, up to grip × push force; beyond that the breast anchor slips.</summary>
    public sealed class GripAnchors
    {
        private struct Anchor { public Vector3 Source, Breast; }
        private readonly Dictionary<int, Anchor> _anchors = new Dictionary<int, Anchor>();

        public IEnumerable<int> Sources => _anchors.Keys;
        public int Count => _anchors.Count;
        public bool Has(int source) => _anchors.ContainsKey(source);
        public Vector3 SourceLocal(int source) => _anchors[source].Source;
        public Vector3 BreastLocal(int source) => _anchors[source].Breast;

        public void Begin(int source, Vector3 sourceLocal, Vector3 breastLocal) =>
            _anchors[source] = new Anchor { Source = sourceLocal, Breast = breastLocal };

        public void SetBreastLocal(int source, Vector3 breastLocal)
        {
            var a = _anchors[source];
            a.Breast = breastLocal;
            _anchors[source] = a;
        }

        public void End(int source) => _anchors.Remove(source);
        public void Clear() => _anchors.Clear();

        /// <param name="pushDir">Direction the source pushes the breast (need not be normalized).</param>
        /// <param name="pushForce">Size of that source's push force: the friction limit is grip × this.</param>
        /// <param name="maxForce">Hard cap: however hard the press, the grip never carries the breast further than this force does.</param>
        /// <param name="slipBreastWorld">The breast anchor after slipping (unchanged while it sticks).</param>
        /// <returns>The force dragging the breast toward the source anchor.</returns>
        public Vector3 Force(int source, Vector3 anchorOnSourceWorld, Vector3 anchorOnBreastWorld, Vector3 pushDir,
            float pushForce, float grip, float stiffness, float maxForce, out Vector3 slipBreastWorld, out bool slipping)
        {
            slipBreastWorld = anchorOnBreastWorld;
            slipping = false;
            var drag = anchorOnSourceWorld - anchorOnBreastWorld;
            float pl = pushDir.magnitude;
            if (pl > 1e-9f) { var n = pushDir / pl; drag -= n * Vector3.Dot(drag, n); }
            float limit = Mathf.Min(grip * pushForce, maxForce);
            if (limit <= 0f || stiffness <= 0f) return Vector3.zero;
            var f = drag * stiffness;
            float m = f.magnitude;
            if (m <= limit) return f;
            slipping = true;
            // Keep the drag exactly at the limit: the breast anchor follows the source.
            float keep = limit / stiffness;
            var dir = drag / drag.magnitude;
            slipBreastWorld = anchorOnBreastWorld + dir * (drag.magnitude - keep);
            return dir * limit;
        }
    }
}
