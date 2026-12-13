using System;
using System.Collections.Generic;
using BustSquish.Core;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BustSquish.Unity
{
    /// <summary>A character's body mesh with its breast region: skins the region on the CPU and writes world-space
    /// offsets back in bind-pose space; the renderer keeps GPU skinning. Writes in place when the mesh already belongs to
    /// this character alone (HS2 gives every character its own copy), so the renderer's mesh is never swapped and other
    /// plugins watching it are not disturbed; otherwise writes into a private clone.</summary>
    internal sealed class BodyMesh : IDisposable
    {
        public readonly SkinnedMeshRenderer Renderer;
        public readonly Mesh Original;
        /// <summary>The mesh we write into: <see cref="Original"/> itself (in place) or our clone.</summary>
        public readonly Mesh Target;
        public readonly bool InPlace;
        /// <summary>Section 0's region (the breasts, or a garment part's vertices).</summary>
        public RegionResult Region => _sec[0].Region;
        public int Count => _sec[0].Region.Vertices.Length;
        public readonly Vector3[] RestVertices;
        public readonly int[] Triangles;
        /// <summary>The split this mesh comes from (parents of the added vertices, original triangles); null: not split.</summary>
        public Core.SplitRecord? Split;

        private Vector3[] _restNormals;
        private readonly Vector3[] _workVertices;
        private Vector3[] _workNormals;
        private readonly Transform[] _bones;
        private readonly Matrix4x4[] _bindposes;
        private readonly float[] _boneMats;   // 12 per bone (3 rows of 4)
        private readonly int[] _meshBoneIdx;  // 4 per mesh vertex
        private readonly float[] _meshBoneW;
        private bool _dirty;

        /// <summary>One area's part of the mesh: its region, skinned and written on its own. Every area of a character
        /// shares the one mesh (one clone) through its section.</summary>
        private sealed class Section
        {
            public RegionResult Region = new RegionResult();
            public int[] UsedBones = new int[0];
            public int[] VBone = new int[0];     // 4 per region vertex
            public float[] VWeight = new float[0];
            public float[] Blended = new float[0]; // 12 per region vertex
            public BlendShape[] Shapes = new BlendShape[0];
            public Vector3[] ShapedPos = new Vector3[0], ShapedNrm = new Vector3[0], ShapeNrmDelta = new Vector3[0];
            public float[] PoseSig = new float[0];
            public bool ShapesActive, Dirty;
            /// <summary>Region indices this section writes: its core, plus halo vertices no section's core owns, each
            /// written by one section (their normals smooth the dent's edge; see <see cref="HaloOwners"/>).</summary>
            public int[] Writable = new int[0];
        }
        private readonly List<Section> _sec = new List<Section>();
        /// <summary>Every section's region vertices, each once.</summary>
        private int[] _all = new int[0];
        public int SectionCount => _sec.Count;
        public RegionResult SectionRegion(int s) => _sec[s].Region;

        private sealed class BlendShape
        {
            public int Index;
            public float[] FrameWeights = new float[0];
            public Vector3[][] DPos = new Vector3[0][]; // per frame, per region vertex
            public Vector3[][] DNrm = new Vector3[0][];
        }

        public const string CloneSuffix = " (BustSquish)";

        public bool IsDirty => _dirty;

        /// <summary>How far the squish region reaches past the breast tissue across the skin (world units: 60 mm).</summary>
        public const float RegionBand = 0.6f;

        /// <summary>World units per mesh (bind pose) unit: the two breast roots' distance now against at bind time.</summary>
        private float WorldPerMeshUnit()
        {
            int l = -1, r = -1;
            for (int b = 0; b < _bones.Length; b++)
            {
                if (_bones[b] == null) continue;
                if (_bones[b].name == "cf_J_Mune00_L") l = b;
                else if (_bones[b].name == "cf_J_Mune00_R") r = b;
            }
            if (l < 0 || r < 0) return 1f;
            var bl = _bindposes[l].inverse.MultiplyPoint3x4(Vector3.zero);
            var br = _bindposes[r].inverse.MultiplyPoint3x4(Vector3.zero);
            float bind = (bl - br).magnitude, world = (_bones[l].position - _bones[r].position).magnitude;
            return bind > 1e-6f && world > 1e-6f ? world / bind : 1f;
        }

        public static bool IsBustBone(string name) => name.StartsWith("cf_J_Mune", StringComparison.Ordinal);
        public static bool IsLeftBone(string name) => name.EndsWith("_L", StringComparison.Ordinal);

        public static BodyMesh? TryCreate(SkinnedMeshRenderer smr, out string error)
        {
            error = "";
            try
            {
                if (smr == null || smr.sharedMesh == null) { error = "no body mesh"; return null; }
                if (!smr.sharedMesh.isReadable) { error = "body mesh is not readable"; return null; }
                var body = new BodyMesh(smr, null);
                if (body.Count == 0) { body.Dispose(); error = "no vertices weighted to cf_J_Mune* bones"; return null; }
                return body;
            }
            catch (Exception e)
            {
                error = e.GetType().Name + ": " + e.Message;
                return null;
            }
        }

        /// <summary>Another mesh skinned to the same skeleton (a garment): its "region" is every vertex with weight on a bone
        /// whose name passes <paramref name="partBones"/>; mask 1, no side or bust weight. Skins and writes like the body.</summary>
        public static BodyMesh? TryCreatePart(SkinnedMeshRenderer smr, Func<string, bool> partBones, out string error, float minWeight = 0f)
        {
            error = "";
            try
            {
                if (smr == null || smr.sharedMesh == null) { error = "no mesh"; return null; }
                if (!smr.sharedMesh.isReadable) { error = "mesh is not readable"; return null; }
                var part = new BodyMesh(smr, partBones, minWeight);
                if (part.Count == 0) { part.Dispose(); error = "no vertices on the chest bones"; return null; }
                return part;
            }
            catch (Exception e)
            {
                error = e.GetType().Name + ": " + e.Message;
                return null;
            }
        }

        private BodyMesh(SkinnedMeshRenderer smr, Func<string, bool>? partBones, float minWeight = 0f)
        {
            Renderer = smr;
            Original = smr.sharedMesh;
            _bones = smr.bones;
            _bindposes = Original.bindposes;

            int n = Original.vertexCount;
            RestVertices = Original.vertices;
            _restNormals = Original.normals;
            Triangles = Original.triangles;
            var weights = Original.boneWeights;

            var boneIdx = new int[n * 4];
            var boneW = new float[n * 4];
            for (int v = 0; v < n; v++)
            {
                var bw = weights[v];
                boneIdx[v * 4] = bw.boneIndex0; boneW[v * 4] = bw.weight0;
                boneIdx[v * 4 + 1] = bw.boneIndex1; boneW[v * 4 + 1] = bw.weight1;
                boneIdx[v * 4 + 2] = bw.boneIndex2; boneW[v * 4 + 2] = bw.weight2;
                boneIdx[v * 4 + 3] = bw.boneIndex3; boneW[v * 4 + 3] = bw.weight3;
            }
            var isBust = new bool[_bones.Length];
            var isLeft = new bool[_bones.Length];
            for (int b = 0; b < _bones.Length; b++)
            {
                string name = _bones[b] != null ? _bones[b].name : "";
                isBust[b] = IsBustBone(name);
                isLeft[b] = IsLeftBone(name);
            }
            RegionResult region;
            if (partBones == null) region = RegionSelect.Select(n, boneIdx, boneW, isBust, isLeft, Triangles, RestVertices, RegionBand / WorldPerMeshUnit());
            else region = PartRegionOf(_bones, boneIdx, boneW, n, partBones, minWeight);

            _meshBoneIdx = boneIdx;
            _meshBoneW = boneW;
            _boneMats = new float[_bones.Length * 12];
            AddSection(region);

            _workVertices = (Vector3[])RestVertices.Clone();
            _workNormals = (Vector3[])_restNormals.Clone();

            InPlace = Original.GetInstanceID() < 0 && !SharedWithOthers(smr, Original); // < 0: made at runtime, not an asset
            if (InPlace) Target = Original;
            else
            {
                Target = Object.Instantiate(Original);
                Target.name = Original.name.EndsWith(CloneSuffix, StringComparison.Ordinal) ? Original.name : Original.name + CloneSuffix;
                smr.sharedMesh = Target;
            }
            Target.MarkDynamic();
        }

        /// <summary>Selects another area on this mesh (see <see cref="RegionSelect.SelectArea"/>): seeded by the bones
        /// <paramref name="seed"/> passes, ended by those <paramref name="stop"/> passes, never on vertices an existing
        /// section owns; the band in world units (60 mm = 0.6).</summary>
        public RegionResult SelectArea(Func<string, bool> seed, Func<string, bool> stop, float bandWorld, bool[]? alsoClaimed = null,
            float minWeight = RegionSelect.MinBustWeight, float fullWeight = RegionSelect.FullBustWeight)
        {
            int nb = _bones.Length;
            var isSeed = new bool[nb]; var isLeft = new bool[nb]; var isStop = new bool[nb];
            for (int b = 0; b < nb; b++)
            {
                string name = _bones[b] != null ? _bones[b].name : "";
                isSeed[b] = name.Length > 0 && seed(name);
                isStop[b] = name.Length > 0 && stop(name);
                isLeft[b] = IsLeftBone(name);
            }
            var claimed = alsoClaimed != null ? (bool[])alsoClaimed.Clone() : new bool[RestVertices.Length];
            foreach (var o in _sec) for (int i = 0; i < o.Region.CoreCount; i++) claimed[o.Region.Vertices[i]] = true;
            return RegionSelect.SelectArea(RestVertices.Length, _meshBoneIdx, _meshBoneW, isSeed, isLeft, isStop, Triangles, RestVertices,
                bandWorld / WorldPerMeshUnit(), claimed, minWeight, fullWeight);
        }

        /// <summary>A part's region: every vertex with weight on a bone whose name passes <paramref name="partBones"/>; mask 1.</summary>
        private static RegionResult PartRegionOf(Transform[] bones, int[] boneIdx, float[] boneW, int n, Func<string, bool> partBones, float minWeight = 0f)
        {
            var counts = new bool[bones.Length];
            var skirt = new bool[bones.Length];
            for (int b = 0; b < bones.Length; b++)
            {
                counts[b] = bones[b] != null && partBones(bones[b].name);
                skirt[b] = bones[b] != null && bones[b].name.StartsWith("cf_J_sk_", StringComparison.Ordinal);
            }
            var picked = new List<int>();
            for (int v = 0; v < n; v++) if (PartPick.Picks(boneIdx, boneW, v, counts, skirt, minWeight)) picked.Add(v);
            int pc = picked.Count;
            var mask = new float[pc];
            for (int i = 0; i < pc; i++) mask[i] = 1f;
            return new RegionResult { Vertices = picked.ToArray(), Mask = mask, Side = new byte[pc], BustWeight = new float[pc], CoreCount = pc };
        }

        /// <summary>Another area's part of this garment (see <see cref="TryCreatePart"/>), for <see cref="AddSection"/>:
        /// without the vertices an earlier section has (each garment vertex follows one area, no two write it).</summary>
        public RegionResult PartRegion(Func<string, bool> partBones, float minWeight = 0f)
        {
            var r = PartRegionOf(_bones, _meshBoneIdx, _meshBoneW, RestVertices.Length, partBones, minWeight);
            var taken = new HashSet<int>();
            foreach (var sc in _sec) for (int i = 0; i < sc.Region.CoreCount; i++) taken.Add(sc.Region.Vertices[i]);
            var keep = new List<int>();
            foreach (int v in r.Vertices) if (!taken.Contains(v)) keep.Add(v);
            int pc = keep.Count;
            var mask = new float[pc];
            for (int i = 0; i < pc; i++) mask[i] = 1f;
            return new RegionResult { Vertices = keep.ToArray(), Mask = mask, Side = new byte[pc], BustWeight = new float[pc], CoreCount = pc };
        }

        /// <summary>Adds another area's region (selected on this mesh's vertices) as a section of its own.</summary>
        /// <returns>The section's number.</returns>
        public int AddSection(RegionResult region)
        {
            var sc = new Section { Region = region };
            int c = region.Vertices.Length;
            sc.VBone = new int[c * 4];
            sc.VWeight = new float[c * 4];
            var used = new HashSet<int>();
            for (int i = 0; i < c; i++)
            {
                int v = region.Vertices[i];
                for (int k = 0; k < 4; k++)
                {
                    sc.VBone[i * 4 + k] = _meshBoneIdx[v * 4 + k];
                    sc.VWeight[i * 4 + k] = _meshBoneW[v * 4 + k];
                    if (_meshBoneW[v * 4 + k] > 0f) used.Add(_meshBoneIdx[v * 4 + k]);
                }
            }
            sc.UsedBones = new int[used.Count];
            used.CopyTo(sc.UsedBones);
            sc.Blended = new float[c * 12];
            sc.ShapedPos = new Vector3[c];
            sc.ShapedNrm = new Vector3[c];
            sc.ShapeNrmDelta = new Vector3[c];
            sc.Shapes = ReadBlendShapes(Original, region.Vertices);
            _sec.Add(sc);
            var all = new HashSet<int>(_all);
            foreach (int v in region.Vertices) all.Add(v);
            _all = new int[all.Count];
            all.CopyTo(_all);
            System.Array.Sort(_all);
            var writable = HaloOwners.Writable(_sec.ConvertAll(o => o.Region.Vertices), _sec.ConvertAll(o => o.Region.CoreCount));
            for (int i = 0; i < _sec.Count; i++) _sec[i].Writable = writable[i];
            return _sec.Count - 1;
        }

        internal static bool SharedWithOthers(SkinnedMeshRenderer smr, Mesh mesh)
        {
            foreach (var r in Object.FindObjectsOfType<SkinnedMeshRenderer>())
                if (r != smr && r.sharedMesh == mesh) return true;
            return false;
        }

        /// <summary>Someone copied our mesh while dented: put the region of the copy back to rest where it is still as we wrote it.</summary>
        /// <returns>Vertices and normals put back.</returns>
        /// <summary>Last <see cref="StripDentFrom"/>: region vertices of the copy that were neither rest nor as last written (a
        /// mesh of someone else's, or a dent of ours not stripped), and the largest of those from rest.</summary>
        public int LastStripLeft; public float LastStripLargest;
        public int StripDentFrom(Mesh copy)
        {
            if (copy == null || copy == Target || copy.vertexCount != RestVertices.Length) return 0;
            var v = copy.vertices;
            // Dev: region vertices of the copy that are neither our rest nor what we last wrote (someone else's, or a
            // dent of ours from an earlier write).
            LastStripLeft = 0; LastStripLargest = 0f;
            foreach (int r in _all)
            {
                if (v[r] == _workVertices[r] || v[r] == RestVertices[r]) continue;
                LastStripLeft++;
                LastStripLargest = Mathf.Max(LastStripLargest, (v[r] - RestVertices[r]).magnitude);
            }
            int a = DentStrip.Strip(v, _workVertices, RestVertices, _all);
            if (a > 0) copy.vertices = v;
            var n = copy.normals;
            int b = DentStrip.Strip(n, _workNormals, _restNormals, _all);
            if (b > 0) copy.normals = n;
            return a + b;
        }

        private static BlendShape[] ReadBlendShapes(Mesh mesh, int[] region)
        {
            var list = new List<BlendShape>();
            int n = mesh.vertexCount;
            var dv = new Vector3[n];
            var dn = new Vector3[n];
            var dt = new Vector3[n];
            for (int s = 0; s < mesh.blendShapeCount; s++)
            {
                int frames = mesh.GetBlendShapeFrameCount(s);
                var shape = new BlendShape { Index = s, FrameWeights = new float[frames], DPos = new Vector3[frames][], DNrm = new Vector3[frames][] };
                bool touches = false;
                for (int f = 0; f < frames; f++)
                {
                    shape.FrameWeights[f] = mesh.GetBlendShapeFrameWeight(s, f);
                    mesh.GetBlendShapeFrameVertices(s, f, dv, dn, dt);
                    var p = new Vector3[region.Length];
                    var q = new Vector3[region.Length];
                    for (int i = 0; i < region.Length; i++)
                    {
                        p[i] = dv[region[i]];
                        q[i] = dn[region[i]];
                        if (p[i].sqrMagnitude > 1e-14f) touches = true;
                    }
                    shape.DPos[f] = p;
                    shape.DNrm[f] = q;
                }
                if (touches) list.Add(shape);
            }
            return list.ToArray();
        }

        public int BlendShapeCountInRegion => _sec[0].Shapes.Length;

#if DEVTOOLS
        /// <summary>Diagnosis: the bone whose position moved most since the last <see cref="PoseChanged"/> call, and how far (world units).</summary>
        public string? WhyBone; public float WhyDelta;
#endif

        /// <summary>True if a bone that moves the region or a region blendshape weight changed since the last call
        /// (beyond <paramref name="tol"/>). The first call returns true.</summary>
        public bool PoseChanged(float tol) => PoseChanged(0, tol);

        public bool PoseChanged(int section, float tol)
        {
            var sc = _sec[section];
            int n = sc.UsedBones.Length * 12 + sc.Shapes.Length;
            bool changed = false;
            if (sc.PoseSig.Length != n) { sc.PoseSig = new float[n]; changed = true; }
            var _poseSig = sc.PoseSig;
            int o = 0;
#if DEVTOOLS
            WhyBone = null; WhyDelta = 0f;
#endif
            foreach (int b in sc.UsedBones)
            {
                var m = _bones[b].localToWorldMatrix;
#if DEVTOOLS
                float d = Mathf.Max(Mathf.Abs(_poseSig.Length > o + 11 ? _poseSig[o + 3] - m.m03 : 0f), Mathf.Abs(_poseSig.Length > o + 11 ? _poseSig[o + 7] - m.m13 : 0f), Mathf.Abs(_poseSig.Length > o + 11 ? _poseSig[o + 11] - m.m23 : 0f));
                if (d > WhyDelta) { WhyDelta = d; WhyBone = _bones[b].name; }
#endif
                changed |= Upd(ref _poseSig[o++], m.m00, tol); changed |= Upd(ref _poseSig[o++], m.m01, tol); changed |= Upd(ref _poseSig[o++], m.m02, tol); changed |= Upd(ref _poseSig[o++], m.m03, tol);
                changed |= Upd(ref _poseSig[o++], m.m10, tol); changed |= Upd(ref _poseSig[o++], m.m11, tol); changed |= Upd(ref _poseSig[o++], m.m12, tol); changed |= Upd(ref _poseSig[o++], m.m13, tol);
                changed |= Upd(ref _poseSig[o++], m.m20, tol); changed |= Upd(ref _poseSig[o++], m.m21, tol); changed |= Upd(ref _poseSig[o++], m.m22, tol); changed |= Upd(ref _poseSig[o++], m.m23, tol);
            }
            foreach (var sh in sc.Shapes) changed |= Upd(ref _poseSig[o++], Renderer.GetBlendShapeWeight(sh.Index), tol);
            return changed;
        }

        private static bool Upd(ref float slot, float v, float tol)
        {
            if (Mathf.Abs(slot - v) <= tol) return false;
            slot = v;
            return true;
        }

        public bool IsCurrent => Renderer != null && Target != null && Renderer.sharedMesh == Target;

#if DEVTOOLS
        /// <summary>Dev: what of the mesh changed since we took it: bindposes (largest element change), blendshape frame data
        /// (largest delta change), vertices outside our region (largest move), bone weights.</summary>
        public string WhatChanged()
        {
            if (Target == null) return "no target";
            Flush();
            var bp = Target.bindposes; float bpd = 0f;
            if (bp.Length != _bindposes.Length) return $"bindposes count {bp.Length} vs {_bindposes.Length}";
            for (int b = 0; b < bp.Length; b++) for (int k = 0; k < 16; k++) bpd = Mathf.Max(bpd, Mathf.Abs(bp[b][k] - _bindposes[b][k]));
            var v = Target.vertices; float vd = 0f; var inRegion = new System.Collections.Generic.HashSet<int>(_all);
            for (int i = 0; i < v.Length && i < RestVertices.Length; i++) if (!inRegion.Contains(i)) vd = Mathf.Max(vd, (v[i] - RestVertices[i]).magnitude);
            float rd = 0f; foreach (int r in _all) rd = Mathf.Max(rd, (v[r] - _workVertices[r]).magnitude);
            return $"bindposes max change {bpd:G4}, outside-region vertices max move {vd:G4}, region vs last written {rd:G4}, shapes {Target.blendShapeCount}";
        }
#endif


        /// <summary>Current world positions and normals of the region, as the renderer draws them (pose, jiggle,
        /// bone scaling, blendshapes). Keeps each vertex's blended skin matrix for <see cref="Write"/>.</summary>
        /// <summary>From now on computes with the bone each of the renderer's bones stands for (<paramref name="original"/>),
        /// where there is one. Garments hang on copies of the body's bones (PushUpAI's *_cloth_top), brought along after
        /// our update: computed with the copies, a garment lags the body it is fitted against while the character moves
        /// (animations, swinging breasts: 15-30 mm), and right after a load or a reset the copies are not brought along
        /// yet at all (up to 1.3 m). At rest copies and originals agree exactly. The game still draws with the copies.</summary>
        /// <returns>Bones replaced.</returns>
        public int UseOriginals(System.Func<Transform, Transform?> original)
        {
            int n = 0;
            for (int b = 0; b < _bones.Length; b++)
            {
                if (_bones[b] == null) continue;
                var o = original(_bones[b]);
                if (o != null && o != _bones[b]) { _bones[b] = o; n++; }
            }
            return n;
        }

        /// <summary>Mean distance (world) between a section as computed here and as the renderer draws it now.</summary>
        public float DrawnMean(int section)
        {
            var reg = _sec[section].Region.Vertices;
            if (reg.Length == 0) return 0f;
            var pos = new Vector3[reg.Length]; var nrm = new Vector3[reg.Length];
            Skin(section, pos, nrm);
            var baked = new Mesh();
            try
            {
                Renderer.BakeMesh(baked);
                var bv = baked.vertices;
                // BakeMesh may or may not hold the renderer's scale already: take the closer of both readings.
                var tr = Renderer.transform;
                var full = tr.localToWorldMatrix;
                var unscaled = Matrix4x4.TRS(tr.position, tr.rotation, Vector3.one);
                double a = 0, b = 0;
                for (int i = 0; i < reg.Length; i++)
                {
                    var v = bv[reg[i]];
                    a += (pos[i] - full.MultiplyPoint3x4(v)).magnitude;
                    b += (pos[i] - unscaled.MultiplyPoint3x4(v)).magnitude;
                }
                return (float)(System.Math.Min(a, b) / reg.Length);
            }
            finally { UnityEngine.Object.Destroy(baked); }
        }

        public void Skin(Vector3[] worldPos, Vector3[] worldNrm) => Skin(0, worldPos, worldNrm);

        public void Skin(int section, Vector3[] worldPos, Vector3[] worldNrm)
        {
            var sc = _sec[section];
            var bm = _boneMats;
            foreach (int b in sc.UsedBones)
            {
                var t = _bones[b];
                int o = b * 12;
                if (t == null) { System.Array.Clear(bm, o, 12); continue; }
                var m = t.localToWorldMatrix * _bindposes[b];
                bm[o] = m.m00; bm[o + 1] = m.m01; bm[o + 2] = m.m02; bm[o + 3] = m.m03;
                bm[o + 4] = m.m10; bm[o + 5] = m.m11; bm[o + 6] = m.m12; bm[o + 7] = m.m13;
                bm[o + 8] = m.m20; bm[o + 9] = m.m21; bm[o + 10] = m.m22; bm[o + 11] = m.m23;
            }

            int c = sc.Region.Vertices.Length;
            var verts = sc.Region.Vertices;
            var _shapedPos = sc.ShapedPos; var _shapedNrm = sc.ShapedNrm; var _shapeNrmDelta = sc.ShapeNrmDelta;
            bool shaped = false;
            foreach (var s in sc.Shapes)
            {
                float w = Renderer.GetBlendShapeWeight(s.Index);
                if (w == 0f) continue;
                if (!shaped)
                {
                    for (int i = 0; i < c; i++)
                    {
                        _shapedPos[i] = RestVertices[verts[i]];
                        _shapedNrm[i] = _restNormals[verts[i]];
                        _shapeNrmDelta[i] = Vector3.zero;
                    }
                    shaped = true;
                }
                AddShape(sc, s, w);
            }
            if (!shaped && sc.ShapesActive)
                for (int i = 0; i < c; i++) _shapeNrmDelta[i] = Vector3.zero;
            sc.ShapesActive = shaped;

            var bl = sc.Blended;
            var vb = sc.VBone;
            var vw = sc.VWeight;
            for (int i = 0; i < c; i++)
            {
                int o = i * 12;
                float a0 = 0, a1 = 0, a2 = 0, a3 = 0, a4 = 0, a5 = 0, a6 = 0, a7 = 0, a8 = 0, a9 = 0, a10 = 0, a11 = 0;
                for (int k = 0; k < 4; k++)
                {
                    float w = vw[i * 4 + k];
                    if (w <= 0f) continue;
                    int q = vb[i * 4 + k] * 12;
                    a0 += bm[q] * w; a1 += bm[q + 1] * w; a2 += bm[q + 2] * w; a3 += bm[q + 3] * w;
                    a4 += bm[q + 4] * w; a5 += bm[q + 5] * w; a6 += bm[q + 6] * w; a7 += bm[q + 7] * w;
                    a8 += bm[q + 8] * w; a9 += bm[q + 9] * w; a10 += bm[q + 10] * w; a11 += bm[q + 11] * w;
                }
                bl[o] = a0; bl[o + 1] = a1; bl[o + 2] = a2; bl[o + 3] = a3;
                bl[o + 4] = a4; bl[o + 5] = a5; bl[o + 6] = a6; bl[o + 7] = a7;
                bl[o + 8] = a8; bl[o + 9] = a9; bl[o + 10] = a10; bl[o + 11] = a11;

                Vector3 p = shaped ? _shapedPos[i] : RestVertices[verts[i]];
                Vector3 n = shaped ? _shapedNrm[i] : _restNormals[verts[i]];
                worldPos[i] = new Vector3(a0 * p.x + a1 * p.y + a2 * p.z + a3, a4 * p.x + a5 * p.y + a6 * p.z + a7, a8 * p.x + a9 * p.y + a10 * p.z + a11);
                float nx = a0 * n.x + a1 * n.y + a2 * n.z, ny = a4 * n.x + a5 * n.y + a6 * n.z, nz = a8 * n.x + a9 * n.y + a10 * n.z;
                float len = Mathf.Sqrt(nx * nx + ny * ny + nz * nz);
                worldNrm[i] = len > 1e-12f ? new Vector3(nx / len, ny / len, nz / len) : Vector3.up;
            }
        }

        private static Mat3 BlendedLinear(Section sc, int i)
        {
            int o = i * 12;
            var bl = sc.Blended;
            return new Mat3(bl[o], bl[o + 1], bl[o + 2], bl[o + 4], bl[o + 5], bl[o + 6], bl[o + 8], bl[o + 9], bl[o + 10]);
        }

        private void AddShape(Section sc, BlendShape s, float weight)
        {
            var fw = s.FrameWeights;
            int last = fw.Length - 1;
            int c = sc.Region.Vertices.Length;
            var _shapedPos = sc.ShapedPos; var _shapeNrmDelta = sc.ShapeNrmDelta;
            if (last == 0 || weight <= fw[0])
            {
                float t = fw[0] != 0f ? weight / fw[0] : 0f;
                for (int i = 0; i < c; i++)
                {
                    _shapedPos[i] += s.DPos[0][i] * t;
                    _shapeNrmDelta[i] += s.DNrm[0][i] * t;
                }
            }
            else
            {
                int k = 0;
                while (k < last - 1 && weight > fw[k + 1]) k++;
                float span = fw[k + 1] - fw[k];
                float t = span != 0f ? (weight - fw[k]) / span : 0f;
                for (int i = 0; i < c; i++)
                {
                    _shapedPos[i] += Vector3.LerpUnclamped(s.DPos[k][i], s.DPos[k + 1][i], t);
                    _shapeNrmDelta[i] += Vector3.LerpUnclamped(s.DNrm[k][i], s.DNrm[k + 1][i], t);
                }
            }
            for (int i = 0; i < c; i++) sc.ShapedNrm[i] = _restNormals[sc.Region.Vertices[i]] + _shapeNrmDelta[i];
        }

        /// <summary>Applies world-space offsets (per region vertex) and optional world normals to the clone. Uses the
        /// skin matrices of the last <see cref="Skin"/> call. A zero offset with a zero normal means "rest".</summary>
        public void Write(Vector3[] worldOffset, Vector3[]? worldNrmOrNull) => Write(0, worldOffset, worldNrmOrNull);

        /// <summary>Section <paramref name="section"/>'s offsets: writes its core vertices and the halo vertices no other
        /// section owns (a halo vertex owned by another section is that section's to write).</summary>
        public void Write(int section, Vector3[] worldOffset, Vector3[]? worldNrmOrNull)
        {
            var sc = _sec[section];
            var verts = sc.Region.Vertices;
            var _shapeNrmDelta = sc.ShapeNrmDelta;
            foreach (int i in sc.Writable)
            {
                int v = verts[i];
                var off = worldOffset[i];
                bool still = off.x == 0f && off.y == 0f && off.z == 0f;
                if (still && worldNrmOrNull == null) { _workVertices[v] = Rest(v); continue; }
                if (still && worldNrmOrNull != null)
                {
                    var wn = worldNrmOrNull[i];
                    if (wn.x == 0f && wn.y == 0f && wn.z == 0f) { _workVertices[v] = Rest(v); _workNormals[v] = _restNormals[v]; continue; }
                }
                if (!BlendedLinear(sc, i).TryInverse(out var inv)) { _workVertices[v] = Rest(v); continue; }
                _workVertices[v] = Rest(v) + inv.Mul(off);
                if (worldNrmOrNull != null)
                    _workNormals[v] = inv.Mul(worldNrmOrNull[i]).normalized - _shapeNrmDelta[i];
            }
            _upV = true;
            if (worldNrmOrNull != null) _upN = true;
            sc.Dirty = true;
            _dirty = true;
        }

        private bool _upV, _upN;

        // Per vertex, in mesh space: where it is drawn relative to its rest when nothing dents it (empty: nowhere else).
        // Never part of the rest: a copy made of the mesh loses it with our dents (see StripOwnDent).
        private Vector3[] _base = new Vector3[0];

        private Vector3 Rest(int v) => _base.Length == 0 ? RestVertices[v] : RestVertices[v] + _base[v];

        /// <summary>Draws <paramref name="verts"/> <paramref name="depth"/> (mesh units) under their rest along the rest
        /// normal, and every other vertex at its rest; dents keep going on top. See <see cref="MeshSplit.SinkDepth"/>.</summary>
        /// <returns>Vertices whose place changed.</returns>
        public int SetSunk(ICollection<int> verts, float depth)
        {
            var nb = verts.Count == 0 ? new Vector3[0] : new Vector3[RestVertices.Length];
            foreach (int v in verts)
            {
                if (v < 0 || v >= nb.Length || v >= _restNormals.Length) continue;
                var n = _restNormals[v];
                float m = n.magnitude;
                if (m > 1e-9f) nb[v] = -n * (depth / m);
            }
            int changed = 0;
            for (int v = 0; v < RestVertices.Length; v++)
            {
                var d = (nb.Length == 0 ? Vector3.zero : nb[v]) - (_base.Length == 0 ? Vector3.zero : _base[v]);
                if (d == Vector3.zero) continue;
                _workVertices[v] += d;
                changed++;
            }
            _base = nb;
            if (changed > 0) { _upV = true; Flush(); }
            return changed;
        }

        /// <summary>Uploads what <see cref="Write"/> and <see cref="Restore(int)"/> changed, once (several areas write the
        /// one mesh in a tick: each upload sends the whole vertex array). Called at the end of the controller's tick.</summary>
        public void Flush()
        {
            if (Target == null) { _upV = _upN = false; return; }
            if (_upV) Target.vertices = _workVertices;
            if (_upN) Target.normals = _workNormals;
            _upV = _upN = false;
        }

        /// <summary>The game rewrote the clone's normals (HS2 BustNormal.Blend on a bust size change): take them as
        /// the new rest normals. Region normals the game wrote are rest values; the next Write dents them again.</summary>
        public void RefreshRestNormals()
        {
            var n = Target.normals;
            if (n.Length != _restNormals.Length) return;
            _restNormals = n;
            _workNormals = (Vector3[])n.Clone();
            _dirty = true; // the clone's region normals are rest now, but positions may still be dented
        }

        /// <summary>Writes this body's rest positions and normals into another mesh of the same layout (a copy the game
        /// made of the clone while it was dented).</summary>

        /// <summary>Dev: vertices in the target that differ from what we last wrote (someone else wrote the mesh), and the
        /// largest difference (mesh units). Reads the whole vertex array: slow.</summary>
        public int ForeignChanges(out float largest)
        {
            Flush();
            var now = Target.vertices;
            largest = 0f;
            int n = 0;
            if (now.Length != _workVertices.Length) { largest = float.PositiveInfinity; return now.Length; }
            for (int v = 0; v < now.Length; v++)
            {
                float d = (now[v] - _workVertices[v]).sqrMagnitude;
                if (d > 1e-10f) { n++; if (d > largest) largest = d; }
            }
            largest = Mathf.Sqrt(largest);
            return n;
        }

        /// <summary>Puts the rest data back into the clone (once).</summary>
        public void Restore()
        {
            if (!_dirty) { Flush(); return; }
            foreach (int v in _all)
            {
                _workVertices[v] = Rest(v);
                _workNormals[v] = _restNormals[v];
            }
            Target.vertices = _workVertices;
            Target.normals = _workNormals;
            _upV = _upN = false;
            foreach (var sc in _sec) sc.Dirty = false;
            _dirty = false;
        }

        /// <summary>Puts section <paramref name="section"/>'s core vertices back to rest (once); the other sections keep
        /// their dents.</summary>
        public void Restore(int section)
        {
            var sc = _sec[section];
            if (!sc.Dirty) return;
            var verts = sc.Region.Vertices;
            foreach (int i in sc.Writable)
            {
                int v = verts[i];
                _workVertices[v] = Rest(v);
                _workNormals[v] = _restNormals[v];
            }
            _upV = _upN = true;
            sc.Dirty = false;
            _dirty = false;
            foreach (var o in _sec) _dirty |= o.Dirty;
        }

        public bool SectionDirty(int section) => _sec[section].Dirty;

        /// <summary>Whether someone else wrote the target's vertices since our last write (region only; stops at the first
        /// difference). Reads the vertex array.</summary>
        public bool WrittenByOthers()
        {
            if (Target == null) return false;
            Flush();
            var now = Target.vertices;
            if (now.Length != _workVertices.Length) return true;
            foreach (int v in _all)
            {
                var a = now[v]; var b = _workVertices[v];
                if (a.x != b.x || a.y != b.y || a.z != b.z) return true;
            }
            return false;
        }

        private readonly List<Vector3> _read = new List<Vector3>();

        /// <summary>Whether someone else wrote a new shape into the target since our last write (HS2ClothesFit fitting the
        /// body to an outfit writes into the mesh we write in place). Reads the vertex array.</summary>
        public bool NewShapeByOthers()
        {
            if (Target == null) return false;
            Flush(); // our own writes of this tick first, or they look like someone else's
            Target.GetVertices(_read);
            return DentStrip.NewShape(_read, _workVertices, RestVertices);
        }

        /// <summary>Before letting go of a mesh someone else rewrote: our dent out of the vertices still as we wrote them.</summary>
        public void StripOwnDent()
        {
            if (Target == null) return;
            Flush();
            var v = Target.vertices;
            if (v.Length == _workVertices.Length && DentStrip.Strip(v, _workVertices, RestVertices, _all) > 0) Target.vertices = v;
            var n = Target.normals;
            if (n.Length == _workNormals.Length && DentStrip.Strip(n, _workNormals, _restNormals, _all) > 0) Target.normals = n;
        }

        /// <summary>Lets go of a garment (or any part): first takes our dent out of whatever holds it now, so that it never
        /// becomes anyone's rest shape. The renderer may hold a copy made while dented (the game or a plugin re-made the
        /// garment during a load): our dent comes out of the copy, its own changes stay. When someone else wrote into our
        /// target, only the vertices still as we wrote them go back; otherwise the target goes back to rest.</summary>
        /// <returns>Vertices and normals taken out of a copy (diagnosis).</returns>
        public int LetGo(bool othersWrote)
        {
            int stripped = 0;
            var now = Renderer != null ? Renderer.sharedMesh : null;
            if (_dirty && now != null && now != Target && now != Original) stripped = StripDentFrom(now);
            if (othersWrote) { if (_dirty) StripOwnDent(); Abandon(); }
            else Dispose();
            return stripped;
        }

        /// <summary>Lets go without writing anything back (someone else's vertices are in the mesh now and stay).</summary>
        public void Abandon()
        {
            if (InPlace) return;
            if (Renderer != null && Renderer.sharedMesh == Target) Renderer.sharedMesh = Original;
            if (Target != null) Object.Destroy(Target);
        }

        public void Dispose()
        {
            if (InPlace)
            {
                if (Target != null) Restore();
                return;
            }
            if (Renderer != null && Renderer.sharedMesh == Target) Renderer.sharedMesh = Original;
            if (Target != null) Object.Destroy(Target);
        }
    }
}
