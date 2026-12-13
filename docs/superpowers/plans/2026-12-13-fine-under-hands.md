# Finer mesh only under the hands — Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Butt and thighs cost about what the coarse mesh costs, whatever presses, while the skin still forms between the fingers under hands.

**Architecture:** Each butt/thigh area solves two nets: a coarse one over the mesh's original vertices (all shapes, every tick) and the existing full-resolution one, now restricted to a window of groups around hand and finger shapes. Split vertices outside the window take the mean offset of their two parent vertices. The mesh is never changed at runtime.

**Tech Stack:** C# (net472, Unity Mono 2018 in game), xUnit tests in `tests/BustSquish.Tests`, BepInEx plugin.

**Spec:** `docs/superpowers/specs/2026-12-13-fine-under-hands-design.md`

## Global Constraints

- Breasts unchanged (not split; their path in `SquishController` untouched).
- No runtime change to the mesh: the split stays as `MeshSplit.Split` makes it.
- Window radius starts at 3 cm (`0.3f` world units; 1 world unit = 100 mm).
- Only hand and finger shapes open a window; legs, other bodies and props press the coarse net only.
- With the finer mesh off (or no split vertices in a region) an area behaves bit-identically to today.
- Release build keeps no dev commands (`grep -c -a "DevJob|garbake|panst"` on the DLL = 0).
- Commits end with `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>` and `Claude-Session: https://claude.ai/code/session_01KFjuuntFDH2c4KTeqomXM4`.

## Review Focus

1. A hand that arrives, leaves or slides: groups entering the window start from the interpolated coarse value, leaving ones take it again — no jump (Task 3 test `GroupEnteringWindow_StartsFromHeldValue`).
2. A split vertex whose parent lies outside the region (region edge): the missing parent counts as zero offset, not garbage (Task 2 test `ParentOutsideRegion_CountsAsZero`).
3. Butt give-way and garment gaps still work: they read the coarse net now (Task 4 test `CoarseOnlyWithoutSplit_MatchesSingleNet` + in-game check Task 5).
4. Window edge: split vertices just outside the window equal the parent mean exactly — no seam (Task 4 test `OutsideWindow_SplitVerticesEqualParentMean`).
5. A copy of a split mesh (HS2ClothesFit) must find its parents like Revert finds its record (Task 1 uses the same record match).

---

### Task 1: Parents of split vertices

**Files:**
- Modify: `src/BustSquish/Unity/MeshSplit.cs`
- Modify: `src/BustSquish/Unity/BodyMesh.cs`
- Modify: `src/BustSquish/Unity/SquishController.cs` (in `Build`, after `_body` is created)
- Modify: `src/BustSquish/Unity/DevCommands.cs`

**Interfaces:**
- Produces: `MeshSplit.SplitInfo` (sealed class: `int OriginalCount; int[] Parents; int[] OriginalTriangles`), `MeshSplit.SplitInfo? MeshSplit.Info(Mesh mesh)`, `BodyMesh.Split` (`MeshSplit.SplitInfo?`, settable).
- `Parents[2*(v-OriginalCount)]` and `[+1]` are the two edge ends of added vertex `v`; both are `< v`. `OriginalTriangles` = the pre-split triangles of all submeshes, flattened in submesh order (as `BodyMesh.Triangles`).

- [ ] **Step 1:** In `Apply`, return the round's midpoints with their base index; `Split` accumulates `(A,B)` pairs over the rounds in creation order and stores them in `SplitRecord` (new field `Parents`). `Info(mesh)` finds the record with the same match as `Revert` and returns `null` when none matches.
- [ ] **Step 2:** In `SquishController.Build` set `_body.Split = MeshSplit.Info(smr.sharedMesh)`.
- [ ] **Step 3:** Dev command `splitinfo`: per controller `original N, added M, parents ok K/M` where ok means both parents `< v`.
- [ ] **Step 4:** Build both configurations.
Run: `dotnet build src/BustSquish -c Release -nologo -v q` and with `-p:DevTools=true`
Expected: `0 Fehler` for both.
- [ ] **Step 5:** Commit `split: keep the parents of the added vertices`.

### Task 2: Interpolating split vertices from the coarse net

**Files:**
- Create: `src/BustSquish/Core/FineLevel.cs`
- Modify: `tests/BustSquish.Tests/TestMeshes.cs` (add `SplitGrid`)
- Test: `tests/BustSquish.Tests/FineLevelTests.cs`

**Interfaces:**
- Produces: `public sealed class FineLevel` in `BustSquish.Core`:
  - `FineLevel(int[] regionVertices, int originalCount, int[] parents)`
  - `int[] Coarse` — region indices whose mesh vertex is `< originalCount`, in region order
  - `bool HasSplit` — any region vertex `>= originalCount`
  - `void Interpolate(Vector3[] coarseValues, Vector3[] regionOut)` — `coarseValues[k]` goes to `regionOut[Coarse[k]]`; every split vertex gets the mean of its two parents' region values (processed in ascending mesh index, so a parent is set before its child); a parent not in the region counts as `Vector3.zero`.
- Produces (tests): `TestMeshes.SplitGrid(int nx, int ny, float spacing)` → `(TestMesh mesh, int originalCount, int[] parents, int[] originalTris)`: the `Grid` split once with `Subdivision.Plan` (all triangles chosen), midpoint positions/normals averaged, region = all vertices, mask as `Grid`.

- [ ] **Step 1: Write the failing tests** in `FineLevelTests`:
  - `SplitVertex_IsMeanOfItsParents`: SplitGrid(5,5,0.1); coarse values = `(i,0,0)` for coarse k; after `Interpolate`, each split vertex v equals `0.5*(out[parentA]+out[parentB])` within 1e-6.
  - `ChildOfSplitVertex_UsesInterpolatedParent`: hand-built parents `[0,1, 0,2]` for vertices 2,3 with originalCount 2 → vertex 3 = mean(v0, v2).
  - `ParentOutsideRegion_CountsAsZero`: region `[0, 2]`, parents of 2 = `[0,1]`, coarse value of 0 = `(2,0,0)` → vertex 2 = `(1,0,0)`.
  - `NoSplit_HasSplitFalse_CoarseIsAll`: originalCount ≥ every index → `HasSplit == false`, `Coarse` = `0..n-1`.
- [ ] **Step 2:** Run `dotnet test tests/BustSquish.Tests -nologo --filter FineLevelTests` — Expected: compile error (FineLevel missing).
- [ ] **Step 3:** Implement `FineLevel` and `SplitGrid`.
- [ ] **Step 4:** Run the filter again — Expected: 4 passed.
- [ ] **Step 5:** Commit `core: interpolate split vertices from their parents`.

### Task 3: Window mode for the skin solver

**Files:**
- Modify: `src/BustSquish/Core/Shapes.cs` (field on `Shape`)
- Modify: `src/BustSquish/Core/SkinSolver.cs`
- Create: `src/BustSquish/Core/FineWindow.cs`
- Modify: `src/BustSquish/Unity/ColliderGather.cs`, `src/BustSquish/Unity/FingerCapsules.cs`, `src/BustSquish/Unity/ArmCapsules.cs`
- Test: `tests/BustSquish.Tests/FineWindowTests.cs`

**Interfaces:**
- Produces: `public bool Fine;` on `Shape` — true for finger capsules (`FingerCapsules.Add`) and the palm capsules of `ArmCapsules` (`Fan` / the hand segment); the pool factories in `ColliderGather` reset it to `false` like `SourceId`/`Part`.
- Produces: `public static class FineWindow` in `BustSquish.Core`: `public const float Radius = 0.3f;` and `public static int Select(RegionTopology topo, Vector3[] groupPos, IReadOnlyList<Shape> shapes, float radius, List<int> outActive)` — groups whose position lies within `radius` of the bounds of any `Fine` shape, plus one ring of neighbours; returns the count (0 when no Fine shape reaches).
- Produces on `SkinSolver`:
  - `public void SetWindow(List<int>? active)` — `null` = whole net (today's behaviour). Rebuilds an edge list restricted to edges with at least one active end.
  - `public void Hold(Vector3[] groupOffsets)` — sets the offsets of all non-active groups (fixed this solve). A group that becomes active this call starts from its held value.
  - With a window, `Smooth`, `Candidates`, `Collide` and the per-round loops visit active groups only; `LimitStretch` uses the restricted edges and weight 0 for non-active ends. `Solve`'s output covers all groups (held ones unchanged).
  - `public int LastActive` — active groups in the last solve (whole net: `GroupCount`).

- [ ] **Step 1: Write the failing tests** in `FineWindowTests` (Grid 21×21, 1 cm, finger capsule as in `SkinSolverTests`):
  - `NoFineShape_SelectsNothing`: capsule with `Fine=false` → `Select` returns 0.
  - `FineShape_SelectsOnlyNearGroups`: `Fine=true` finger at grid centre → every selected group within `0.3 + 0.1 (one ring) + capsule radius` of the capsule; a corner group not selected.
  - `WholeWindow_MatchesNoWindow`: two solvers, one with `SetWindow(all groups)`, one without; 5 solves pressing the finger in → outputs equal within 1e-6.
  - `HeldGroups_KeepTheirOffset`: window = groups near the finger; `Hold` sets `(0,0,-0.01)` for the rest; after `Solve` every non-active group's output is exactly that.
  - `GroupEnteringWindow_StartsFromHeldValue`: hold all at `(0,0,-0.02)` with an empty window, then `SetWindow` a group set and solve once with no shape touching → newly active groups' output within 1 mm of `-0.02` z (no jump to zero).
  - `WindowSolve_VisitsOnlyActive`: after a windowed solve, `LastActive` equals the window size and `SkinSolver.CandTotal` (cleared before) ≤ that size × shape count.
- [ ] **Step 2:** Run `dotnet test tests/BustSquish.Tests -nologo --filter FineWindowTests` — Expected: compile error.
- [ ] **Step 3:** Implement `Shape.Fine` (+ tagging in the three Unity files), `FineWindow.Select`, and the window mode.
- [ ] **Step 4:** Run the filter — Expected: 6 passed. Then the whole suite: `dotnet test tests/BustSquish.Tests -nologo` — Expected: `Bestanden!` (no solver regression).
- [ ] **Step 5:** Commit `solver: window mode; hand and finger shapes marked fine`.

### Task 4: Two-level solve in the areas

**Files:**
- Create: `src/BustSquish/Core/TwoLevelSkin.cs`
- Modify: `src/BustSquish/Unity/Area.cs`, `src/BustSquish/Unity/ButtArea.cs`
- Test: `tests/BustSquish.Tests/TwoLevelSkinTests.cs`

**Interfaces:**
- Consumes: `FineLevel` (Task 2), `FineWindow`, `SkinSolver.SetWindow/Hold/LastActive`, `Shape.Fine` (Task 3), `BodyMesh.Split` (Task 1).
- Produces: `public sealed class TwoLevelSkin` in `BustSquish.Core`:
  - `TwoLevelSkin(Vector3[] meshRest, int[] meshTriangles, int[] originalTriangles, int[] regionVertices, float[] regionMask, byte[] regionSide, int originalCount, int[] parents)`; with no split vertices in the region `originalTriangles` may equal `meshTriangles`.
  - `RegionTopology Full, Coarse; SkinSolver FineNet, CoarseNet; FineLevel Level; int[] CoarseRegion` (= `Level.Coarse`).
  - `bool Solve(Vector3[] pos, Vector3[] nrm, IReadOnlyList<Shape> shapes, SquishParams p, Vector3[] outTarget)` — coarse solve (gather the region's coarse vertices) → `Level.Interpolate` into `outTarget`; then, only if `Level.HasSplit` and `FineWindow.Select(...) > 0`: `FineNet.SetWindow(active)`, `FineNet.Hold(group offsets of outTarget)`, `FineNet.Solve(..., outTarget)`. Returns whether anything moved.
  - `int LastWindow` — active groups of the last fine solve (0: none ran).
  - `void SetExtraGap(float[]? fullGroupGap)` — fine net gets it as is; coarse net gets per coarse group the gap of the full group its rep vertex lies in.
- `Area` keeps `Topo` = `Full` (normals, garment gaps); `Net` replaced by a `TwoLevelSkin Skin` field; `Build` passes `body.Split` (none: `originalCount = int.MaxValue`, empty parents, `originalTriangles = body.Triangles`). `ButtArea` reads `Skin.Coarse` / `Skin.CoarseNet.RawPush` instead of `Topo`/`Net` (its `_follow`/`_side` built on `Skin.Coarse` with the coarse region's values).

- [ ] **Step 1: Write the failing tests** in `TwoLevelSkinTests` (SplitGrid 11×11, 2 cm coarse → 1 cm split):
  - `CoarseOnlyWithoutSplit_MatchesSingleNet`: plain Grid, no split → `TwoLevelSkin.Solve` output equals a single `SkinSolver` on the same region within 1e-6 over 5 pressing solves (non-Fine capsule).
  - `NonFineShape_NoFineSolve_SplitVerticesFollowParents`: SplitGrid, non-Fine capsule pressed in → `LastWindow == 0`, every split vertex = parent mean within 1e-6.
  - `FineShape_RunsWindow`: same with `Fine=true` → `LastWindow > 0` and `LastWindow < Full.GroupCount / 2`.
  - `FineFinger_FormsBetweenCoarseVertices`: thin Fine finger (3 mm radius) pressed along a line of split vertices between coarse rows → the split vertex under it sinks at least 3 mm deeper than its parent mean would place it.
  - `OutsideWindow_SplitVerticesEqualParentMean`: with the Fine finger, split vertices farther than `0.3 + 0.2` from the finger equal their parent mean within 1e-6.
- [ ] **Step 2:** Run `dotnet test tests/BustSquish.Tests -nologo --filter TwoLevelSkinTests` — Expected: compile error.
- [ ] **Step 3:** Implement `TwoLevelSkin`; wire `Area`/`ButtArea` (`GarmentsBound` calls `Skin.SetExtraGap`).
- [ ] **Step 4:** Run the filter — Expected: 5 passed; whole suite — Expected: `Bestanden!`; both builds `0 Fehler`.
- [ ] **Step 5:** Commit `areas: coarse net everywhere, fine net only under hands`.

### Task 5: In game, tuning, docs

**Files:**
- Modify: `src/BustSquish/Unity/DevCommands.cs` (`areas` shows `window N`)
- Modify: `README.md` (finer mesh: detail only under hands and fingers; legs and other bodies press at the coarse resolution)

- [ ] **Step 1:** Restart Studio with the dev build. Animation scene `2026_0724_1945_26_232`, Luna, all areas, finer mesh on: `timing` → Expected: contact mean ≤ 45 ms (was 188–245).
- [ ] **Step 2:** Test scene, nude and with pantyhose: Thigh off → Thigh 2 and Ass off → Ass 2: capture with cameras 2 and 4; skin forms between the fingers as on main (compare captures), no seam at the window edge, `areas` shows a window > 0. Idle stays ~2 ms.
- [ ] **Step 3:** If the window edge shows or the fingers lose form, tune `FineWindow.Radius` (log the value and why in the ledger).
- [ ] **Step 4:** README text; release build check `grep -c -a "DevJob|garbake|panst"` = 0; suite green.
- [ ] **Step 5:** Commit `fine-under-hands: measured, README`.
