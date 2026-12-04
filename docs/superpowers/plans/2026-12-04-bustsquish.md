# BustSquish Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A BepInEx plugin for HS2 StudioNEOV2 that dents the breast surface wherever a collider presses in, with soft falloff and a configurable bulge, on top of the existing DynamicBone jiggle.

**Architecture:** A pure core (`src/BustSquish/Core`, unit-tested, uses only `UnityEngine.Vector3`/`Mathf` value math) computes a world-space offset field over the breast region: contacts → relaxation → bulge → easing. A Unity layer (`src/BustSquish/Unity`) skins the region on the CPU, gathers colliders, and writes the offsets back in bind-pose space into a private clone of the body mesh. A per-character `CharaCustomFunctionController` (HS2API) drives it each frame and stores the on/off switch with the scene.

**Tech Stack:** C# (LangVersion latest), net472, BepInEx 5.4.21, HarmonyX not needed, UnityEngine.Modules 2018.4.30, IllusionLibs.HoneySelect2.Assembly-CSharp 2020.5.29.5, IllusionModdingAPI.HS2API 1.46.1, ExtensibleSaveFormat.HoneySelect2 21.1.2, xunit 2.9.2.

**Spec:** `docs/superpowers/specs/2026-12-04-bustsquish-design.md`

## Global Constraints

- Plugin GUID `com.suitithub.bustsquish`, name `BustSquish`, version `0.1.0`, `[BepInProcess("StudioNEOV2")]`, hard dependency on HS2API (`KoikatuAPI.GUID`).
- Female characters only (`ChaControl.sex != 0`), Studio only.
- Never replace the bust DynamicBones; deformation is added after them (controller class carries `[DefaultExecutionOrder(30000)]`, runs in `LateUpdate`).
- Body renderer: `ChaControl.cmpBody.targetCustom.rendBody` (SkinnedMeshRenderer). Bust bones: every bone whose name starts with `cf_J_Mune`; side from suffix `_L` / `_R`.
- Cost: about 0 with no contact; ≤ 1.5 ms per character in contact.
- Clothing is not deformed in v1, but the solver (offset field) and the writer (`BodyMesh`) stay separate so a clothing writer can be added later.
- No new hotkeys. Every failure disables BustSquish for that character only and logs once; the game never breaks.
- Studio rules: start/quit Studio only when it is my own instance; quitting needs the confirmation (`Application.Quit()` twice, ~3 s apart, the second while the `StudioExit` dialog is up); after the last test leave Studio running.
- Build: `dotnet build -c Release` from the repo root; tests: `dotnet test tests/BustSquish.Tests -c Release`. Install path `D:\Honey Select\BepInEx\plugins\BustSquish\BustSquish.dll`.
- Commits end with the session's Co-Authored-By / Claude-Session lines.

## Review Focus

1. Character reload / outfit change / body edit while squished: the renderer gets a new mesh; expected: region rebuilt, no exception, the old clone destroyed. (Task 7, devjob `reload`.)
2. Character or scene deleted while dented: expected no NullReferenceException and no leaked mesh clone. (Task 7, `OnDestroy` destroys the clone; devjob `delete-test`.)
3. Extreme breast size (bust slider 0 and 1, ABMX scaling): expected region bounds and skinning still match the rendered breast. (Task 6, devjob `bust-size` + probe.)
4. Another plugin repeatedly swapping the body mesh: expected stand-down after 3 swaps within 10 s, logged once, no ping-pong. (Task 7, unit test on `SwapGuard`.)
5. Many colliders near the chest (two characters embracing, both hands + finger capsules): expected cost stays bounded. (Task 6, timing with both hand sets near the probe.)

---

### Task 1: Scaffold and skin-matrix math

**Files:**
- Create: `BustSquish.sln`, `Directory.Build.props` (copy of StudioPerformance's, URL `https://github.com/SuitIThub/BustSquish`), `src/BustSquish/BustSquish.csproj`, `src/BustSquish/Plugin.cs`, `src/BustSquish/Core/Mat3.cs`, `tests/BustSquish.Tests/BustSquish.Tests.csproj`, `tests/BustSquish.Tests/Mat3Tests.cs`
- Already present: `nuget.config`, `.gitignore`

**Interfaces:**
- Produces:
  - `struct Mat3 { float M00..M22; static Mat3 Zero; Vector3 Mul(Vector3 v); bool TryInverse(out Mat3 inv) /* false if |det| < 1e-12 */; static Mat3 operator +(Mat3,Mat3); static Mat3 operator *(Mat3,float) }`
  - `struct Affine3 { Mat3 L; Vector3 T; Vector3 Apply(Vector3 p); static Affine3 Zero; void AddScaled(in Affine3 m, float w); static Affine3 FromRows(Vector4 r0, Vector4 r1, Vector4 r2) }` (Unity layer builds it from `Matrix4x4` rows; core never calls Unity ICalls such as `Matrix4x4.inverse`)
  - `Plugin` with `public static Plugin Instance`, `public static ManualLogSource Log`

- [ ] **Step 1: Project files.** csproj like StudioPerformance's plus `IllusionModdingAPI.HS2API` 1.46.1 and `ExtensibleSaveFormat.HoneySelect2` 21.1.2 (both PrivateAssets all, compile only). Test csproj like StudioPerformance's test project plus `<PackageReference Include="UnityEngine.Modules" Version="2018.4.30" />` (runtime copy needed for `Vector3`) and `<Compile Include="..\..\src\BustSquish\Core\**\*.cs" Link="Core\%(RecursiveDir)%(Filename)%(Extension)" />`. `Plugin.cs`: empty BepInEx plugin with the Global Constraints attributes.

- [ ] **Step 2: Write failing tests** in `Mat3Tests.cs`:
  - `Vector3_MathWorksInTestHost`: `Vector3.Cross(Vector3.right, Vector3.up) == Vector3.forward` and `new Vector3(3,4,0).magnitude == 5` (guards the choice of Unity value types in the core; if this cannot pass, replace `Vector3` in Core with an own `Vec3` struct before going on).
  - `Inverse_OfRotationTimesScale_RoundTrips`: for L = rotation 30° about Z × scale (1, 2, 0.5), `inv.Mul(L.Mul(v))` ≈ v within 1e-5.
  - `Inverse_OfSingular_ReturnsFalse`.
  - `AddScaled_BlendsTwoAffines`: 0.5·(translate +X) + 0.5·(translate −X) applied to (1,2,3) gives (1,2,3).

- [ ] **Step 3: Run** `dotnet test tests/BustSquish.Tests -c Release` → FAIL (types missing).
- [ ] **Step 4: Implement** `Mat3`, `Affine3`.
- [ ] **Step 5: Run** tests → PASS; `dotnet build -c Release` → `bin/Release/BustSquish.dll`.
- [ ] **Step 6: Commit** `feat: scaffold BustSquish and skin-matrix math`.

---

### Task 2: Body mesh region, CPU skinning, writeback — in-game spike

The spec's first in-game step: prove that a static dent written into the cloned body mesh shows up with no seam, matches the rendered breast, and is cheap enough.

**Files:**
- Create: `src/BustSquish/Core/RegionSelect.cs`, `tests/BustSquish.Tests/RegionSelectTests.cs`, `src/BustSquish/Unity/BodyMesh.cs`, `src/BustSquish/Unity/DevJob.cs`, `scripts/run-studio.ps1`, `scripts/send-job.ps1`

**Interfaces:**
- Consumes: `Mat3`, `Affine3` (Task 1).
- Produces:
  - `static class RegionSelect { static RegionResult Select(int vertexCount, int[] boneIdx /*4 per vertex*/, float[] boneW /*4 per vertex*/, bool[] isBust, bool[] isLeft, int[] triangles); }`
  - `sealed class RegionResult { int[] Vertices /* mesh indices: bust verts + 1-ring halo */; float[] Mask /* per region vertex, smoothstep(0.05, 0.35, bustWeight); halo = 0 */; byte[] Side /* 0 = L, 1 = R */; }`
  - `sealed class BodyMesh : IDisposable { static BodyMesh TryCreate(SkinnedMeshRenderer smr, out string error); SkinnedMeshRenderer Renderer; Mesh Clone; RegionResult Region; int Count; void Skin(Vector3[] worldPos, Vector3[] worldNrm); void Write(Vector3[] worldOffset, Vector3[] worldNrmOrNull); void Restore(); bool IsCurrent { get; } /* Renderer.sharedMesh == Clone */ }`. `Skin` also keeps the blended `Affine3` per region vertex for `Write`. It includes active blendshape deltas (Unity multi-frame semantics) for region vertices. `Write` converts each offset with the inverse of the blended 3×3, sets positions (and normals via the inverse 3×3, renormalised) into cached full-size arrays, assigns `mesh.vertices`/`mesh.normals` once. `Restore` writes the rest arrays back once.
  - `DevJob` (MonoBehaviour on the plugin object): polls `BepInEx/config/BustSquish.devjob.txt` every 1 s while Studio runs. It executes the lines, appends `line -> result` to `BustSquish.devjob.txt.log`, then deletes the job file and writes `-- done` to the log. `public static Dictionary<string, Func<string,string>> Handlers` for commands added by later tasks. Built-ins: `wait <s>`, `quit` (first `Application.Quit()`, then a second one after 3 s once the `StudioExit` scene is loaded).

- [ ] **Step 1: Failing tests** `RegionSelectTests`:
  - `VertexWithoutBustWeight_NotSelected_UnlessHalo`: a strip of 4 quads with bust weight 1, 0.2, 0, 0 per column; the region holds columns 0–1 plus column 2 as halo (mask 0), never column 3.
  - `Mask_IsSmoothstepOfBustWeight`: weight 0.05 → 0, 0.35 → 1, 0.2 → 0.5 ± 0.01.
  - `Side_FollowsLargerSideWeight`.
- [ ] **Step 2: Run** → FAIL. **Step 3: Implement** `RegionSelect`. **Step 4: Run** → PASS.
- [ ] **Step 5: Implement `BodyMesh`** as in Interfaces. Bust and side flags come from `smr.bones[i].name`. `TryCreate` clones `sharedMesh` (`Object.Instantiate`, `MarkDynamic()`), assigns the clone, and caches rest vertices/normals, bind poses and region blendshape deltas.
- [ ] **Step 6: Implement `DevJob` + spike handlers** (registered in `Plugin`, removed again in Task 6 when the controller owns `BodyMesh`):
  - `dump`: the first female character in the scene. Logs renderer name, vertex count, region counts L/R, blendshape count, every bone name containing `Mune` or `Hand`. It also logs the max distance between `BodyMesh.Skin` and `smr.BakeMesh` (transformed to world) over region vertices, in mm.
  - `dent <mm>`: every frame (from a LateUpdate with `[DefaultExecutionOrder(30000)]`), an inward offset of `<mm>` along −normal with a Gaussian falloff (σ 2.5 cm) around the region vertex nearest each nipple bone, times mask. `dent 0` restores. Logs mean/max ms of Skin+Write over 120 frames.
- [ ] **Step 7: Harness.** `scripts/run-studio.ps1 -Job "<cmds;...>" [-NoQuit] [-TimeoutMin 20]`: abort if `StudioNEOV2` runs; copy `bin/Release/BustSquish.dll` to the install path; write the job file; start Studio (`Win32_Process Create`, cwd `D:\Honey Select`); wait for `-- done` in the log; print the log; without `-NoQuit` the job must end in `quit`, and the script stops the process only if it is still alive after 90 s. `scripts/send-job.ps1 -Job "<cmds>"` writes the job file into a running Studio and waits for `-- done`.
- [ ] **Step 8: Build** and **run in-game**: `scripts/run-studio.ps1 -Job "wait 5" -NoQuit`. Then via StudioLink: `scene_load` `UserData/Studio/scene/2026_0420_1359_21_498.png`, `camera_focus` on the character, `camera_set` to frame the chest. Then `send-job.ps1 -Job "dump;dent 20"` and `capture`.
  Expected: CPU-skin error < 0.5 mm; a dent visible at both nipples; no visible seam at the region edge; Skin+Write mean < 1.0 ms; `dent 0` restores the original look (capture). If the dent lags or shows on the wrong spot during animation, move the work to `Camera.onPreCull` (first camera per frame) and re-check.
- [ ] **Step 9: Report** spike numbers and captures to the user (checkpoint). Leave Studio running. **Commit** `feat: body region skinning and bind-space writeback (spike verified)`.

---

### Task 3: Collider shapes and own-character filter

**Files:**
- Create: `src/BustSquish/Core/Shapes.cs`, `src/BustSquish/Core/ColliderFilter.cs`, `tests/BustSquish.Tests/ShapesTests.cs`, `tests/BustSquish.Tests/ColliderFilterTests.cs`

**Interfaces:**
- Produces:
  - `struct Box3 { Vector3 Min, Max; bool Overlaps(Box3 o); Box3 Expanded(float m); static Box3 Empty; void Encapsulate(Vector3 p) }`
  - `abstract class Shape { abstract Box3 Bounds { get; } abstract bool Push(Vector3 p, float skin, out Vector3 target); }`: true if `p` is inside or closer than `skin` to the surface; `target` = nearest surface point + outward normal × skin.
  - `sealed class SphereShape(Vector3 center, float radius)`, `sealed class CapsuleShape(Vector3 a, Vector3 b, float radius)`, `sealed class BoxShape(Vector3 center, Vector3 axisX, Vector3 axisY, Vector3 axisZ /*unit*/, Vector3 halfExtents)`. All mutable via `Set(...)` so the Unity layer reuses instances per frame (no per-frame allocation).
  - `static class ColliderFilter { static bool CountsOnOwnCharacter(IReadOnlyList<string> namesFromColliderUp); }`. Walk from the collider upward. The first name that matches a limb pattern `(Arm|Hand|Elbo|Wrist|Thumb|Index|Middle|Ring|Little|Leg|Knee|Foot|Toe)` → true. The first that matches a torso pattern `(Mune|Spine|Kosi|Neck|Head|Hips|Shoulder|BodyTop|Root)` → false. None → false.

- [ ] **Step 1: Failing tests**:
  - `Sphere_PointInside_PushedToSurfacePlusSkin`: center 0, r 0.05, p (0,0,0.03), skin 0.002 → target (0,0,0.052).
  - `Sphere_PointFarOutside_NoPush`.
  - `Capsule_PointBesideSegmentMiddle_PushedRadially`; `Capsule_DegenerateSegment_ActsAsSphere`.
  - `Box_PointInside_PushedThroughNearestFace` (rotated box 45° about Y).
  - `Box3_Overlaps`.
  - `Filter_HandCollider_Counts` (`["cf_hit_Hand_L","cf_J_Hand_L","cf_J_ArmLow01_L","cf_J_ArmUp00_L","cf_J_Shoulder_L","cf_J_Spine03"]` → true); `Filter_MuneCollider_Excluded` (`["cf_hit_Mune02_s_L","cf_J_Mune02_L","cf_J_Mune00_L","cf_J_Spine03"]` → false); `Filter_SpineCollider_Excluded`; `Filter_KneeCollider_Counts`.
- [ ] **Step 2: Run** → FAIL. **Step 3: Implement.** **Step 4: Run** → PASS.
- [ ] **Step 5: Commit** `feat: collider shapes and own-character filter`.

---

### Task 4: Region topology and normals

**Files:**
- Create: `src/BustSquish/Core/RegionTopology.cs`, `tests/BustSquish.Tests/RegionTopologyTests.cs`

**Interfaces:**
- Consumes: `RegionResult` (Task 2).
- Produces: `sealed class RegionTopology { static RegionTopology Build(Vector3[] meshRestPositions, int[] meshTriangles, int[] regionVertices); int Count; int[] Group /* weld group per region vertex, welded by position quantised to 0.1 mm */; int[][] Neighbors /* region-local, across welds */; float[] Area /* one third of adjacent triangle areas */; int[] Triangles /* region-local triplets of triangles fully inside the region */; void RecomputeNormals(Vector3[] pos, Vector3[] outNormals) /* area-weighted, identical within a weld group */; void HopDistance(bool[] seeds, int maxHops, int[] outHops) /* BFS, int.MaxValue if unreached */ }`

- [ ] **Step 1: Failing tests**:
  - `SplitVertices_AreWelded_AndShareNeighbors` (two triangles sharing an edge whose two vertices are duplicated).
  - `Area_SumsToMeshArea` (2×2 grid of unit quads → 4).
  - `FlatGrid_NormalsPointUp`; `WeldedDuplicates_GetIdenticalNormals`.
  - `HopDistance_CountsRings` (5×5 grid, center seed → corner 4 with 4-neighbour triangulation consistent with the builder's grid helper).
- [ ] **Step 2: Run** → FAIL. **Step 3: Implement.** **Step 4: Run** → PASS.
- [ ] **Step 5: Commit** `feat: region topology, welding and local normals`.

---

### Task 5: Squish solver and easing

**Files:**
- Create: `src/BustSquish/Core/SquishParams.cs`, `src/BustSquish/Core/SquishSolver.cs`, `src/BustSquish/Core/Easing.cs`, `tests/BustSquish.Tests/SquishSolverTests.cs`, `tests/BustSquish.Tests/EasingTests.cs`, `tests/BustSquish.Tests/TestMeshes.cs` (flat grid 41×41, 2.5 mm spacing, normals +Z; and a hemisphere r = 6 cm)

**Interfaces:**
- Consumes: `RegionTopology` (Task 4), `Shape` (Task 3).
- Produces:
  - `sealed class SquishParams { float Skin = 0.002f; float MaxDepth = 0.06f; float Softness = 0.5f /*0..1*/; float BulgeShare = 0.5f /*0..1*/; float PressSpeed = 30f; float ReleaseSpeed = 8f; }`
  - `sealed class SquishSolver { SquishSolver(RegionTopology topo, float[] mask); bool Solve(Vector3[] pos, Vector3[] nrm, IReadOnlyList<Shape> shapes, SquishParams p, Vector3[] outTarget); }`. Returns true if any contact. No allocation per call after construction.
  - `static class Easing { static bool Step(Vector3[] current, Vector3[] target, float dt, float pressSpeed, float releaseSpeed); }`. Per vertex `current += (target − current)·(1 − e^(−speed·dt))`, using press speed when |target| > |current|, else release. Snaps to target under 1e-5 m. Returns true while any |current| > 1e-5.

Solver algorithm (the part the tests don't pin down):
1. Contacts: for each vertex with mask > 0, the deepest `Push` over shapes whose bounds overlap the point. Offset = target − pos, clamped to `MaxDepth`. Mark it pinned.
2. Relax: Jacobi iterations `iters = round(lerp(4, 40, Softness))`. A non-pinned vertex takes the area-weighted mean of its neighbours' offsets × 0.9 (decay), and mask-0 vertices stay 0.
3. Bulge: `lost = Σ max(0, −offset·n)·area`. Ring = hop distance 1..R from the contact set, `R = max(2, iters/3)`. Profile `w(h) = sin(π·h/(R+1))`. Add `n·k·w·mask` with k chosen so that `Σ k·w·mask·area = BulgeShare·lost`.
4. Re-project: vertices moved by the bulge that now `Push` against a shape get the push target instead.
5. Multiply every offset by mask.

- [ ] **Step 1: Failing tests** (`SquishSolverTests` on `TestMeshes`, mask 1 except the outer 2 rows = 0):
  - `NoShapes_AllZero_ReturnsFalse`.
  - `SphereIntoGrid_ContactVertexEndsOnSurface`: sphere r 2 cm centred 1.5 cm above the grid centre, so it presses 5 mm in. The centre vertex + offset lies at distance r + skin ± 0.1 mm from the sphere centre.
  - `Falloff_DecreasesWithHops` outside the contact patch (BulgeShare 0).
  - `MaskZero_StaysZero`.
  - `BulgeShare0_NoOutwardOffsetOutsideContact`.
  - `BulgeShare1_BulgeVolumeEqualsLost` within 2 % (hemisphere).
  - `MaxDepth_Clamps` (sphere pushing 10 cm, MaxDepth 6 cm → |offset| ≤ 6 cm).
  - `BulgedVertex_NotInsideShape`.
  - `Easing_PressReaches95PercentIn0_1s` at PressSpeed 30; `Easing_ReleaseSlowerThanPress`; `Easing_SettlesToZero_ReturnsFalse`.
- [ ] **Step 2: Run** → FAIL. **Step 3: Implement.** **Step 4: Run** → PASS.
- [ ] **Step 5: Commit** `feat: squish solver (contact, relax, bulge) and easing`.

---

### Task 6: Per-character pipeline with real colliders — in-game

**Files:**
- Create: `src/BustSquish/Unity/SquishController.cs`, `src/BustSquish/Unity/ColliderGather.cs`, `src/BustSquish/Unity/FingerCapsules.cs`, `src/BustSquish/Unity/MeshColliderShape.cs`
- Modify: `src/BustSquish/Plugin.cs` (config entries, `CharacterApi.RegisterExtraBehaviour<SquishController>("com.suitithub.bustsquish")`), `src/BustSquish/Unity/DevJob.cs` (remove the spike handlers, add the ones below)

**Interfaces:**
- Consumes: `BodyMesh` (Task 2), `Shape`/`ColliderFilter` (Task 3), `RegionTopology` (Task 4), `SquishSolver`/`Easing`/`SquishParams` (Task 5).
- Produces:
  - `[DefaultExecutionOrder(30000)] sealed class SquishController : CharaCustomFunctionController { bool SquishEnabled { get; set; } /* Task 7 persists it */; TimingStats Timing; }`. In `OnReload` it rebuilds `BodyMesh`/`RegionTopology`/solver for females. Each `LateUpdate`:
    1. Cheap pre-check: breast `Box3` from current `cf_J_Mune*` bone positions, expanded by the per-side margin measured at build time (max distance of skinned region vertices from that bone box) + 2 cm. If no collider source overlaps it and Easing is idle → skip, cost about 0.
    2. Otherwise run `Skin` → `ColliderGather.Collect` → `Solve` → `Easing.Step`. Then recompute normals for `pos + offset` and call `Write`. When Easing goes idle, `Restore` once.
  - `sealed class ColliderGather { void Collect(ChaControl owner, Box3 area, List<Shape> into); }`. Sources, each switchable by config:
    - DynamicBoneColliders: a scene list cached and refreshed every 2 s; `m_Bound == Inside` skipped; converted exactly like `DynamicBoneCollider.Collide` (radius × |lossyScale.x|, capsule ends along `m_Direction`).
    - Unity colliders: `Physics.OverlapBox` over the area, `QueryTriggerInteraction.Collide`. Sphere/Capsule/Box are converted to shapes; MeshCollider becomes `MeshColliderShape` (`Physics.ComputePenetration` against one hidden probe `SphereCollider` of radius = skin; vertex count per frame capped by config, non-convex only if the in-game timing allows it).
    - Finger capsules.
    Colliders under the owner's own hierarchy pass only `ColliderFilter.CountsOnOwnCharacter`.
  - `sealed class FingerCapsules { void Collect(ChaControl chara, float radius, Box3 area, List<Shape> into); }`. Segments `cf_J_Hand_{Thumb,Index,Middle,Ring,Little}0{1,2,3}_{L,R}`. The last segment is extended by 0.7 × the previous length. Palm = two capsules from `cf_J_Hand_{L,R}` to `Index01` and `Little01`, radius 1.6 × finger radius. Used for every character (own included).
  - Config (BepInEx, live-applied):

    | Section | Setting | Default | Range |
    |---|---|---|---|
    | General | Enabled | true | |
    | Shape | Softness | 0.5 | 0–1 |
    | Shape | Bulge share | 0.5 | 0–1 |
    | Shape | Skin thickness mm | 2 | 0–10 |
    | Shape | Max depth mm | 60 | 5–120 |
    | Timing | Press speed | 30 | 1–60 |
    | Timing | Release speed | 8 | 1–60 |
    | Colliders | DynamicBone colliders | true | |
    | Colliders | Unity colliders | true | |
    | Colliders | Finger capsules | true | |
    | Colliders | Finger radius mm | 9 | 3–20 |
    | Colliders | Mesh collider vertex cap | 400 | 0–5000 |
    | Debug | Draw region and colliders | false | |
  - DevJob handlers:
    - `probe <sphere|capsule|box|mesh> <depthMm> [L|R]` spawns a Unity collider pressing `<depthMm>` into the breast in front of the nipple along Mune00 → nipple; `probe off`.
    - `timing` prints mean/max ms with and without contact over the last 120 frames each.
    - `bust-size <0..1>` sets the bust size shape value.
    - `fingers` prints the capsule count per character.

- [ ] **Step 1: Implement** the classes above. **Build**, `dotnet test` still PASS.
- [ ] **Step 2: In-game** (Studio still running from Task 2? If yes: `send-job "quit"` first, install, then `run-studio.ps1 -Job "wait 5" -NoQuit`). Light scene, chest framed, then:
  - `probe sphere 15` → capture: dent with soft falloff and bulge, no seam, shading correct.
  - `probe capsule 15`, `probe box 15`, `probe mesh 15` → captures.
  - Config `Bulge share` 0 and 1 via `mcp__studio__config_set` → captures differ as expected (0 compresses only, 1 bulges visibly). Restore 0.5.
  - `probe off` → capture after 1 s: the original shape is back, release eased.
  - `timing`: contact ≤ 1.5 ms, no contact ≤ 0.05 ms.
  - `bust-size 0` / `bust-size 1` each with `probe sphere 15` → dent on the breast surface both times (Review Focus 3). Restore the original size.
  - Debug draw on → capture: finger capsules sit on the fingers. Then off.
  - Review Focus 5: load the heavy scene `2025_0830_1059_58_112.png`, `timing` shows no-contact cost ≤ 0.05 ms per character. Reload the light scene.
- [ ] **Step 3: Commit** `feat: per-character squish pipeline with DynamicBone, Unity and finger colliders`.

---

### Task 7: Per-character switch, persistence, coexistence

**Files:**
- Create: `src/BustSquish/Core/SwapGuard.cs`, `tests/BustSquish.Tests/SwapGuardTests.cs`, `src/BustSquish/Unity/StudioUi.cs`, `src/BustSquish/Unity/DebugDraw.cs`
- Modify: `src/BustSquish/Unity/SquishController.cs`, `src/BustSquish/Plugin.cs`, `src/BustSquish/Unity/DevJob.cs`, `README.md` (create: what it does, settings, limits incl. clothing)

**Interfaces:**
- Produces:
  - `sealed class SwapGuard { SwapGuard(int maxSwaps = 3, float windowSeconds = 10f); bool OnSwap(float now) /* false = stand down */; }`
  - `StudioUi.Register()`: `StudioAPI.GetOrCreateCurrentStateCategory("BustSquish")` with `CurrentStateCategorySwitch("Bust squish", oci => controller(oci).SquishEnabled)`. Its value change sets `SquishEnabled` on every selected character. Off → `Restore()` at once.
  - Persistence: `OnCardBeingSaved` writes `PluginData { data["enabled"] = bool, version = 1 }` (only when false, to keep cards clean); `OnReload` reads it (missing = true).
  - Controller: on `!IsCurrent` (mesh replaced) → `SwapGuard.OnSwap`; true → rebuild from the new mesh; false → stand down for this character, log once naming the character. Any exception in `LateUpdate` → stand down + log once. `OnDestroy` → `Restore` (if still current) and `Destroy(Clone)`.
  - `DebugDraw`: `Camera.onPostRender` GL lines for shapes and region points of all controllers when the config is on.
  - DevJob: `reload` (`ChaControl.Reload()` on the test character, then log whether the controller rebuilt), `toggle <on|off>`, `scene-roundtrip` (save the scene as a new file `UserData/Studio/scene/_bustsquish_roundtrip.png`, load it, log `SquishEnabled` per character, delete that file), `delete-test` (adds a copy of the test character, dents it with `probe`, deletes it via Studio, then logs the remaining mesh-clone count).

- [ ] **Step 1: Failing tests** `SwapGuardTests`: `ThreeSwapsIn10s_Allowed`, `FourthSwapIn10s_StandsDown`, `SwapsSpreadOut_NeverStandDown` (one every 4 s, 20 times).
- [ ] **Step 2: Run** → FAIL. **Step 3: Implement** `SwapGuard`, then the Unity parts. **Step 4: Run** tests → PASS, build.
- [ ] **Step 5: In-game** (quit own Studio, install, restart with `-NoQuit`). Light scene, `probe sphere 15`:
  - Switch off in Chara > CurrentState via `toggle off` → capture without dent. `toggle on` → dent back.
  - `toggle off; scene-roundtrip` → logged enabled = false; `toggle on` afterwards.
  - `reload` while dented → rebuilt, no exception in `log_tail` (Review Focus 1).
  - `delete-test` → no exception, clone count back to before (Review Focus 2).
  - `log_tail`: no BustSquish errors.
- [ ] **Step 6: Commit** `feat: per-character switch saved with the scene, mesh-swap guard, debug draw`.

---

### Task 8: Hand-over

- [ ] **Step 1:** Release build installed at `D:\Honey Select\BepInEx\plugins\BustSquish\BustSquish.dll` (already by the harness; confirm the file matches `bin/Release`).
- [ ] **Step 2:** Final in-game pass on the light scene: probe off, debug off, config defaults, capture of a `probe sphere 15` dent and the released state for the user. Remove the probe. Leave Studio running.
- [ ] **Step 3:** Report to the user: what works, measured costs, captures, the limits (clothing not deformed, a hand test by them with a real pose, hand/arm contact in FK).
- [ ] **Step 4: Commit** `docs: README and v0.1.0`.
