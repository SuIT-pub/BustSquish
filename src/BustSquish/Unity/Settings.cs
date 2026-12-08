using BepInEx.Configuration;
using BustSquish.Core;

namespace BustSquish.Unity
{
    /// <summary>BepInEx config, read live every frame (lengths in the file are mm, internally world units ≈ 10/m).</summary>
    internal sealed class Settings
    {
        private const float Mm = 0.01f;

        private readonly ConfigEntry<bool> _enabled, _db, _unity, _fingers, _arms, _debugDraw, _skipCovered, _skinNet, _ignoreChest;
        private readonly ConfigEntry<float> _budget, _giveWay, _spring, _forceSpeed, _grip;
        private readonly ConfigEntry<float> _softness, _bulge, _skin, _maxDepth, _chestDent, _press, _release, _fingerRadius;
        private readonly ConfigEntry<int> _meshCap;
        private readonly SquishParams _params = new SquishParams();

        public Settings(ConfigFile c)
        {
            _enabled = c.Bind("General", "Enabled", true, "Master switch for all characters.");
#if PLUS
            _skipCovered = c.Bind("General", "Skip covered breasts", false, "Do nothing while a top or bra covers the breasts (off: the clothing takes part, set per garment in the window).");
#else
            _skipCovered = c.Bind("General", "Skip covered breasts", true, "Do nothing while a top or bra covers the breasts (this edition squishes the nude body only).");
#endif
            _ignoreChest = c.Bind("General", "Ignore chest posing", false, "Studio's breast posing (FK on the breasts) has no effect: the breasts keep their physics and give way, whatever the FK toggle says.");
            _ignoreChest.SettingChanged += (_, __) => IgnoreChestPosingChanged?.Invoke();
            _budget = c.Bind("General", "Frame budget ms", 4f, new ConfigDescription("Time all characters together may use per frame; characters over budget wait a few frames (at most 15).", new AcceptableValueRange<float>(0.5f, 50f)));
            _softness = c.Bind("Shape", "Softness", 0.5f, new ConfigDescription("How far a dent spreads around the contact.", new AcceptableValueRange<float>(0f, 1f)));
            _bulge = c.Bind("Shape", "Bulge share", 0.5f, new ConfigDescription("Share of the pushed-in volume that bulges out around the contact (0 = the breast only compresses).", new AcceptableValueRange<float>(0f, 1f)));
            _skin = c.Bind("Shape", "Skin thickness mm", 0f, new ConfigDescription("Gap kept between skin and collider.", new AcceptableValueRange<float>(0f, 10f)));
            _maxDepth = c.Bind("Shape", "Max depth mm", 120f, new ConfigDescription("Deepest a contact may push the skin in.", new AcceptableValueRange<float>(5f, 120f)));
            _chestDent = c.Bind("Shape", "Max chest dent mm", 4f, new ConfigDescription("Deepest the skin over the ribcage (around and under the breast) dents; a breast can be pressed flat onto it, not deeper. An arm or hand pressed deeper sinks into the body: move it out a little.", new AcceptableValueRange<float>(0f, 60f)));
            _giveWay = c.Bind("Shape", "Give way", 0.8f, new ConfigDescription("How readily the whole breast moves away from what presses it (0 = it stays put and only dents).", new AcceptableValueRange<float>(0f, 1f)));
            _grip = c.Bind("Shape", "Grip", 0.5f, new ConfigDescription("How well what touches the breast holds it when it moves along the skin (0 = it slides off).", new AcceptableValueRange<float>(0f, 1f)));
            _spring = c.Bind("Debug", "Breast spring", 0.046f, new ConfigDescription("Breast physics force per unit of movement (measured; tuning).", new AcceptableValueRange<float>(0.001f, 1f)));
            _forceSpeed = c.Bind("Debug", "Force speed", 3f, new ConfigDescription("How fast the breast force follows the contact, per second (lower = calmer).", new AcceptableValueRange<float>(0.5f, 30f)));
            _press = c.Bind("Timing", "Press speed", 30f, new ConfigDescription("How fast the skin follows a pressing collider.", new AcceptableValueRange<float>(1f, 60f)));
            _release = c.Bind("Timing", "Release speed", 8f, new ConfigDescription("How fast the skin springs back.", new AcceptableValueRange<float>(1f, 60f)));
            _db = c.Bind("Colliders", "DynamicBone colliders", true, "Use DynamicBone colliders (hair, accessories, other characters).");
            _unity = c.Bind("Colliders", "Unity colliders", true, "Use Unity sphere/capsule/box/mesh colliders (items, hit colliders).");
            _fingers = c.Bind("Colliders", "Finger capsules", true, "Use capsules along every character's fingers and palm.");
            _arms = c.Bind("Colliders", "Fitted arm capsules", true, "Use capsules fitted to every character's upper arm, forearm and hand, instead of the character's own (often oversized) arm colliders.");
            _fingerRadius = c.Bind("Colliders", "Finger radius mm", 9f, new ConfigDescription("Radius of the finger capsules.", new AcceptableValueRange<float>(3f, 20f)));
            _meshCap = c.Bind("Colliders", "Mesh collider vertex cap", 400, new ConfigDescription("Vertex tests per mesh collider and frame (0 = ignore mesh colliders).", new AcceptableValueRange<int>(0, 5000)));
            _debugDraw = c.Bind("Debug", "Draw region and colliders", false, "Draw the breast region and the colliders in reach.");
            _skinNet = c.Bind("Experimental", "Skin net", false, "Solve the skin as one net (colliders push it out, its edges hold it together) instead of per point. Experimental.");
        }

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
        public float FingerRadius => _fingerRadius.Value * Mm;
        public int MeshColliderBudget => _meshCap.Value;
        public bool DebugDraw => _debugDraw.Value;
        public bool SkinNet => _skinNet.Value;
        public float GiveWay => _giveWay.Value;
        /// <summary>Deepest the chest skin dents (world units), see <see cref="Core.ChestLimit"/>.</summary>
        public float MaxChestDent => _chestDent.Value * Mm;
        public float BreastSpring => _spring.Value;
        public float ForceSpeed => _forceSpeed.Value;
        public float Grip => _grip.Value;

        public SquishParams Params
        {
            get
            {
                _params.Softness = _softness.Value;
                _params.BulgeShare = _bulge.Value;
                _params.Skin = _skin.Value * Mm;
                _params.MaxDepth = _maxDepth.Value * Mm;
                _params.PressSpeed = _press.Value;
                _params.ReleaseSpeed = _release.Value;
                return _params;
            }
        }
    }
}
