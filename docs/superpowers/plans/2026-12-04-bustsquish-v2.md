# BustSquish v2 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** The whole breast gives way to pressure through its own physics: the contact push per breast is fed into `DynamicBone_Ver02.Force`, and the v0.1 dent takes what is left. The own arms and hands get capsules fitted to the visible arm.

**Architecture:**
- The solver additionally reports each group's raw contact push, taken before the Max-depth limits.
- Core sums that push per side (area-weighted) and eases it into a force share.
- A small bookkeeping class layers that share onto whatever `Force` another plugin set.
- The Unity layer writes the share to the side's `DynamicBone_Ver02` after each solve and removes it when the contact ends or the character goes away.
- Arm, forearm and hand capsules are fitted from the body mesh in bind space and replace the owner's own arm and hand colliders for its own breasts.

**Tech Stack:** as v0.1 (net472, BepInEx 5.4.21, HS2API 1.46.1, HarmonyX, xunit 2.9.2).

**Spec:** `docs/superpowers/specs/2026-12-04-bustsquish-v2-design.md`

## Global Constraints

- Plugin version becomes `0.2.0`; GUID, name and process stay.
- Never take over `Force`: write only base + own share. If the current value is not the one we wrote last, that value is the new base (spec "Layering").
- The force push comes from contacts before the Max-depth limits (the `DepthScale` fade and clamps); the dent keeps them.
- No force while the side's breast physics is off (`DynamicBone_Ver02` missing, disabled, or `Weight == 0`): dent only.
- The share eases out and is removed when contact ends, the switch is off, the plugin is disabled, or the character is reloaded or destroyed.
- New settings: Shape > "Give way" (0..1, 0 = v0.1 behaviour), Colliders > "Fitted arm capsules" (default on).
- Lengths in world units (≈ 10 per metre), config in mm, as in v0.1.
- Studio rules from v0.1:
  - start or quit only my own instance;
  - quitting needs the confirmation (`quit` job);
  - leave Studio running after the last test.
- The user's current Studio scene (Luna in their pose) is saved by the user in Studio before the first restart. It is reloaded after each restart.
- Build: `dotnet build src/BustSquish -c Release`. Tests: `dotnet test tests/BustSquish.Tests -c Release`.
- Commit messages end with the session's Co-Authored-By and Claude-Session lines.

## Review Focus

1. **Character switched off, reloaded or deleted, or plugin disabled while pushing.**
   - Expected: that side's `Force` returns to its base value, with no leftover push.
   - Pinned by: Task 2 `ForceShare` tests and the Task 3 in-game check that reads `Force` back.
2. **A plugin (HS2PE) that writes `Force` every frame.**
   - Expected: its value survives, and the share does not accumulate.
   - Pinned by: Task 2 `ForeignWriteEveryFrame_NoAccumulation` and the Task 3 `force-foreign` dev command.
3. **Feedback loop at low frame rate or large dt** (the game runs at 10 FPS unfocused).
   - Expected: the breast settles without oscillating.
   - Pinned by: Task 2 easing tests and the Task 3 check with the game unfocused.
4. **Breast physics off.**
   - Expected: no force written, the dent works as in v0.1.
   - Pinned by: the Task 3 `physics off` check.
5. **Another character's hand pressing.**
   - Expected: the force goes to the breast owner's physics, never to the hand owner's.
   - Pinned by: the Task 3 two-character check (dup, moved, hand at the breast).

---

### Task 1: Raw contact push and push sum per side

**Files:**
- Modify: `src/BustSquish/Core/SquishSolver.cs`
- Create: `src/BustSquish/Core/BreastPush.cs`
- Test: `tests/BustSquish.Tests/BreastPushTests.cs`, `tests/BustSquish.Tests/SquishSolverTests.cs`

**Interfaces:**
- Consumes: `SquishSolver.Solve(...)`, `RegionTopology.Area` (per group), `RegionTopology.Rep` (group → first region vertex), `RegionResult.Side` (per region vertex, 0 = L, 1 = R).
- Produces:
  - `SquishSolver.RawPush` (`Vector3[]`, per group): the contact push from `DeepestPush` before `DepthScale` and the clamps. Zero where there is no contact. Valid after `Solve`.
  - `static class BreastPush { static void Sum(Vector3[] rawPushPerGroup, float[] areaPerGroup, byte[] sidePerGroup, out Vector3 left, out Vector3 right); }`: area-weighted sum (push × area), not an average, so more skin in contact means more force.
  - `static byte[] BreastPush.GroupSides(RegionTopology t, byte[] sidePerRegionVertex)`.

- [ ] **Step 1: Write the failing tests**
  - `Sum_SeparatesSides`: two groups L push (0,1,0) area 2, one group R push (1,0,0) area 3 → left (0,2,0), right (3,0,0).
  - `Sum_NoContact_Zero`.
  - `Solver_RawPush_NotLimitedByMaxDepth`: grid, `MaxDepth` 0.06, sphere 0.2 deep → `RawPush[center].magnitude` ≈ 0.2 (± 0.005), while the output offset there stays ≤ 0.06.
  - `Solver_RawPush_ZeroOutsideContact`.
- [ ] **Step 2: Run** `dotnet test tests/BustSquish.Tests -c Release` → FAIL (`BreastPush`/`RawPush` missing).
- [ ] **Step 3: Implement.**
  - In the contacts loop, store the push before `DepthScale` into `_raw[g]`, and clear it every solve.
  - `BreastPush.Sum` loops over the groups.
- [ ] **Step 4: Run** → PASS, whole suite green.
- [ ] **Step 5: Commit** `feat: raw contact push per group and push sum per breast`.

---

### Task 2: Force share (easing, limit, layering)

**Files:**
- Create: `src/BustSquish/Core/ForceShare.cs`
- Test: `tests/BustSquish.Tests/ForceShareTests.cs`

**Interfaces:**
- Produces:
  - `sealed class ForceShare`:
    - `Vector3 Share { get; }`
    - `void Ease(Vector3 target, float dt, float pressSpeed, float releaseSpeed, float maxMagnitude)`: the same exponential easing as `Easing.Step` (fast while growing, softer while shrinking). The target is clamped to `maxMagnitude` first. Snaps to zero below 1e-6.
    - `Vector3 Compose(Vector3 current)`: returns the value to write. The base is `current − lastShare` if `current == lastWritten`, otherwise `current`. Remembers base + `Share` as lastWritten.
    - `Vector3 Remove(Vector3 current)`: returns the base, computed the same way. Resets.
    - `bool Active` (share ≠ 0 or something written).

- [ ] **Step 1: Write the failing tests**
  - `Compose_AddsShareToForeignBase`: current (0,−0.01,0), share (0,0.002,0) → (0,−0.008,0).
  - `Compose_Twice_DoesNotAccumulate`: compose with the result as current again → same value.
  - `ForeignWriteBetween_IsKept`: compose; foreign writes (0.001,0,0); compose → (0.001,0,0) + share.
  - `ForeignWriteEveryFrame_NoAccumulation`: 100 frames, each with foreign (0,−0.01,0) then compose → always (0,−0.01,0) + share.
  - `Remove_RestoresBase`; `Remove_AfterForeignWrite_KeepsForeign`.
  - `Ease_ClampsToMax`.
  - `Ease_ReleaseSlowerThanPress`.
  - `Ease_LargeDt_NoOvershoot`: dt 0.1 at speed 30 never passes the target.
- [ ] **Step 2: Run** → FAIL. **Step 3: Implement.** **Step 4: Run** → PASS.
- [ ] **Step 5: Commit** `feat: force share with easing, limit and layering over foreign force`.

---

### Task 3: Breast gives way: force into the physics, in game

**Files:**
- Create: `src/BustSquish/Unity/BreastForce.cs`
- Modify: `src/BustSquish/Unity/SquishController.cs`, `src/BustSquish/Unity/Settings.cs`, `src/BustSquish/Unity/DevCommands.cs`, `src/BustSquish/Plugin.cs` (version 0.2.0)

**Interfaces:**
- Consumes: `SquishSolver.RawPush`, `BreastPush`, `ForceShare`, `ChaControl.GetDynamicBoneBustAndHip(ChaControlDefine.DynamicBoneKind.BreastL / BreastR)`, `DynamicBone_Ver02.Force`, `.Weight`, `.enabled`.
- Produces:
  - `sealed class BreastForce`, one per controller:
    - `void Update(ChaControl cha, Vector3 pushL, Vector3 pushR, float dt, Settings cfg)`: eases and writes both sides.
    - `void Release(ChaControl cha)`: removes the shares at once.
    - `Vector3 ShareL, ShareR`.
  - `Settings.GiveWay` (0..1, default from Step 3).
  - `Settings.ForceGain` (internal constant from Step 3; not a config entry).
  - Dev commands:
    - `force`: per side push, share, `Force`, and the nipple offset from its pose position.
    - `force-foreign <x y z>`: writes `Force` on the left side every frame until `force-foreign off`, emulating HS2PE.
    - `physics <on|off>`: the left breast's `DynamicBone_Ver02.enabled`.
    - `save-scene <name>` / `load-scene <name>`: under `UserData/Studio/scene/`.

- [ ] **Step 1: The user's scene.** The running build has no save command, and quitting loses the user's pose. So the user saves the scene once in Studio at the hand-off of this plan, before the first restart. After each restart, `load-scene` (or StudioLink `scene_load`) loads the newest scene file the user saved.
- [ ] **Step 2: Implement `BreastForce`.**
  - After `Solve`, the controller computes `BreastPush.Sum` (side per group cached at build).
  - Target share = push × `GiveWay` × `ForceGain`, `maxMagnitude` = the gain-scaled push of one Max depth over the whole breast.
  - When there is no contact, the target is 0 and the share eases out.
  - When the tick returns early (switch off, plugin off, covered), call `Release`. Also call it in `Release()` and `OnDestroy`.
  - Skip a side whose physics is off.
  - The still-scene skip must not stop the force easing: while `ShareL`/`ShareR` are not settled, the scene counts as changing.
- [ ] **Step 3: Measure in game and set the defaults.**
  - Scene: light scene, `probe sphere 30` from below the left breast (add a `below` direction to `probe`: offset along −Y from the nipple instead of outward).
  - `force`: tune `ForceGain` so that at `GiveWay` 0.5 the nipple lifts by about half the press depth, which means about 15 mm.
  - Check at about 50 FPS (focused) and about 10 FPS (unfocused): the lift differs by less than 30 %, and the breast settles with no visible oscillation.
  - Write the measured values into the ledger.
- [ ] **Step 4: In-game checks.** Expected results:
  - `probe sphere 30 below` lifts the breast.
  - `probe … side` (along +X/−X) pushes it sideways.
  - `probe off`: the breast springs back, and `force` shows the share at 0 and `Force` at its base.
  - `force-foreign 0 -0.01 0`, then a probe: the foreign value stays in `Force` during the probe and after release.
  - `physics off`: no share written, the dent as in v0.1.
  - `toggle off` while pushing: share removed at once.
  - `delete-last` on a pushed duplicate: no exception.
  - Two characters (`dup`, `move-last` so that the dup's hand reaches the first's breast): force lands on the first character only.
  - The user's pose: forearm across the breast. The breast is pushed aside and no edge is left where the forearm crosses (capture).
  - `timing`: contact cost and idle cost within the v0.1 limits (idle ≈ 0, contact within the frame budget).
- [ ] **Step 5: Run tests and commit** `feat: breast gives way through its physics (force share per side)`.

---

### Task 4: Fitted arm and hand capsules

**Files:**
- Create: `src/BustSquish/Core/CapsuleFit.cs`, `src/BustSquish/Unity/ArmCapsules.cs`
- Modify: `src/BustSquish/Core/ColliderFilter.cs`, `src/BustSquish/Unity/ColliderGather.cs`, `src/BustSquish/Unity/Settings.cs`
- Test: `tests/BustSquish.Tests/CapsuleFitTests.cs`, `tests/BustSquish.Tests/ShapesTests.cs` (filter cases)

**Interfaces:**
- Produces:
  - `static class CapsuleFit { static float Radius(Vector3 a, Vector3 b, IReadOnlyList<Vector3> points, float percentile = 0.4f); }`:
    - distance of each point to segment ab;
    - only points whose projection lies within the segment (t in 0.1..0.9) count;
    - returns the given percentile, so a little inside the skin;
    - returns 0 when fewer than 8 points count.
  - `static bool ColliderFilter.IsOwnArmOrHand(IReadOnlyList<string> namesFromColliderUp)`: true when the first limb match is on an arm or hand bone (`ArmUp|ArmLow|Elbo|Wrist|Hand|Thumb|Index|Middle|Ring|Little`), false for leg bones.
  - `ArmCapsules.Collect(ChaControl chara, Box3 area, ShapePool pool, List<Shape> into)`:
    - segments upper arm `cf_J_ArmUp00_x → cf_J_ArmLow01_x`, forearm `cf_J_ArmLow01_x → cf_J_Hand_x`, hand `cf_J_Hand_x → cf_J_Hand_Middle01_x`;
    - radii fitted once per character in bind space: vertices whose largest bone weight is on that segment's bones, and bone positions taken from the inverse bindposes;
    - cached per character, refit after `OnReload`.

- [ ] **Step 1: Write the failing tests**
  - `Radius_OfNoisyCylinder` (radius 0.3, ±0.01 noise, 400 points) → 0.29..0.30.
  - `Radius_IgnoresPointsBeyondEnds` (a cluster beyond b at distance 1.0 does not change it).
  - `Radius_TooFewPoints_Zero`.
  - `Filter_OwnArmCollider` (`HS2_Colliders_cf_J_ArmUp02_s_L` chain → true).
  - `Filter_OwnKnee_NotArm` (→ false).
- [ ] **Step 2: Run** → FAIL. **Step 3: Implement.**
  - `ColliderGather`: with "Fitted arm capsules" on, the owner's own colliders for which `IsOwnArmOrHand` holds are skipped, and `ArmCapsules.Collect` runs for every character, including the owner.
  - **Ruling at Step 5** on other characters' arm colliders.
- [ ] **Step 4: Run** → PASS.
- [ ] **Step 5: In game.** Expected results:
  - Debug draw in the user's pose (capture): the capsules lie on the upper arm, forearm and hand.
  - The side of the breast is no longer dented where no arm touches.
  - `fingers`-like `arms` dev command: radii in mm per segment are plausible, upper arm about 30–45 mm.
  - Look at a second character's own arm colliders against its arm. If they are just as oversized, skip them in favour of the fitted capsules, and record that ruling in the ledger.
- [ ] **Step 6: Commit** `feat: arm and hand capsules fitted to the body mesh`.

---

### Task 5: Hand-over

**Files:**
- Modify: `README.md` (Give way, Fitted arm capsules, how the breast gives way, limit: physics off → dent only)

- [ ] **Step 1:** Settings at their defaults, probe off, debug off. Captures of the user's pose with v2 on, and of `Give way` 0 for comparison. Leave Studio running with the user's scene loaded.
- [ ] **Step 2: Commit** `docs: README for v0.2.0`.
