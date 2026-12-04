using System.Collections.Generic;
using System.Linq;
using AIChara;
using BustSquish.Core;
using UnityEngine;

namespace BustSquish.Unity
{
    /// <summary>Skinned meshes of a character, other than the body, that are weighted to the bust bones (nipples,
    /// areolas). They receive the body's offsets through <see cref="NearestMap"/> so they stay on the skin.
    /// Clothing and accessories are left out in v1.</summary>
    internal static class Attachments
    {
        public static List<SkinnedMeshRenderer> Find(ChaControl cha, SkinnedMeshRenderer body)
        {
            var excluded = new List<Transform>();
            void Exclude(GameObject? go) { if (go != null) excluded.Add(go.transform); }
            foreach (var go in cha.objClothes ?? new GameObject[0]) Exclude(go);
            foreach (var go in cha.objAccessory ?? new GameObject[0]) Exclude(go);
            foreach (var go in cha.objExtraAccessory ?? new GameObject[0]) Exclude(go);
            foreach (var go in cha.objHair ?? new GameObject[0]) Exclude(go);
            Exclude(cha.objSimpleBody);

            var root = cha.objRoot != null ? cha.objRoot.transform : cha.transform;
            return root.GetComponentsInChildren<SkinnedMeshRenderer>(true)
                .Where(r => r != body && r.sharedMesh != null
                            && !excluded.Any(x => r.transform.IsChildOf(x))
                            && r.bones.Any(b => b != null && BodyMesh.IsBustBone(b.name)))
                .ToList();
        }

        public static string Path(Transform t, Transform root)
        {
            var parts = new List<string>();
            for (var x = t; x != null && x != root; x = x.parent) parts.Add(x.name);
            parts.Reverse();
            return string.Join("/", parts.ToArray());
        }
    }

    /// <summary>A <see cref="BodyMesh"/> that follows the body's offsets through a nearest-vertex map.</summary>
    internal sealed class AttachedMesh
    {
        public readonly BodyMesh Mesh;
        private readonly Vector3[] _pos, _nrm, _off;
        private int[]? _map;

        public AttachedMesh(BodyMesh mesh)
        {
            Mesh = mesh;
            _pos = new Vector3[mesh.Count];
            _nrm = new Vector3[mesh.Count];
            _off = new Vector3[mesh.Count];
        }

        /// <param name="bodyRestPos">The body region's skinned positions this frame without offsets.</param>
        public void Follow(Vector3[] bodyRestPos, Vector3[] bodyOffsets)
        {
            Mesh.Skin(_pos, _nrm);
            if (_map == null)
            {
                _map = new int[Mesh.Count];
                NearestMap.Build(_pos, bodyRestPos, _map);
            }
            NearestMap.Apply(_map, bodyOffsets, _off);
            Mesh.Write(_off, null);
        }

        public void Restore() => Mesh.Restore();
    }
}
