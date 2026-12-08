# BustSquish clothing (Plus) and settings window — implementation plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Clothing over the breasts follows the dent and give-way, free-hanging fabric is pushed by hands, fingers
rest on the fabric, every garment has user-set stiffness / finger gap / ignore, all set in a toolbar window.

**Architecture:** Approach A+: garment vertices near the breast are bound at rest to the body region (nearest skin
points + height) and take the skin's eased offsets, faded by height; then each bound vertex is pushed out of the
frame's collider shapes, never below skin + gap, and the push is smoothed over the garment's edges. Garment meshes
are written like the body (`BodyMesh`, in place or clone). The skin solve gets a per-group extra gap; stiffness raises
the give-way and scales the dent. Pure math lives in `Core/Plus` (unit tested), game glue in `Unity/Plus`, all under
the Plus edition; the settings window is in both editions.

**Tech Stack:** C# net472, BepInEx 5, HarmonyX, KKAPI (HS2API 1.46.1), Unity 2018.4 IMGUI, xUnit.

**Spec:** `docs/superpowers/specs/2026-12-06-bustsquish-clothing-design.md`

## Global Constraints

- Branch `feat/clothing` (off `feat/editions`). Merge only with the user's explicit OK.
- Plus-only code: only in folders named `Plus` (namespace `BustSquish.Plus`) or under `#if PLUS`.
  `scripts/build-editions.ps1` must pass (Free DLL without `BustSquish.Plus`).
- Units: world 1 unit = 100 mm (MaxMove 0.3 = 30 mm). Constants below are world units unless "mm".
- Never leave Graphics settings changed; never modify the user's cards/outfits; Studio is started/quit only via
  the dev harness when it is not running, quit only via the `quit` dev job; leave Studio running after the last test.
- Communicate with the user in German. Commits end with the two attribution lines from the session.
- Full suite: `dotnet test tests/BustSquish.Tests` (all green before every commit).
- Starting values (spec): reach 0.4 (40 mm), full follow up to height 0.05 (5 mm), smoothing radius 0.15 (15 mm),
  covered = garment vertex within 0.05 of the skin; defaults slot 2: stiffness 0.6, gap 1.5 mm; other slots:
  stiffness 0.1, gap 2 mm.

## Review Focus

1. A garment vertex must never end up behind the (dented) skin, also when the skin was pushed in deeper than the
   garment's height (finger deep in the breast, tight top).
2. "Ignore" and a garment far from the breast (skirt, shoes) must stay byte-identical: never bound, never written.
3. Outfit change / clothes state change / coordinate load while dented: old garment meshes restored, new ones bound
   fresh, no clone left on the renderer of a garment no longer worn.
4. A garment mesh shared by two characters (same item on both) is written into a clone, never in place.
5. Free build: no clothing tab, "Skip covered breasts" default true and behaving as today.

---

### Task 1: Per-group extra gap in the skin solve

**Files:**
- Modify: `src/BustSquish/Core/SkinSolver.cs` (field + use in `Collide`, incl. the `Touch` test)
- Test: `tests/BustSquish.Tests/SkinSolverTests.cs`

**Interfaces:**
- Produces: `public float[]? ExtraGap` on `SkinSolver` (per topology group, world units, null = none). Collide uses
  `skin + ExtraGap[g]` for group g. `Arrive` keeps the base skin.

- [ ] **Step 1: Failing test** `ExtraGap_KeepsSkinFartherFromCollider`: same setup as an existing sphere-press test
  in SkinSolverTests; solve once with `ExtraGap = null`, once with every group 0.02; assert the deepest offset into
  the sphere is ≥ 0.015 shallower with the gap (measure the pressed group's distance to the sphere centre:
  ≥ radius + p.Skin + 0.02 − 0.002).
- [ ] **Step 2:** Run `dotnet test tests/BustSquish.Tests --filter ExtraGap` → FAIL (no member `ExtraGap`).
- [ ] **Step 3:** Implement.
- [ ] **Step 4:** Run the filter → PASS; full suite → green.
- [ ] **Step 5:** Commit `Skin solve: per-group extra gap`.

### Task 2: Garment binding (follow the skin)

**Files:**
- Create: `src/BustSquish/Core/Plus/GarmentBinding.cs` (namespace `BustSquish.Plus`)
- Test: `tests/BustSquish.Tests/GarmentBindingTests.cs`

**Interfaces:**
- Produces:
  - `public sealed class GarmentBinding`
  - `public static GarmentBinding Bind(Vector3[] garmentPos, Vector3[] skinPos, Vector3[] skinNrm, float reach)`:
    world positions at rest of the candidate garment vertices and of the body region (with outward normals).
    Per garment vertex: up to 3 nearest skin vertices (inverse-distance weights summing to 1) and
    `Height` = signed distance along the weighted normal; vertices with nearest distance > reach are unbound.
  - `public int Count` (candidates), `public bool IsBound(int i)`, `public float Height(int i)`,
    `public int[] Skin(int i)` / weights as needed by later tasks.
  - `public void Follow(Vector3[] skinOffset, Vector3[] outOffset)`: weighted skin offset × `Fade(height)`;
    unbound → zero.
  - `public static float Fade(float height)`: 1 for height ≤ 0.05, smoothstep down to 0 at 0.4, 0 beyond.
  - `public void Covered(bool[] outPerSkinVertex)`: per skin vertex, true when some bound garment vertex with
    height ≤ 0.05 has it among its skin vertices (used for the gap and stiffness in Task 6).
  - `public void SkinUnder(int i, Vector3[] skinPos, Vector3[] skinNrm, out Vector3 point, out Vector3 normal)`:
    the weighted (current, dented) skin point and normalised normal under garment vertex i (for Task 3's clamp).
- Uses a simple uniform grid (cell 0.1) for the nearest search; O(n) build.

- [ ] **Step 1: Failing tests:**
  - `OnTheSkin_FollowsFully`: flat skin grid (z = 0, normals +z, 11×11 at 0.1 spacing); garment point at
    (0.5, 0.5, 0.02); skin offsets all (0, 0, −0.1) → follow offset (0, 0, −0.1) ± 1e-4.
  - `HighAbove_FollowsFaded`: garment point at height 0.2 → follow z between −0.1×Fade(0.2) ± 1e-3, Fade(0.2) in (0,1).
  - `BeyondReach_Unbound`: height 0.5 → `IsBound` false, offset zero.
  - `Weights_BetweenTwoSkinPoints`: skin offset only on one vertex: garment point halfway between two vertices gets
    a partial offset (strictly between 0 and full).
  - `Covered_MarksSkinUnderTightFabric`: point at height 0.02 marks its nearest skin vertex; point at 0.2 marks none.
- [ ] **Step 2:** Run `--filter GarmentBinding` → FAIL (missing type).
- [ ] **Step 3:** Implement.
- [ ] **Step 4:** PASS, full suite green.
- [ ] **Step 5:** Commit `Plus: garment binding follows the skin, faded by height`.

### Task 3: Garment collision with smoothing

**Files:**
- Create: `src/BustSquish/Core/Plus/GarmentCollide.cs`
- Test: `tests/BustSquish.Tests/GarmentCollideTests.cs`

**Interfaces:**
- Consumes: `Shape.Push(Vector3 p, float skin, out Vector3 target)` (Core/Shapes.cs).
- Produces: `public sealed class GarmentCollide`
  - ctor `GarmentCollide(int count, int[] edgesA, int[] edgesB)` (garment edges between candidate vertices).
  - `public int Collide(Vector3[] pos, Vector3[] skinUnder, Vector3[] skinNrm, bool[] bound, float gap,
    IReadOnlyList<Shape> shapes, float smoothRadius, Vector3[] outPush)`: `pos` = garment vertex after Follow,
    `skinUnder` = the weighted dented skin point under it, `skinNrm` its normal. For each bound vertex inside a shape
    the push to the shape's surface (`Push(p, 0, ...)`); then the result is clamped so that
    `dot(pos + push − skinUnder, skinNrm) ≥ gap`; then neighbours within `smoothRadius` (edge-graph distance) take
    the push faded linearly to 0 at the radius (max of own and carried push by length, same clamp). Returns the number
    of vertices pushed directly.
- [ ] **Step 1: Failing tests:**
  - `InsideCapsule_PushedOut`: one vertex inside a capsule above the skin → after push it is on the capsule surface
    (distance to axis = radius ± 1e-4).
  - `NeverBelowSkinPlusGap`: capsule pushes the vertex towards the skin → final height = gap ± 1e-4 (not below).
  - `Neighbours_CarriedSmoothly`: a line of 11 vertices 0.02 apart, middle one pushed 0.05 → neighbours pushed less
    with distance, 0 beyond 0.15, monotonic.
  - `Unbound_Untouched`: unbound vertex inside the capsule → push zero.
- [ ] **Step 2:** FAIL. **Step 3:** implement. **Step 4:** PASS + suite. **Step 5:** Commit
  `Plus: garments pushed by colliders, never below the skin`.

### Task 4: Stiffness

**Files:**
- Create: `src/BustSquish/Core/Plus/Stiffness.cs`
- Test: `tests/BustSquish.Tests/StiffnessTests.cs`

**Interfaces:**
- Produces: `public static class Stiffness`
  - `public static float GiveWay(float giveWay, float stiffness)` = `giveWay + s × (MaxGiveWay − giveWay)` with
    `MaxGiveWay = 0.97f`, s clamped 0..1; s = 0 → unchanged.
  - `public static float DentScale(float stiffness)` = `1 − s`.
- [ ] Tests `Zero_IsNude` (GiveWay(0.8,0)=0.8, DentScale(0)=1), `One_AllGiveWay` (GiveWay(0.8,1)=0.97,
  DentScale(1)=0), `Monotonic`. FAIL → implement → PASS → commit `Plus: stiffness splits dent and give-way`.

### Task 5: Garment settings store

**Files:**
- Create: `src/BustSquish/Core/Plus/GarmentSettings.cs`
- Test: `tests/BustSquish.Tests/GarmentSettingsTests.cs`

**Interfaces:**
- Produces:
  - `public struct GarmentSetting { public float Stiffness; public float GapMm; public bool Ignore; public string Name; }`
  - `public sealed class GarmentSettings`: `Get(int slot, int id)` (stored or default by slot),
    `Set(int slot, int id, GarmentSetting)`, `Reset(int slot, int id)`, `bool Has(int slot, int id)`,
    `string Save()` / `static GarmentSettings Load(string text)`.
  - `public static GarmentSetting Default(int slot)`: slot 2 → (0.6, 1.5, false); others → (0.1, 2, false).
- Format (ruling: no JSON library in net472 without extra dependencies): one line per garment,
  tab-separated `slot<TAB>id<TAB>stiffness<TAB>gapMm<TAB>ignore(0/1)<TAB>name`, invariant culture, `#` comments.
  File `BepInEx/config/BustSquish.clothing.tsv` (the spec's `.json` becomes `.tsv`; tell the user).
- [ ] Tests: `Unknown_GivesSlotDefault`, `SetGet_RoundTripsThroughText` (incl. a name with spaces and a comma
  decimal culture set on the thread), `Reset_BackToDefault`, `Load_IgnoresBadLines`. FAIL → implement → PASS →
  commit `Plus: per-garment settings store`.

### Task 6: Garment meshes in game

**Files:**
- Modify: `src/BustSquish/Unity/BodyMesh.cs`: second factory for a vertex subset
- Create: `src/BustSquish/Unity/Plus/Garments.cs` (per character: find, bind, follow, collide, write, restore)
- Modify: `src/BustSquish/Unity/SquishController.cs` (`#if PLUS` hooks), `src/BustSquish/Unity/Settings.cs`

**Interfaces:**
- `BodyMesh.TryCreatePart(SkinnedMeshRenderer smr, Func<string, bool> boneCounts, out string error)`: like
  `TryCreate`, but the "region" is every vertex with weight > 0 on a bone whose name passes `boneCounts`
  (garments: `cf_J_Mune*`, `cf_J_Spine02`, `cf_J_Spine03`); `Region.Mask` = 1, `Side` by L/R weight, as the body.
  Same in-place/clone rule (`SharedWithOthers`).
- `internal sealed class Garments` (namespace `BustSquish.Plus`):
  - `Rebuild(ChaControl cha, BodyMesh body, Vector3[] skinPos, Vector3[] skinNrm)`: restores and drops old garment
    meshes; for each slot's active `SkinnedMeshRenderer` under `cha.objClothes[slot]` without a `Cloth` component and
    not ignored: `TryCreatePart`, skin at rest, `GarmentBinding.Bind(..., reach 0.4)`; drop parts with no bound vertex.
  - `NeedsRebuild(ChaControl cha)`: renderer set / meshes / clothes state / coordinate ids changed.
  - `Apply(Vector3[] skinCurrentOffsets, Vector3[] skinPos, Vector3[] skinNrm, IReadOnlyList<Shape> shapes)`:
    per garment: `Skin`, `Follow`, `Collide` (gap from its setting, mm → world /100), `Write`.
  - `ExtraGapPerGroup(RegionTopology topo, float[] outGap)`: outermost covering garment's gap (largest height wins
    when several cover).
  - `StiffnessPerSide(out float left, out float right)`: highest stiffness of garments covering each side.
  - `Restore()`.
- Controller (`#if PLUS`): rebuild garments in `Build`/`Rebind` and when `NeedsRebuild`; before the solve set
  `_net.ExtraGap`; use `Stiffness.GiveWay` per side in `UpdateMove` (BreastMove.Targets gets per-side give-way:
  add an overload `Targets(..., float giveWayL, float giveWayR, ...)`), scale `_target` per side by `DentScale`
  before easing; after `body.Write` call `Apply`; on `body.Restore` and `Release` call `garments.Restore()`.
  The `Covered` early-out applies only in Free or when `SkipCovered` is on.
- Settings: `SkipCovered` default `#if PLUS false #else true`.
- [ ] **Step 1:** Implement (Unity glue; covered by Tasks 1–5 tests and in-game checks in Task 9).
- [ ] **Step 2:** `powershell -File scripts/build-editions.ps1` → both built, Free check passes; full suite green.
- [ ] **Step 3:** Commit `Plus: garments follow, collide and are written`.

### Task 7: Settings window (both editions) and clothing tab (Plus)

**Files:**
- Create: `src/BustSquish/Unity/SettingsWindow.cs`, `src/BustSquish/Unity/Plus/ClothingTab.cs`
- Modify: `src/BustSquish/Plugin.cs`, `src/BustSquish/Unity/Settings.cs` (expose its `ConfigEntry`s as a list)

**Interfaces:**
- `SettingsWindow : MonoBehaviour`: KKAPI `SimpleToolbarToggle` ("Bust squish" tooltip, icon drawn at runtime:
  32×32 texture with "BS"), IMGUI window (id from GUID hash), draggable, position kept in config
  (`Window/Position`). Tab "Settings": every `ConfigEntry` of `Settings` grouped by section: bool → toggle, float
  with `AcceptableValueRange` → slider + value field, int → field. Tabs from `public static List<(string, Action)>
  ExtraTabs`.
- `ClothingTab` (Plus) registers itself in `ExtraTabs` from `Plugin.Awake` under `#if PLUS`: rows for the selected
  character's garments (name, slot, Stiffness slider, Finger gap mm slider 0–20, Ignore toggle, "Default" button);
  every change: `GarmentSettings.Set`, save file, mark the controller dirty (rebuild when Ignore changes).
- [ ] Build both editions, suite green, commit `Settings window; clothing tab in Plus`.

### Task 8: Dev commands

**Files:** Modify `src/BustSquish/Unity/DevCommands.cs` (coord under no flag; `clothes` under `#if PLUS`).
- `coord <file>`: `OCIChar.LoadClothesFile(Path.Combine(UserData.Path, "coordinate/female/" + file))` on the first
  female; returns the file and the worn item ids per slot.
- `clothes`: per garment in play: slot, id, name, candidates, bound, pushed last frame, deepest push mm, setting.
- [ ] Build, commit `Dev: coord, clothes`.

### Task 9: In-game verification and README

- [ ] Build Plus, restart Studio via the scratchpad `restart.sh`.
- [ ] For each outfit `Luna_Clark_Uniform_01/03/04/06`, `Luna_Clark_Party`, `Luna_Clark_Casual`
  (`.png.wbrename.raw`): `coord`, then `pose Promo/2.png` and `pose Promo/7.png`; `clothes`, `timing`, a
  `capture` close-up per case. Check the Review Focus items; fabric never behind skin (visual + `clothes` deepest
  push), strings carried by the hand, fingers resting on tight fabric.
- [ ] `timing` clothed vs nude in the same pose: report the difference.
- [ ] Free build in game once: no clothing tab, covered breasts skipped as before.
- [ ] Window in the Pose Browser's Glass look (added 2026-12-08 by the user): take the Pose Browser's IMGUI kit
  approach and its Glass tokens (`PoseBrowser/src/PoseBrowser/Ui/Style/StylePresets.cs`: window 1E2433 @0.72, panel
  white @0.06, card white @0.09, field white @0.08, border white @0.12, text EEF1F7, dim AEB6C6, accent E0A040,
  radii window 16 / panel 14 / card 12, pad 8, row 24, font 12): rounded translucent window, section cards, own
  slider/toggle/button drawing; both editions.
- [ ] Every option in the window has a tooltip (added 2026-12-08 by the user): what it does and what its range
  means (ends of the slider, units); shown on hover like the Pose Browser's `Kit/Tooltip.cs`.
- [ ] README: clothing section (Plus), window, the settings file, limits (no folds/stretch), hold, chest dent
  limit. Commit.
- [ ] Report to the user in German with captures; leave Studio running, Plus installed, Enabled on.
