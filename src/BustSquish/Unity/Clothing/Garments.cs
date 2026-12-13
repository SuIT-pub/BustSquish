using System.Collections.Generic;
using System.Text;
using AIChara;
using BustSquish.Core;
using BustSquish.Unity;
using UnityEngine;

namespace BustSquish.Clothing
{
    /// <summary>One character's garments over the breasts (approach A+): each garment mesh's chest vertices bound to the
    /// body region at rest, then every frame they follow the skin's dent (faded by height), are pushed out of what presses
    /// them (never below the skin + the garment's gap) and written like the body (in place or into a clone).</summary>
    internal sealed class Garments
    {
        /// <summary>Garment vertices farther above the skin than this are left alone (world units: 40 mm).</summary>
        public const float Reach = 0.4f;
        /// <summary>A direct push carries neighbours this far along the garment (world units: 15 mm).</summary>
        public const float SmoothRadius = 0.15f;

        private static GarmentSettings? _store;
        /// <summary>Bumped on every settings change: controllers re-read gaps and stiffness.</summary>
        public static int Version { get; private set; }
        private static string StorePath => System.IO.Path.Combine(BepInEx.Paths.ConfigPath, "BustSquish.clothing.tsv");

        public static GarmentSettings Store
        {
            get
            {
                if (_store != null) return _store;
                try { _store = System.IO.File.Exists(StorePath) ? GarmentSettings.Load(System.IO.File.ReadAllText(StorePath)) : new GarmentSettings(); }
                catch (System.Exception e) { Plugin.Log.LogWarning("clothing settings not read: " + e.Message); _store = new GarmentSettings(); }
                return _store;
            }
        }

        /// <summary>Bumped on every settings change (also those that need no rebuild: stiffness, gap).</summary>
        public static int SettingsVersion { get; private set; }

        private static bool _unsaved;
#if DEVTOOLS
        /// <summary>Dev: bind every garment anew, nothing saved.</summary>
        internal static void DevRebind() { Version++; SettingsVersion++; }
#endif

        /// <summary>Takes a change into effect; <paramref name="rebuild"/>: the garments in play change (ignore).
        /// <paramref name="saveNow"/> false: the file is written by <see cref="SaveWhenIdle"/> once the mouse is up (a slider
        /// being dragged changes the setting every frame).</summary>
        public static void Changed(bool rebuild = true, bool saveNow = true)
        {
            if (rebuild) Version++;
            SettingsVersion++;
            _unsaved = true;
            if (saveNow) SaveWhenIdle(force: true);
        }

        /// <summary>Writes unsaved changes, unless the left mouse button is still down (and not <paramref name="force"/>).</summary>
        public static void SaveWhenIdle(bool force = false)
        {
            if (!_unsaved || (!force && Input.GetMouseButton(0))) return;
            _unsaved = false;
            try { System.IO.File.WriteAllText(StorePath, Store.Save()); }
            catch (System.Exception e) { Plugin.Log.LogWarning("clothing settings not written: " + e.Message); }
        }

        /// <summary>A body area garments bind to: its id (0 = breasts), kind, which garment bones lie on it, and its skin
        /// at rest now (world).</summary>
        public sealed class AreaBind
        {
            public int Id;
            public Core.AreaKind Kind;
            public System.Func<string, bool> Bones = null!;
            /// <summary>Least weight a garment vertex must have on <see cref="Bones"/> to follow this area.</summary>
            public float MinWeight;
            public Vector3[] Pos = null!, Nrm = null!;
        }

        internal sealed class Part
        {
            public BodyMesh Mesh = null!;
            /// <summary>The area (see <see cref="AreaBind.Id"/>) and the garment mesh's section for it: a garment on several
            /// areas (pantyhose on butt and thighs) shares one mesh, each area writing its own section.</summary>
            public int Area, Section;
            public int Slot, Id;
            /// <summary>The garment's settings key (see <see cref="GarmentKey"/>).</summary>
            public string Key = "";
            public string Name = "";
            public GarmentBinding Binding = null!;
            public GarmentCollide Collide = null!;
            public GarmentCover Cover = null!;
            /// <summary>Vertices at the same place (UV seams, see <see cref="SeamWeld"/>), by region index.</summary>
            public int[][] Weld = new int[0][];
            public int LastRefit;
            public Vector3[] Lift = null!;
            /// <summary>Rest heights in the pose now (per vertex over the skin; per skin point under the garment), taken on
            /// the last frame the breasts were unmoved by us.</summary>
            public float[] RestH = null!, CoverRestH = null!;
            public int LastThrough;
            public float LastThroughDeepest;
            public Vector3[] Pos = null!, Nrm = null!, Off = null!, Push = null!, Under = null!, UnderNrm = null!, Moved = null!;
            public bool[] Bound = null!;
            public bool[] Covers = null!; // per body region vertex
            public int BoundCount, LastPushed, LastBelow;
            public float LastDeepest, LastBelowDeepest;
            public bool Layer;
            /// <summary>Another plugin wrote its mesh: let go without writing back.</summary>
            public bool Foreign;
        }

        private readonly List<Part> _parts = new List<Part>();
        private string _sig = "";
        private int _version = -1;
        private Vector3[] _skinNow = new Vector3[0];
        /// <summary>Dev: milliseconds summed per phase (skin, follow, collide, write) and frames, since the last read.</summary>
        public static readonly double[] PhaseMs = new double[7]; // skin follow collide write | of collide: push keepabove lift
        public static int PhaseFrames;
        private static readonly System.Diagnostics.Stopwatch _psw = System.Diagnostics.Stopwatch.StartNew();
        public IReadOnlyList<Part> Parts => _parts;
        /// <summary>Dev: rebuilds since the controller started.</summary>
        public int Rebuilds;
        public bool Any => _parts.Count > 0;
        public bool AnyOn(int area) { foreach (var p in _parts) if (p.Area == area) return true; return false; }

        public static bool ChestBone(string name) =>
            name.StartsWith("cf_J_Mune", System.StringComparison.Ordinal) || name == "cf_J_Spine02" || name == "cf_J_Spine03";

        /// <summary>A worn garment: a game clothing slot or a Wardrobi layer (an extra garment of a clothing category,
        /// spawned under the character's top object). Settings are keyed by slot and item id either way.</summary>
        private struct Source
        {
            public int Slot, Id;
            public string Key;
            public string Name;
            public GameObject Root;
            public bool Layer;
        }

        private readonly List<Source> _sources = new List<Source>();

        /// <summary>A worn garment, for the window.</summary>
        public struct Worn { public int Slot, Id; public string Key, Name; public bool Layer; }

        /// <summary>Whether a worn item shows anything (an empty slot, the game's "None", has no mesh).</summary>
        private static bool HasMesh(GameObject root)
        {
            if (root == null) return false;
            foreach (var r in root.GetComponentsInChildren<SkinnedMeshRenderer>(false))
                if (r.enabled && r.sharedMesh != null && r.sharedMesh.vertexCount > 0) return true;
            return false;
        }

        private readonly List<Worn> _worn = new List<Worn>();
        private int _wornFrame = -1;

        /// <summary>The garments worn now, ignored ones included; looked up at most once per frame (also when nothing
        /// touches the breasts, so the window lists them before the first contact).</summary>
        public List<Worn> WornNow(ChaControl cha)
        {
            if (_wornFrame == Time.frameCount) return _worn;
            _wornFrame = Time.frameCount;
            _worn.Clear();
            var sources = new List<Source>();
            Collect(cha, sources);
            foreach (var s in sources) if (HasMesh(s.Root)) _worn.Add(new Worn { Slot = s.Slot, Id = s.Id, Key = s.Key, Name = s.Name, Layer = s.Layer });
            return _worn;
        }

        private static System.Reflection.FieldInfo? _wLayers, _wCategory, _wId, _wLive, _wVisible, _wName;
        private static bool _wLooked, _wWarned;

        /// <summary>Wardrobi's controller (GDCplugin.GDCharaController) keeps its layers in an internal list; read by reflection.</summary>
        private static void WardrobiLayers(ChaControl cha, List<Source> into)
        {
            Component? ctrl = null;
            foreach (var c in cha.GetComponents<MonoBehaviour>())
                if (c != null && c.GetType().FullName == "GDCplugin.GDCharaController") { ctrl = c; break; }
            if (ctrl == null) return;
            try
            {
                if (!_wLooked)
                {
                    _wLooked = true;
                    const System.Reflection.BindingFlags F = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
                    _wLayers = ctrl.GetType().GetField("Layers", F);
                    var et = _wLayers?.FieldType.IsGenericType == true ? _wLayers.FieldType.GetGenericArguments()[0] : null;
                    if (et != null)
                    {
                        _wCategory = et.GetField("Category", F); _wId = et.GetField("ResolvedId", F); _wLive = et.GetField("Live", F);
                        _wVisible = et.GetField("Visible", F); _wName = et.GetField("Name", F);
                    }
                }
                if (_wLayers == null || _wCategory == null || _wId == null || _wLive == null)
                {
                    if (!_wWarned) { _wWarned = true; Plugin.Log.LogWarning("Wardrobi found, but its layer list has changed: its layers are left alone"); }
                    return;
                }
                if (!(_wLayers.GetValue(ctrl) is System.Collections.IList list)) return;
                foreach (var e in list)
                {
                    if (e == null) continue;
                    var live = _wLive.GetValue(e) as GameObject;
                    if (live == null || !live.activeInHierarchy) continue;
                    if (_wVisible != null && _wVisible.GetValue(e) is bool vis && !vis) continue;
                    int slot = (int)_wCategory.GetValue(e) - 240; // ChaListDefine.CategoryNo.fo_top = 240 .. fo_shoes = 247
                    if (slot < 0 || slot > 7) continue;
                    string name = _wName?.GetValue(e) as string ?? "";
                    into.Add(new Source { Slot = slot, Id = (int)_wId.GetValue(e), Name = name.Length > 0 ? name : live.name, Root = live, Layer = true });
                }
            }
            catch (System.Exception ex)
            {
                if (!_wWarned) { _wWarned = true; Plugin.Log.LogWarning("Wardrobi layers not read: " + ex.Message); }
            }
        }

        private void FindSources(ChaControl cha) => Collect(cha, _sources);

        private static void Collect(ChaControl cha, List<Source> into)
        {
            into.Clear();
            var objs = cha.objClothes;
            if (objs != null)
                for (int slot = 0; slot < objs.Length; slot++)
                {
                    var o = objs[slot];
                    if (o == null || !o.activeInHierarchy) continue;
                    var info = cha.infoClothes != null && slot < cha.infoClothes.Length ? cha.infoClothes[slot] : null;
                    into.Add(new Source { Slot = slot, Id = info != null ? info.Id : -1, Name = info != null ? info.Name : o.name, Root = o });
                }
            WardrobiLayers(cha, into);
            bool adopted = false;
            for (int i = 0; i < into.Count; i++)
            {
                var s = into[i];
                s.Key = GarmentKey.Of(s.Slot, s.Id);
                adopted |= Store.Adopt(s.Slot, s.Id, s.Key, s.Name);
                into[i] = s;
            }
            if (adopted) Changed(false); // settings saved under the game's number before: now under the mod's key
        }

        /// <summary>What decides which garments are in play: worn items and layers, their renderers and meshes.</summary>
        private string Signature(ChaControl cha)
        {
            FindSources(cha);
            var sb = new StringBuilder();
            foreach (var src in _sources)
            {
                sb.Append(src.Slot).Append(':').Append(src.Id).Append(':').Append(src.Root.GetInstanceID()).Append('[');
                foreach (var r in src.Root.GetComponentsInChildren<SkinnedMeshRenderer>(false))
                    if (r.enabled) sb.Append(r.GetInstanceID()).Append(',');
                sb.Append(']');
            }
            return sb.ToString();
        }

        /// <summary>The worn garments changed, a garment's mesh was replaced, or a setting changed.</summary>
        /// <summary>Frames the worn garments must stay as they are before they are bound: other plugins fit a garment's
        /// mesh a few frames after it is loaded (bound before that, we would keep writing the unfitted mesh).</summary>
        public const int SettleFrames = 30;
        private string _pendingSig = "";
        private int _pendingFrames;
        private bool _foreign;

        /// <summary>Uploads what this tick wrote into the garment meshes, once per mesh (see <see cref="BodyMesh.Flush"/>).</summary>
        public void Flush()
        {
            foreach (var p in _parts) p.Mesh.Flush(); // a mesh shared by several parts uploads on its first call only
        }

        public bool NeedsRebuild(ChaControl cha)
        {
            WatchBreasts(cha);
            if (_version != Version || _foreign) return true;
            foreach (var p in _parts) if (!p.Mesh.IsCurrent) return true;
            var sig = Signature(cha);
            if (sig == _sig)
            {
                _pendingSig = "";
                if (_calm.Still && _parts.Count > 0 && _calmBones != null && Core.BreastCalm.Drifted(_boundPos, _calmPos))
                {
                    Plugin.Log.LogInfo($"{cha.fileParam.fullname}: the breasts rest elsewhere than when the garments were bound, binding them again");
                    return true;
                }
                return false;
            }
            if (sig != _pendingSig)
            {
                // Something changed: let go of the old garments now, bind the new ones once nothing changes for a while.
                Dispose();
                _pendingSig = sig;
                _pendingFrames = 0;
                return false;
            }
            return ++_pendingFrames >= SettleFrames && Core.BreastCalm.MayBind(_calm.Still, _pendingFrames);
        }

        private readonly Core.BreastCalm _calm = new Core.BreastCalm();
        /// <summary>The breast bones when the garments were bound (see <see cref="Core.BreastCalm.Drifted"/>).</summary>
        private readonly float[] _boundPos = new float[18];
        private Transform[]? _calmBones;
        private ChaControl? _calmCha;
        private readonly float[] _calmPos = new float[18];
        private static readonly string[] CalmBoneNames =
            { "cf_J_Mune01_L", "cf_J_Mune02_L", "cf_J_Mune03_L", "cf_J_Mune01_R", "cf_J_Mune02_R", "cf_J_Mune03_R" };

        /// <summary>Samples the breast bones the game's breast physics moves (see <see cref="Core.BreastCalm"/>).</summary>
        private void WatchBreasts(ChaControl cha)
        {
            if (_calmCha != cha || _calmBones == null || System.Array.Exists(_calmBones, b => b == null))
            {
                _calmCha = cha;
                _calmBones = new Transform[CalmBoneNames.Length];
                foreach (var t in cha.objBodyBone != null ? cha.objBodyBone.GetComponentsInChildren<Transform>(true) : new Transform[0])
                {
                    int i = System.Array.IndexOf(CalmBoneNames, t.name);
                    if (i >= 0 && _calmBones[i] == null) _calmBones[i] = t;
                }
                if (System.Array.Exists(_calmBones, b => b == null)) { _calmBones = null; return; }
            }
            for (int i = 0; i < _calmBones.Length; i++)
            {
                var p = _calmBones[i].localPosition * 1000f;
                _calmPos[i * 3] = p.x; _calmPos[i * 3 + 1] = p.y; _calmPos[i * 3 + 2] = p.z;
            }
            _calm.Update(_calmPos);
        }

        /// <summary>Binds the worn garments to the areas: each garment to the areas its slot (and the user) gives it, on the
        /// garment vertices weighted to that area's bones.</summary>
        public void Rebuild(ChaControl cha, IReadOnlyList<AreaBind> areas)
        {
#if DEVTOOLS
            BindPrint = Fingerprint(cha, areas.Count > 0 ? areas[0].Pos : null);
#endif
            var gone = new HashSet<BodyMesh>();
            foreach (var p in _parts) if (p.Foreign && gone.Add(p.Mesh)) LetGo(p);
            _parts.RemoveAll(p => gone.Contains(p.Mesh));
            _foreign = false;
            Dispose();
            _pendingSig = "";
            Rebuilds++;
            _sig = Signature(cha);
            System.Array.Copy(_calmPos, _boundPos, _calmPos.Length);
            _version = Version;
            var originals = BodyBones(cha);
            foreach (var src in _sources)
            {
                if (Store.Get(src.Slot, src.Key).Ignore) continue;
                var on = Store.AreasOf(src.Slot, src.Key);
                foreach (var r in src.Root.GetComponentsInChildren<SkinnedMeshRenderer>(false))
                {
                    if (!r.enabled || r.GetComponent<Cloth>() != null) continue;
                    BodyMesh? mesh = null;
                    int made = 0;
                    foreach (var ab in areas)
                    {
                        if ((on & Core.Areas.Of(ab.Kind)) == 0) continue;
                        int section;
                        if (mesh == null)
                        {
                            mesh = BodyMesh.TryCreatePart(r, ab.Bones, out var err, ab.MinWeight);
                            if (mesh == null) { if (!err.StartsWith("no vertices", System.StringComparison.Ordinal)) Plugin.Log.LogInfo($"{cha.fileParam.fullname}: garment {r.name} skipped: {err}"); continue; }
                            if (!PickBones(cha, mesh, r.name, originals)) { mesh.Dispose(); mesh = null; break; }
                            section = 0;
                        }
                        else
                        {
                            var region = mesh.PartRegion(ab.Bones, ab.MinWeight);
                            if (region.CoreCount == 0) continue;
                            section = mesh.AddSection(region);
                        }
                        var part = Make(mesh, section, ab.Id, src.Slot, src.Id, src.Key, src.Name, ab.Pos, ab.Nrm);
                        if (part.BoundCount == 0) continue;
                        part.Layer = src.Layer;
                        _parts.Add(part);
                        made++;
                    }
                    if (mesh != null && made == 0) mesh.Dispose();
                }
            }
            if (_parts.Count > 0)
                Plugin.Log.LogInfo($"{cha.fileParam.fullname}: garments bound: " + string.Join(", ", _parts.ConvertAll(p => $"{p.Name} on {AreaName(areas, p.Area)} ({p.BoundCount} vertices)").ToArray()));
        }

        /// <summary>Computes the garment with the body bones; false when the game draws it far from where its own bones
        /// place it (another plugin shapes it: left alone).</summary>
        private static bool PickBones(ChaControl cha, BodyMesh mesh, string name, System.Func<Transform, Transform?> originals)
        {
            float off = mesh.DrawnMean(0);
            mesh.UseOriginals(originals);
            if (BoneChoices.Keep(off)) return true;
            Plugin.Log.LogInfo($"{cha.fileParam.fullname}: garment {name} skipped: drawn {off * 100f:F0} mm away from where its bones place it (shaped by another plugin)");
            return false;
        }

        private static string AreaName(IReadOnlyList<AreaBind> areas, int id)
        {
            foreach (var a in areas) if (a.Id == id) return a.Kind.ToString();
            return "area " + id;
        }

        /// <summary>A copy of a body bone (name "&lt;bone&gt;_cloth_...") mapped to the body bone it copies.</summary>
        private static System.Func<Transform, Transform?> BodyBones(ChaControl cha)
        {
            var byName = new Dictionary<string, Transform>();
            if (cha.objBodyBone != null)
                foreach (var t in cha.objBodyBone.GetComponentsInChildren<Transform>(true))
                    if (!byName.ContainsKey(t.name)) byName[t.name] = t;
            return t =>
            {
                int i = t.name.IndexOf("_cloth_", System.StringComparison.Ordinal);
                return i > 0 && byName.TryGetValue(t.name.Substring(0, i), out var o) ? o : null;
            };
        }

        private static Part Make(BodyMesh mesh, int section, int area, int slot, int id, string key, string name, Vector3[] skinPos, Vector3[] skinNrm)
        {
            var reg = mesh.SectionRegion(section);
            int c = reg.Vertices.Length;
            var p = new Part
            {
                Mesh = mesh, Section = section, Area = area, Slot = slot, Id = id, Key = key, Name = name,
                Pos = new Vector3[c], Nrm = new Vector3[c], Off = new Vector3[c], Push = new Vector3[c], Under = new Vector3[c],
                UnderNrm = new Vector3[c], Moved = new Vector3[c], Bound = new bool[c], Covers = new bool[skinPos.Length],
            };
            mesh.Skin(section, p.Pos, p.Nrm);
            p.Binding = GarmentBinding.Bind(p.Pos, skinPos, skinNrm, Reach);
            for (int i = 0; i < c; i++) if (p.Bound[i] = p.Binding.IsBound(i)) p.BoundCount++;
            p.Binding.Covered(p.Covers);
            Edges(mesh, reg, out var ea, out var eb);
            p.Collide = new GarmentCollide(c, ea, eb);
            p.Cover = GarmentCover.Build(p.Pos, Triangles(mesh, reg), skinPos, skinNrm, Reach);
            p.Lift = new Vector3[c];
            p.RestH = new float[c];
            for (int i = 0; i < c; i++) p.RestH[i] = p.Binding.Height(i);
            var restReg = new Vector3[c];
            for (int i = 0; i < c; i++) restReg[i] = mesh.RestVertices[mesh.SectionRegion(section).Vertices[i]];
            p.Weld = SeamWeld.Groups(restReg);
            p.CoverRestH = new float[skinPos.Length];
            p.Cover.RestHeights(p.Pos, skinPos, skinNrm, p.CoverRestH);
            return p;
        }

        /// <summary>The garment's edges between its chest vertices (from its triangles), plus a link between vertices that
        /// sit at the same place (UV seams), so a push carried over the fabric does not open its seams.</summary>
        private static void Edges(BodyMesh mesh, RegionResult reg, out int[] a, out int[] b)
        {
            var verts = reg.Vertices;
            var index = new Dictionary<int, int>(verts.Length);
            for (int i = 0; i < verts.Length; i++) index[verts[i]] = i;
            var seen = new HashSet<long>(Core.LongKey.Instance);
            var la = new List<int>(); var lb = new List<int>();
            void Add(int u, int v)
            {
                if (u == v) return;
                if (u > v) { int t = u; u = v; v = t; }
                if (seen.Add(((long)u << 32) | (uint)v)) { la.Add(u); lb.Add(v); }
            }
            var tri = mesh.Triangles;
            for (int t = 0; t + 2 < tri.Length; t += 3)
            {
                bool h0 = index.TryGetValue(tri[t], out int i0), h1 = index.TryGetValue(tri[t + 1], out int i1), h2 = index.TryGetValue(tri[t + 2], out int i2);
                if (h0 && h1) Add(i0, i1);
                if (h1 && h2) Add(i1, i2);
                if (h2 && h0) Add(i2, i0);
            }
            var at = new Dictionary<Vector3Int, int>();
            for (int i = 0; i < verts.Length; i++)
            {
                var r = mesh.RestVertices[verts[i]] * 1e5f;
                var key = new Vector3Int(Mathf.RoundToInt(r.x), Mathf.RoundToInt(r.y), Mathf.RoundToInt(r.z));
                if (at.TryGetValue(key, out int j)) Add(i, j); else at[key] = i;
            }
            a = la.ToArray(); b = lb.ToArray();
        }

        /// <summary>The garment's triangles whose three corners are all chest vertices, as indices into them.</summary>
        private static int[] Triangles(BodyMesh mesh, RegionResult reg)
        {
            var verts = reg.Vertices;
            var index = new Dictionary<int, int>(verts.Length);
            for (int i = 0; i < verts.Length; i++) index[verts[i]] = i;
            var tri = mesh.Triangles;
            var l = new List<int>();
            for (int t = 0; t + 2 < tri.Length; t += 3)
                if (index.TryGetValue(tri[t], out int a) && index.TryGetValue(tri[t + 1], out int b) && index.TryGetValue(tri[t + 2], out int c))
                { l.Add(a); l.Add(b); l.Add(c); }
            return l.ToArray();
        }

        /// <summary>Per weld group of the body region: the gap of the garment lying on it (the larger one where several do).</summary>
        public void ExtraGapPerGroup(RegionTopology topo, float[] outGap) => ExtraGapPerGroup(0, topo, outGap);

        public void ExtraGapPerGroup(int area, RegionTopology topo, float[] outGap)
        {
            System.Array.Clear(outGap, 0, outGap.Length);
            var grp = topo.Group;
            foreach (var p in _parts)
            {
                if (p.Area != area) continue;
                float gap = Store.Get(p.Slot, p.Key).GapMm / 100f;
                for (int i = 0; i < p.Covers.Length; i++)
                    if (p.Covers[i] && gap > outGap[grp[i]]) outGap[grp[i]] = gap;
            }
        }

        /// <summary>Highest stiffness and highest hold of the garments lying on each breast.</summary>
        public void StiffnessPerSide(byte[] regionSide, out float left, out float right, out float holdLeft, out float holdRight)
        {
            left = right = holdLeft = holdRight = 0f;
            foreach (var p in _parts)
            {
                if (p.Area != 0) continue;
                var set = Store.Get(p.Slot, p.Key);
                float s = set.Stiffness, h = set.Hold;
                bool l = false, r = false;
                for (int i = 0; i < p.Covers.Length && !(l && r); i++)
                    if (p.Covers[i]) { if (regionSide[i] == 0) l = true; else r = true; }
                if (l) { if (s > left) left = s; if (h > holdLeft) holdLeft = h; }
                if (r) { if (s > right) right = s; if (h > holdRight) holdRight = h; }
            }
        }

        /// <param name="skinOffset">The body region's eased offsets this frame (what the body shows).</param>
        /// <param name="skinPos">The body region undented this frame.</param>
        /// <param name="breastsUnmoved">We hold neither breast moved (give-way) this frame: the rest heights are taken anew.</param>
        public void Apply(Vector3[] skinOffset, Vector3[] skinPos, Vector3[] skinNrm, IReadOnlyList<Shape> shapes, bool breastsUnmoved)
            => Apply(0, skinOffset, skinPos, skinNrm, shapes, breastsUnmoved);

        /// <param name="area">The area whose skin this is (see <see cref="AreaBind.Id"/>): only its garment parts follow.</param>
        public void Apply(int area, Vector3[] skinOffset, Vector3[] skinPos, Vector3[] skinNrm, IReadOnlyList<Shape> shapes, bool breastsUnmoved)
        {
            if (!AnyOn(area)) return;
            if (_skinNow.Length != skinPos.Length) _skinNow = new Vector3[skinPos.Length];
            for (int i = 0; i < skinPos.Length; i++) _skinNow[i] = skinPos[i] + skinOffset[i];
            PhaseFrames++;
            foreach (var p in _parts)
            {
                if (p.Area != area) continue;
                float gap = Store.Get(p.Slot, p.Key).GapMm / 100f;
                double t0 = _psw.Elapsed.TotalMilliseconds;
                p.Mesh.Skin(p.Section, p.Pos, p.Nrm);
                // Skin that slid under the fabric since the build (another pose, a bone we move): under its triangle now.
                p.LastRefit = p.Cover.Refit(p.Pos, skinPos, skinNrm, p.CoverRestH);
                double t1 = _psw.Elapsed.TotalMilliseconds;
                p.Binding.Follow(skinOffset, p.Off);
                if (breastsUnmoved)
                {
                    for (int i = 0; i < p.RestH.Length; i++) if (p.Bound[i]) p.RestH[i] = p.Binding.RestHeightNow(i, p.Pos[i], skinPos, skinNrm);
                    p.Cover.RestHeights(p.Pos, skinPos, skinNrm, p.CoverRestH);
                }
                int c = p.Pos.Length;
                for (int i = 0; i < c; i++)
                {
                    p.Moved[i] = p.Pos[i] + p.Off[i];
                    if (p.Bound[i]) p.Binding.SkinUnder(i, _skinNow, skinNrm, out p.Under[i], out p.UnderNrm[i]);
                }
                double t2 = _psw.Elapsed.TotalMilliseconds;
                p.LastPushed = p.Collide.Collide(p.Moved, p.Under, p.UnderNrm, p.Bound, gap, shapes, SmoothRadius, p.Push);
                double t2a = _psw.Elapsed.TotalMilliseconds;
                // Never behind the skin: whatever the follow and the push left (the garment's bone weights differ from the
                // body's, the breast turned by its root bone, the fade), each vertex keeps its rest height in this pose (as the
                // game draws it now, not as it lay when bound), at most the gap.
                float deepest = 0f, belowDeepest = 0f;
                int below = 0;
                for (int i = 0; i < c; i++)
                {
                    float m = p.Push[i].sqrMagnitude;
                    if (m > deepest) deepest = m;
                    if (!p.Bound[i]) continue;
                    var at = GarmentBinding.KeepAbove(p.Moved[i] + p.Push[i], p.Under[i], p.UnderNrm[i], p.RestH[i] < gap ? p.RestH[i] : gap, out float b);
                    if (b > 0.005f) { below++; if (b > belowDeepest) belowDeepest = b; } // count lifts over 0.5 mm
                    p.Off[i] = at - p.Pos[i];
                }
                p.LastDeepest = Mathf.Sqrt(deepest);
                p.LastBelow = below; p.LastBelowDeepest = belowDeepest;
                // And the other way round: no skin point comes through between the garment's vertices.
                for (int i = 0; i < c; i++) { p.Moved[i] = p.Pos[i] + p.Off[i]; p.Lift[i] = Vector3.zero; }
                double t2b = _psw.Elapsed.TotalMilliseconds;
                p.LastThrough = p.Cover.Lift(p.Moved, _skinNow, skinNrm, gap, p.Lift, out p.LastThroughDeepest, p.CoverRestH);
                if (p.LastThrough > 0)
                    for (int i = 0; i < c; i++)
                    {
                        if (p.Lift[i] == Vector3.zero) continue;
                        p.Off[i] += p.Lift[i];
                        // Lifted over the skin bulging between the fingers: still under the hand, not over it.
                        if (!p.Bound[i] || p.UnderNrm[i] == Vector3.zero) continue;
                        var q = p.Pos[i] + p.Off[i];
                        float h = Vector3.Dot(q - p.Under[i], p.UnderNrm[i]);
                        if (p.Collide.PressUnder(q, p.UnderNrm[i], h, gap, shapes, out float target) && target < h)
                            p.Off[i] -= p.UnderNrm[i] * (h - target);
                    }
                SeamWeld.Average(p.Weld, p.Off); // one offset per seam: lifted by different triangles it would open
                double t3 = _psw.Elapsed.TotalMilliseconds;
                // Another plugin wrote this garment since our last write (fitting it to the body): take its mesh as the new
                // rest instead of writing our old one over it.
                if (p.Mesh.WrittenByOthers())
                {
                    _foreign = p.Foreign = true;
                    Plugin.Log.LogInfo($"garment {p.Name} ({p.Mesh.Renderer.name}) was changed by another plugin: binding it again");
                    continue;
                }
                p.Mesh.Write(p.Section, p.Off, null);
                double t4 = _psw.Elapsed.TotalMilliseconds;
                PhaseMs[0] += t1 - t0; PhaseMs[1] += t2 - t1; PhaseMs[2] += t3 - t2; PhaseMs[3] += t4 - t3;
                PhaseMs[4] += t2a - t2; PhaseMs[5] += t2b - t2a; PhaseMs[6] += t3 - t2b;
            }
        }

        /// <summary>The garments back to the game's own skinning: all of them, or only those of one area.</summary>
        public void Restore(int area = -1)
        {
            foreach (var p in _parts)
            {
                if (p.Foreign || (area >= 0 && p.Area != area)) continue;
                if (!p.Mesh.SectionDirty(p.Section)) continue;
                if (p.Mesh.WrittenByOthers()) { _foreign = p.Foreign = true; continue; }
                p.Mesh.Restore(p.Section);
            }
        }

#if DEVTOOLS
        /// <summary>Dev: what the character looked like when the garments were bound (see <see cref="Fingerprint"/>).</summary>
        public System.Collections.Generic.Dictionary<string, Vector3> BindPrint = new System.Collections.Generic.Dictionary<string, Vector3>();

        /// <summary>Dev: breast bones (local position, euler, scale), body blendshape weights, the skin region's centre and
        /// extent, and each garment renderer's first bone and root bone position.</summary>
        public static System.Collections.Generic.Dictionary<string, Vector3> Fingerprint(ChaControl cha, Vector3[]? skinPos)
        {
            var d = new System.Collections.Generic.Dictionary<string, Vector3>();
            foreach (var t in cha.GetComponentsInChildren<Transform>(true))
                if (t.name.StartsWith("cf_J_Mune", System.StringComparison.Ordinal) && !t.name.Contains("Nip"))
                { d[t.name + ".p"] = t.localPosition * 1000f; d[t.name + ".s"] = t.localScale * 100f; }
            var body = cha.objBody != null ? cha.objBody.GetComponentInChildren<SkinnedMeshRenderer>(true) : null;
            if (body != null && body.sharedMesh != null)
                for (int i = 0; i < body.sharedMesh.blendShapeCount; i++)
                    d["shape " + body.sharedMesh.GetBlendShapeName(i)] = new Vector3(body.GetBlendShapeWeight(i), 0, 0);
            if (skinPos != null && skinPos.Length > 0)
            {
                Vector3 c = Vector3.zero; foreach (var v in skinPos) c += v; c /= skinPos.Length;
                d["skin centre (world, mm)"] = c * 1000f;
            }
            foreach (var r in cha.GetComponentsInChildren<SkinnedMeshRenderer>(false))
                if (r != body && r.rootBone != null && r.bones.Length > 0 && r.bones[0] != null)
                    d["bones " + r.name] = new Vector3(r.bones[0].GetInstanceID(), r.rootBone.GetInstanceID(), r.bones.Length);
            return d;
        }
#endif

        private void LetGo(Part p)
        {
            int n = p.Mesh.LetGo(p.Foreign);
            if (n > 0) Plugin.Log.LogInfo($"garment {p.Name}: its mesh was replaced while dented, removed our dent from the new one ({n})");
        }

        public void Dispose()
        {
            var done = new HashSet<BodyMesh>();
            foreach (var p in _parts)
            {
                if (!done.Add(p.Mesh)) continue;
                // Any part of this mesh found another plugin's write: let go without writing our rest over it.
                if (!p.Foreign) foreach (var q in _parts) if (q.Mesh == p.Mesh && q.Foreign) { p.Foreign = true; break; }
                LetGo(p);
            }
            _parts.Clear();
            _sig = "";
        }
    }
}
