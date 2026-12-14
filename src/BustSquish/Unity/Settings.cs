using BepInEx.Configuration;
using BustSquish.Core;
using BustSquish.Presets;

namespace BustSquish.Unity
{
    /// <summary>BepInEx config, read live every frame (lengths in the file are mm, internally world units ≈ 10/m).</summary>
    internal sealed class Settings
    {
        private const float Mm = 0.01f;

        private readonly ConfigEntry<bool> _enabled, _db, _unity, _fingers, _arms, _sleeves, _debugDraw, _skipCovered, _skinNet, _ignoreChest;
        private readonly ConfigEntry<float> _budget, _giveWay, _spring, _forceSpeed, _grip;
        private readonly ConfigEntry<float> _softness, _bulge, _skin, _maxDepth, _chestDent, _press, _release, _fingerRadius;
        private readonly ConfigEntry<int> _meshCap;
        private readonly ConfigEntry<bool> _legsPress;
        /// <summary>Per other area (0 butt, 1 thighs): softness, bulge, max depth, press, release, give way (butt only).</summary>
        private readonly ConfigEntry<float>[][] _area = new ConfigEntry<float>[2][];
        private readonly ConfigEntry<string> _presetForNew;
        /// <summary>Per other area (0 butt, 1 thighs): the preset for new characters.</summary>
        private readonly ConfigEntry<string>[] _presetForNewArea = new ConfigEntry<string>[2];
        private readonly SquishParams _params = new SquishParams();

        public Settings(ConfigFile c)
        {
            _enabled = c.Bind("General", "Enabled", true, "Master switch. Off: every character's breasts and clothing are left exactly as the game draws them.");
            _skipCovered = c.Bind("General", "Skip covered breasts", false, "On: nothing happens while a top or bra covers the breasts. Off: the clothing takes part (fabric follows the dent, hands rest on it), set per garment in the Clothing tab.");
            _ignoreChest = c.Bind("General", "Ignore chest posing", false, "On: Studio's breast posing (FK on the breasts) has no effect; the breasts keep their physics and give way, whatever the FK toggle says. Off: breasts posed by FK stay as posed (they still dent, but do not move away).");
            _ignoreChest.SettingChanged += (_, __) => IgnoreChestPosingChanged?.Invoke();
            _budget = c.Bind("General", "Frame budget ms", 4f, new ConfigDescription("Time all characters together may use per frame. Over it, the rest wait a few frames (at most 15) and react later. Low (0.5 ms): smooth frame rate, slower response with many characters. High (50 ms): every character every frame.", new AcceptableValueRange<float>(0.5f, 50f)));
            _softness = c.Bind(BreastSection, "Softness", 0.5f, new ConfigDescription("How far a dent spreads around what presses. 0: a sharp dent, the skin next to it barely moves (about 6 mm). 1: a wide, soft dent (about 5 cm).", new AcceptableValueRange<float>(0f, 1f)));
            _bulge = c.Bind(BreastSection, "Bulge share", 0.5f, new ConfigDescription("How much of the pushed-in volume bulges out around the dent. 0: the breast only compresses. 1: all of it bulges out beside the contact.", new AcceptableValueRange<float>(0f, 1f)));
            _skin = c.Bind(BreastSection, "Skin thickness mm", 0f, new ConfigDescription("Gap kept between the skin and everything that presses it (all characters). 0 mm: touching. Up to 10 mm. Per hand see Hand gap in the Character tab.", new AcceptableValueRange<float>(0f, 10f)));
            _maxDepth = c.Bind(BreastSection, "Max depth mm", 120f, new ConfigDescription("Deepest anything may push the skin in. 5 mm: only shallow dents. 120 mm: no practical limit.", new AcceptableValueRange<float>(5f, 120f)));
            _chestDent = c.Bind(BreastSection, "Max chest dent mm", 4f, new ConfigDescription("How deep the skin over the ribcage (around and under the breast) may dent; a breast can be pressed flat onto it, not deeper. 0 mm: the chest does not dent. 60 mm: practically no limit. An arm or hand pressed deeper sinks into the body: move it out a little.", new AcceptableValueRange<float>(0f, 60f)));
            _giveWay = c.Bind(BreastSection, "Give way", 0.8f, new ConfigDescription("How readily the whole breast moves away from what presses it. 0: it stays put and only dents. 1: it moves away almost completely and barely dents.", new AcceptableValueRange<float>(0f, 1f)));
            _grip = c.Bind(BreastSection, "Grip", 0.5f, new ConfigDescription("How well a hand holds the breast when it moves along the skin. 0: it slides over the skin. 1: the breast is carried along.", new AcceptableValueRange<float>(0f, 1f)));
            _spring = c.Bind("Debug", "Breast spring", 0.046f, new ConfigDescription("Tuning: how strongly the breast physics pull back per unit of movement (measured for the game's physics). Leave it unless asked.", new AcceptableValueRange<float>(0.001f, 1f)));
            _forceSpeed = c.Bind("Debug", "Force speed", 3f, new ConfigDescription("Tuning: how fast the breast follows a press, per second. Low (0.5): calm and slow. High (30): immediate, can jitter.", new AcceptableValueRange<float>(0.5f, 30f)));
            _press = c.Bind(BreastSection, "Press speed", 30f, new ConfigDescription("How fast the skin follows when something presses in, per second. 1: slow, the dent forms over a few seconds. 60: at once.", new AcceptableValueRange<float>(1f, 60f)));
            _release = c.Bind(BreastSection, "Release speed", 8f, new ConfigDescription("How fast the skin springs back when the pressure goes, per second. 1: slow, a lingering dent. 60: at once.", new AcceptableValueRange<float>(1f, 60f)));
            _db = c.Bind("Colliders", "DynamicBone colliders", true, "Things with DynamicBone colliders press the breasts: hair, accessories, other characters' bodies.");
            _unity = c.Bind("Colliders", "Unity colliders", true, "Unity colliders press the breasts: items and their hit shapes (sphere, capsule, box, mesh).");
            _fingers = c.Bind("Colliders", "Finger capsules", true, "Every character's fingers and palms press the breasts, as capsules fitted to each finger.");
            _arms = c.Bind("Colliders", "Fitted arm capsules", true, "Every character's arms press as capsules fitted to the upper arm, forearm and hand, and another character's breasts and butt as spheres fitted to them (both bodies dent, each by half). Off: the characters' own colliders, which are often far too thick.");
            _sleeves = c.Bind("Colliders", "Sleeves and gloves", true, "On: a sleeve or glove makes the fitted arm capsules thicker by how far it lies out from the arm (at most 20 mm), so the breast is pressed by the fabric's surface and does not sink into it. Off: the bare arm presses; a sleeve or glove may sink into the breast.");
            _fingerRadius = c.Bind("Colliders", "Finger radius mm", 9f, new ConfigDescription("Largest finger thickness (radius). Fingers are measured from the mesh; this caps them. 3 mm: thin. 20 mm: thick.", new AcceptableValueRange<float>(3f, 20f)));
            _meshCap = c.Bind("Colliders", "Mesh collider vertex cap", 400, new ConfigDescription("Work per mesh collider and frame (vertex tests). 0: mesh colliders are ignored. Higher: more exact, slower.", new AcceptableValueRange<int>(0, 5000)));
            _legsPress = c.Bind("Colliders", "Legs press each other", true, "A character's own legs press her other thigh (crossed legs, thighs together), as capsules fitted to thigh and lower leg. A still pose costs nothing extra: after a second without movement BustSquish rests.");
            _area[0] = AreaEntries(c, "Butt", 0.35f, 0f, 80f, 30f, 12f, 0.3f);
            _area[1] = AreaEntries(c, "Thighs", 1f, 0.1f, 35f, 30f, 12f, -1f);
            _presetForNewArea[0] = c.Bind("Butt", PresetForNewKey, "", "Butt preset a character gets when it is added to the scene (or loaded from a card) without one of its own. Empty: none, it uses these global settings. Characters in a loaded scene keep what the scene saved.");
            _presetForNewArea[1] = c.Bind("Thighs", PresetForNewKey, "", "Thigh preset a character gets when it is added to the scene (or loaded from a card) without one of its own. Empty: none, it uses these global settings. Characters in a loaded scene keep what the scene saved.");
            _debugDraw = c.Bind("Debug", "Draw region and colliders", false, "Shows the breast region and the colliders in reach as lines (for checking).");
            _presetForNew = c.Bind(BreastSection, PresetForNewKey, "", "Breast preset a character gets when it is added to the scene (or loaded from a card) without one of its own. Empty: none, it uses these global settings. Characters in a loaded scene keep what the scene saved.");
            _skinNet = c.Bind("General", "Skin net", true, "On (recommended): the skin is solved as one net (what presses pushes it, its edges hold it together) and the breasts give way by their root bones. Off: the older per-point solver, the breasts give way by their physics; a garment's Hold and Finger gap and its stiffness against giving way have no effect there.");
            MoveOldSections(c);
            MovePresetForNew(c);
        }

        public const string PresetForNewKey = "Preset for new characters";

        /// <summary>The breasts' shape and timing; before 0.3.0 the sections "Shape" and "Timing".</summary>
        public const string BreastSection = "Breasts";

        /// <summary>A config from before 0.3.0: takes the values of "Shape" and "Timing" into "Breasts" and drops the old
        /// sections (once; the file has no [Shape] afterwards).</summary>
        private void MoveOldSections(ConfigFile c)
        {
            string text;
            try { text = System.IO.File.Exists(c.ConfigFilePath) ? System.IO.File.ReadAllText(c.ConfigFilePath) : ""; }
            catch { return; }
            bool shape = text.Contains("[Shape]"), timing = text.Contains("[Timing]");
            if (!shape && !timing) return;
            bool save = c.SaveOnConfigSet;
            c.SaveOnConfigSet = false;
            foreach (var e in new[] { _softness, _bulge, _skin, _maxDepth, _chestDent, _giveWay, _grip })
                if (shape) Move(c, "Shape", e);
            foreach (var e in new[] { _press, _release })
                if (timing) Move(c, "Timing", e);
            c.SaveOnConfigSet = save;
            c.Save();
            Plugin.Log.LogInfo("settings: Shape and Timing moved to " + BreastSection);
        }

        /// <summary>A config from before 0.3.3: the breasts' preset for new characters was in General; takes it into the
        /// Breasts section (once; General has no such entry afterwards).</summary>
        private void MovePresetForNew(ConfigFile c)
        {
            string text;
            try { text = System.IO.File.Exists(c.ConfigFilePath) ? System.IO.File.ReadAllText(c.ConfigFilePath) : ""; }
            catch { return; }
            if (!InSection(text, "General", PresetForNewKey)) return;
            var old = c.Bind("General", PresetForNewKey, "");
            bool save = c.SaveOnConfigSet;
            c.SaveOnConfigSet = false;
            if (_presetForNew.Value.Length == 0) _presetForNew.Value = old.Value;
            c.Remove(old.Definition);
            c.SaveOnConfigSet = save;
            c.Save();
            Plugin.Log.LogInfo("settings: Preset for new characters moved to " + BreastSection);
        }

        /// <summary>Whether a config file's text has <paramref name="key"/> in <paramref name="section"/>.</summary>
        internal static bool InSection(string text, string section, string key)
        {
            text = text.Replace("\r\n", "\n");
            int at = text.IndexOf("[" + section + "]\n", System.StringComparison.Ordinal);
            if (at < 0) return false;
            int end = text.IndexOf("\n[", at + 1, System.StringComparison.Ordinal);
            string body = end < 0 ? text.Substring(at) : text.Substring(at, end - at);
            return body.Contains("\n" + key + " =");
        }

        private static void Move(ConfigFile c, string oldSection, ConfigEntry<float> to)
        {
            var old = c.Bind(oldSection, to.Definition.Key, (float)to.DefaultValue);
            to.Value = old.Value;
            c.Remove(old.Definition);
        }

        private static ConfigEntry<float>[] AreaEntries(ConfigFile c, string area, float soft, float bulge, float depth, float press, float release, float giveWay)
        {
            string what = area.ToLowerInvariant();
            var list = new System.Collections.Generic.List<ConfigEntry<float>>
            {
                c.Bind(area, "Softness", soft, new ConfigDescription($"How far a dent in the {what} spreads around what presses. 0: sharp. 1: wide and soft.", new AcceptableValueRange<float>(0f, 1f))),
                c.Bind(area, "Bulge share", bulge, new ConfigDescription($"How much of the volume pushed into the {what} bulges out beside the dent. 0: none. 1: all of it.", new AcceptableValueRange<float>(0f, 1f))),
                c.Bind(area, "Max depth mm", depth, new ConfigDescription($"Deepest anything may push the {what} in.", new AcceptableValueRange<float>(5f, 120f))),
                c.Bind(area, "Press speed", press, new ConfigDescription("How fast the skin follows a press, per second. 1: slow. 60: at once.", new AcceptableValueRange<float>(1f, 60f))),
                c.Bind(area, "Release speed", release, new ConfigDescription("How fast the skin springs back, per second. 1: slow, a lingering dent. 60: at once.", new AcceptableValueRange<float>(1f, 60f))),
            };
            if (giveWay >= 0f)
                list.Add(c.Bind(area, "Give way", giveWay, new ConfigDescription($"How readily the {what} moves away as a whole from what presses it. 0: it only dents. 1: it moves away as far as it can.", new AcceptableValueRange<float>(0f, 1f))));
            return list.ToArray();
        }

        public bool LegsPressEachOther => _legsPress.Value;

        /// <summary>The solve values of an area: the breasts' are the global shape (see <see cref="Global"/>); the butt's
        /// and thighs' come from their own config sections, with the global skin thickness.</summary>
        public BreastShape Area(Core.AreaKind kind)
        {
            if (kind == Core.AreaKind.Breasts) return Global();
            var e = _area[kind == Core.AreaKind.Butt ? 0 : 1];
            return new BreastShape
            {
                On = true, Softness = e[0].Value, BulgeShare = e[1].Value, SkinMm = _skin.Value, MaxDepthMm = e[2].Value,
                PressSpeed = e[3].Value, ReleaseSpeed = e[4].Value, GiveWay = e.Length > 5 ? e[5].Value : 0f,
            };
        }

        /// <summary>The config entries of an area's values, in the order of <see cref="BreastShape.Fields"/> (their names,
        /// ranges and descriptions label the character's own sliders).</summary>
        public ConfigEntry<float>[] Entries(Core.AreaKind kind) =>
            kind == Core.AreaKind.Breasts ? new[] { _softness, _bulge, _skin, _maxDepth, _chestDent, _giveWay, _grip, _press, _release }
            : _area[kind == Core.AreaKind.Butt ? 0 : 1];

        /// <summary>Sets the global config values of an area (those it uses; on/off aside) to <paramref name="s"/>'s, saved once.</summary>
        public void SetGlobal(Core.AreaKind kind, in BreastShape s, ConfigFile c)
        {
            var entries = Entries(kind);
            var fields = BreastShape.Fields(kind);
            bool save = c.SaveOnConfigSet;
            c.SaveOnConfigSet = false;
            try { for (int i = 0; i < fields.Length; i++) entries[i].Value = s.Get(fields[i]); }
            finally { c.SaveOnConfigSet = save; }
            c.Save();
        }

        /// <summary>The config entry of an area's preset for new characters.</summary>
        public ConfigEntry<string> PresetForNewEntry(Core.AreaKind kind) =>
            kind == Core.AreaKind.Breasts ? _presetForNew : _presetForNewArea[kind == Core.AreaKind.Butt ? 0 : 1];

        /// <summary>The preset of <paramref name="kind"/> a character added without one gets ("" or unknown: none).</summary>
        public string PresetForNewOf(Core.AreaKind kind) =>
            kind == Core.AreaKind.Breasts ? _presetForNew.Value : _presetForNewArea[kind == Core.AreaKind.Butt ? 0 : 1].Value;

        public bool Enabled => _enabled.Value;
        /// <summary>Dev: switch the plugin like the config entry does.</summary>
        public void SetEnabled(bool on) => _enabled.Value = on;
        public bool SkipCovered => _skipCovered.Value;
        public bool IgnoreChestPosing => _ignoreChest.Value;
        public event System.Action? IgnoreChestPosingChanged;
        public float FrameBudgetMs => _budget.Value;
        public bool UseDynamicBoneColliders => _db.Value;
        public bool UseUnityColliders => _unity.Value;
        public bool UseFingerCapsules => _fingers.Value;
        public bool UseFittedArms => _arms.Value;
        public bool Sleeves => _sleeves.Value;
        public float FingerRadius => _fingerRadius.Value * Mm;
        public int MeshColliderBudget => _meshCap.Value;
        public bool DebugDraw => _debugDraw.Value;
        public bool SkinNet => _skinNet.Value;
        /// <summary>Breast preset for a character added without one ("" or unknown: none).</summary>
        public string PresetForNew { get => _presetForNew.Value; set => _presetForNew.Value = value ?? ""; }
        public float GiveWay => _giveWay.Value;
        /// <summary>Deepest the chest skin dents (world units), see <see cref="Core.ChestLimit"/>.</summary>
        public float MaxChestDent => _chestDent.Value * Mm;
        public float BreastSpring => _spring.Value;
        public float ForceSpeed => _forceSpeed.Value;
        public float Grip => _grip.Value;

        public SquishParams Params
        {
            get { Fill(_params, Global()); return _params; }
        }

        /// <summary>The config's Shape and Timing values, for characters without a preset of their own.</summary>
        public BreastShape Global() => new BreastShape
        {
            On = true, Softness = _softness.Value, BulgeShare = _bulge.Value, SkinMm = _skin.Value, MaxDepthMm = _maxDepth.Value,
            ChestDentMm = _chestDent.Value, GiveWay = _giveWay.Value, Grip = _grip.Value, PressSpeed = _press.Value,
            ReleaseSpeed = _release.Value,
        };

        /// <summary>Solver settings from a shape (mm to world units).</summary>
        public static void Fill(SquishParams p, in BreastShape s)
        {
            p.Softness = s.Softness;
            p.BulgeShare = s.BulgeShare;
            p.Skin = s.SkinMm * Mm;
            p.MaxDepth = s.MaxDepthMm * Mm;
            p.PressSpeed = s.PressSpeed;
            p.ReleaseSpeed = s.ReleaseSpeed;
        }

        /// <summary>Breast and garment presets (shipped and the user's, BepInEx/config/BustSquish.presets.tsv).</summary>
        public PresetStore Presets { get; private set; } = new PresetStore();
        private static string PresetsPath => System.IO.Path.Combine(BepInEx.Paths.ConfigPath, "BustSquish.presets.tsv");

        public void LoadPresets()
        {
            try
            {
                if (System.IO.File.Exists(PresetsPath)) Presets = PresetStore.Load(System.IO.File.ReadAllText(PresetsPath, System.Text.Encoding.UTF8));
            }
            catch (System.Exception e) { Plugin.Log.LogWarning("Could not read " + PresetsPath + ": " + e.Message); }
        }

        public void SavePresets()
        {
            try { System.IO.File.WriteAllText(PresetsPath, Presets.Save(), new System.Text.UTF8Encoding(false)); }
            catch (System.Exception e) { Plugin.Log.LogWarning("Could not write " + PresetsPath + ": " + e.Message); }
        }
    }
}
