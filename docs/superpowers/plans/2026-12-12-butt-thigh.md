# Butt and thighs Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Dent the butt (with a firm give-way) and the thighs (dent only) like the breasts, with tight bottoms, pantyhose and socks following, each area resting on its own.

**Architecture:** `SquishController` holds a list of `Area`s (breasts, butt, thighs). All areas of a character share one `BodyMesh` (one mesh clone), which gets *sections*: each area skins and writes only its own section. Collider gathering runs once per tick and is split per area by bounds. Garment meshes are likewise shared per renderer, with one section per area the garment belongs to (slot default + per-garment override).

**Tech Stack:** C# (net46 plugin, Unity 2018 / HS2 StudioNEOV2, BepInEx 5, KKAPI), xUnit tests on `src/BustSquish/Core/**` (linked into `tests/BustSquish.Tests`).

**Spec:** `docs/superpowers/specs/2026-12-12-butt-thigh-design.md`

## Global Constraints

- Breasts must look and cost the same as v0.2.2 (re-check with the user's promo poses 7/9: ~1.2 ms still, 10–16 ms moving).
- Existing data keeps working: `BepInEx/config/BustSquish.clothing.tsv` (old lines without the new column load unchanged), `.cfg` keys of the breast settings unchanged, scene/card ext data (missing new keys = butt and thighs **on**).
- Clothing slots: 0 top, 1 bottom, 2 inner top, 3 inner bottom, 4 gloves, 5 pantyhose, 6 socks, 7 shoes. Default areas: 0,2 → Breasts; 1,3,5,6 → Butt+Thighs; 4,7 → none.
- Dev-only code under `#if DEVTOOLS`; dev build `dotnet build src/BustSquish -c Release -p:DevTools=true`, release build without the flag; tests `dotnet test tests/BustSquish.Tests -nologo`.
- In-game checks cost ~8 min per Studio restart: batch them (one restart per task at most). Back up `BustSquish.clothing.tsv` (md5 49612fb62903fa448c8a4c7d86dc5ec0) and restore after experiments; `.cfg` `Enabled = true`.
- Test scene (user's): Studio's start scene; cameras 1–3 thighs, 4 butt; poses in folder "Test": "Thigh off" → "Thigh 1" (hand outside + hand inside the thigh), "Ass off" → "Ass 1" (hand on the butt).
- Commits end with the two attribution lines (Co-Authored-By / Claude-Session). Work on branch `feat/butt-thigh`; no merge/push without the user's OK.

## Review Focus

1. **Area seams:** a vertex at the butt/thigh crease or breast band edge must never be written by two areas or reset to rest by a neighbour's halo — expect no seam cracks or flicker where areas meet.
2. **Old data:** an old `clothing.tsv`, an old scene/card and an old `.cfg` load with breasts exactly as before and butt/thighs on.
3. **Legs together in a still scene:** thigh-on-thigh contact must rest after 1 s (cost ≈ still scene), not solve every frame.
4. **Butt jiggle:** the dent and any give-way must ride on the game's `cf_J_SiriDam` physics, not fight it (no tremble, no lag behind the jiggle).
5. **One garment, two areas:** a swimsuit in the top slot with the butt override, and pantyhose spanning butt and thighs, must deform without one area's write overwriting the other's.

---

### Task 1: Measure the butt bones (spike, in game)

Decides how the butt gives way. Throwaway dev code is fine; keep only the dev command.

**Files:**
- Modify: `src/BustSquish/Unity/DevCommands.cs` (dev command `hipbones`)

- [ ] **Step 1:** Add dev command `hipbones`: prints the parent chain of `cf_J_Siri_s_L`, `cf_J_SiriDam_L`, `cf_J_Kosi02_s` up to `cf_J_Hips`, and per bone in that chain the body vertices weighted > 0.01 and their summed weight; plus `rot <bone> <deg>`-style dev job `bone-rot` already exists — reuse it to rotate a candidate bone.
- [ ] **Step 2:** Build dev, restart Studio, load the test scene, pose "Ass 1". Run `hipbones`; then for each candidate (the parent of `cf_J_SiriDam_L` if it is not physics-driven, else `cf_J_Siri_L`/`cf_J_Siri_s_L`) rotate 5° and capture camera 4: how far does the cheek surface move (mm, via `skinout`-style vertex delta)?
Expected: one candidate moves the cheek ≥ 5 mm per 5° and is not overwritten by DynamicBone the next frame.
- [ ] **Step 3:** Record the result in the ledger as `Ruling: butt give-way via <bone> | skin-only — <measured mm>`. Task 7 builds on it.
- [ ] **Step 4:** Commit the dev command.

### Task 2: Areas and garment area mapping (Core)

**Files:**
- Create: `src/BustSquish/Core/Areas.cs`
- Modify: `src/BustSquish/Core/Clothing/GarmentSettings.cs`
- Test: `tests/BustSquish.Tests/AreasTests.cs`, `tests/BustSquish.Tests/GarmentSettingsTests.cs`

**Interfaces:**
- Produces: `[Flags] public enum AreaMask : byte { None = 0, Breasts = 1, Butt = 2, Thighs = 4 }`; `public enum AreaKind { Breasts, Butt, Thighs }`; `static class Areas { AreaMask DefaultFor(int slot); AreaMask Of(AreaKind k); }`.
- Produces: `GarmentSetting.AddAreas` (AreaMask, default None); `GarmentSettings.AreasOf(int slot, string key) => Areas.DefaultFor(slot) | Get(slot,key).AddAreas`. Text format: new 9th column = AddAreas as integer; missing → None.

- [ ] **Step 1: Write failing tests**
  - `DefaultFor(0) == Breasts`, `(2) == Breasts`, `(1) == Butt|Thighs`, `(3)`, `(5)`, `(6)` == `Butt|Thighs`, `(4) == None`, `(7) == None`.
  - `AreasOf(0, "swim")` with `AddAreas = Butt` → `Breasts|Butt`.
  - Round trip: a setting with `AddAreas = Butt|Thighs` serialises and parses back equal; an 8-column (old) line parses with `AddAreas == None` and all other fields as before.
- [ ] **Step 2:** Run `dotnet test tests/BustSquish.Tests -nologo --filter "AreasTests|GarmentSettingsTests"` — Expected: FAIL (types missing).
- [ ] **Step 3:** Implement.
- [ ] **Step 4:** Same command — Expected: PASS; then the full suite green.
- [ ] **Step 5:** Commit `feat: body areas and garment area mapping`.

### Task 3: Area skin selection (Core)

**Files:**
- Modify: `src/BustSquish/Core/RegionSelect.cs`
- Test: `tests/BustSquish.Tests/RegionSelectTests.cs` (synthetic meshes from `TestMeshes.cs`)

**Interfaces:**
- Produces: `RegionResult.CoreCount` (int): vertices `[0, CoreCount)` may move and are owned by this area; `[CoreCount, Vertices.Length)` are the fixed halo, never written by this area. Existing `Select(...)` (breasts) sets it; behaviour otherwise unchanged.
- Produces: `RegionSelect.SelectArea(int vertexCount, int[] boneIdx, float[] boneW, bool[] isSeed, bool[] isLeft, bool[] isStop, int[] triangles, Vector3[] positions, float band, bool[] claimed)` → `RegionResult`:
  - core = vertices with seed weight ≥ `MinBustWeight`, or within `band` across the skin of full-seed vertices (existing distance mechanism), minus vertices with stop weight ≥ 0.35 (knee for thighs, thighs for butt) and minus `claimed` (owned by an earlier area);
  - `Mask` fades to 0 towards the band edge, stop vertices and claimed neighbours; `BustWeight` = summed seed weight (named as is; meaning "follows the area's bones");
  - halo = one ring around core, may include claimed vertices.
- Seeds/stops (used by Task 6/7): Thighs seed `cf_J_LegUp0[1-3]_s_*`, `cf_J_LegUpDam_s_*`; stop `cf_J_LegKnee*`, `cf_J_LegLow*`. Butt seed `cf_J_Siri_s_*` (band grows it across the cheek); stop: thigh seed bones, `cf_J_Kokan`, `cf_J_Ana*`.

- [ ] **Step 1: Write failing tests**
  - Existing breast tests still pass and assert `CoreCount` == number of bust+band vertices.
  - `SelectArea` on a strip mesh: seeded vertices are core; stop-weighted vertices are not core; `claimed` vertices never core but may be halo; mask is 0 on the last core ring next to a claimed or stop vertex; no index appears twice in `Vertices`.
- [ ] **Step 2:** Run `--filter RegionSelectTests` — Expected: FAIL.
- [ ] **Step 3:** Implement (reuse `Distances` and the halo code).
- [ ] **Step 4:** Filter PASS, full suite green.
- [ ] **Step 5:** Commit `feat: area skin selection`.

### Task 4: BodyMesh sections (Unity)

**Files:**
- Modify: `src/BustSquish/Unity/BodyMesh.cs`, callers in `SquishController.cs`, `Clothing/Garments.cs`

**Interfaces:**
- Produces: `int BodyMesh.AddSection(RegionResult region)` → section id (breast/part region = section 0, created by the constructor as today). Per section: `Region(int s)`, `Count(int s)`, `Skin(int s, Vector3[] pos, Vector3[] nrm)`, `Write(int s, Vector3[] off, Vector3[]? nrm)`, `Restore(int s)`, `PoseChanged(int s, float tol)`. Existing parameterless members keep meaning section 0.
- `Write(s, …)` updates only vertices `[0, CoreCount)` of section `s` in the shared work buffer, then uploads; halo entries are never written. `Restore(s)` resets only section `s`'s core vertices. `LetGo`/`StripDentFrom`/`Dispose` cover all sections.

- [ ] **Step 1:** Implement sections; keep section 0 code paths identical.
- [ ] **Step 2:** Full suite green; dev and release builds 0 errors.
- [ ] **Step 3 (in game, batched with Task 5):** see Task 5 Step 3.
- [ ] **Step 4:** Commit `refactor: body mesh sections`.

### Task 5: Extract the breast Area from the controller (Unity, pure refactor)

**Files:**
- Create: `src/BustSquish/Unity/Area.cs`, `src/BustSquish/Unity/BreastArea.cs`
- Modify: `src/BustSquish/Unity/SquishController.cs`, `SettingsWindow.cs`, `DevCommands.cs` (field access)

**Interfaces:**
- Produces: `abstract class Area` with `AreaKind Kind`, `int Section`, `bool Enabled`, `Box3 Bounds()`, `void Build(ChaControl, BodyMesh)`, `bool Step(ChaControl, Settings, IReadOnlyList<Shape> shapes, float dt)` (returns busy), `void Release()`, `void Wake()`, own `StillScene`, `_settled`, `_easing`, `_current/_target/_pos/_nrm`, topology and solver. `BreastArea : Area` holds everything breast-specific (roots, move, grip, force, chest limit, PushUpAI garments, stiffness/hold).
- Controller keeps: enable/stand-down/settle/freeze gates, body mesh ownership and swap handling, one `_gather.Collect` over the union of area bounds, then hands each area the shapes whose `Bounds` intersect its `Bounds()`; reset/freeze/release iterate areas; timing sums areas.

- [ ] **Step 1:** Move code; no behaviour change. `SquishController.Garments`, `Net`, `Move`, etc. forward to the breast area for existing dev/UI code.
- [ ] **Step 2:** Full suite green; both builds 0 errors.
- [ ] **Step 3 (in game):** restart, promo poses 7 and 9 (nude + U06 jacket), `timing` and capture. Expected: same look as v0.2.2 screenshots, still ≈ 1.2 ms, moving 10–16 ms; `reset`, `freeze` work; no exceptions in the log.
- [ ] **Step 4:** Commit `refactor: breast area`.

### Task 6: Area settings and per-character switches

**Files:**
- Modify: `src/BustSquish/Unity/Settings.cs`, `SquishController.cs` (ext data), `SettingsWindow.cs`
- Create: `src/BustSquish/Core/AreaSwitches.cs`; Test: `tests/BustSquish.Tests/AreaSwitchesTests.cs`

**Interfaces:**
- Produces: `Settings.Area(AreaKind k)` → `BreastShape`-like values (`Softness, Bulge, MaxDepth, Press, Release, GiveWay`) — Breasts = today's keys; new sections `"Butt"` and `"Thighs"` with keys of the same names. Defaults Butt: Softness 0.35, Bulge 0.4, Max depth 40, Press 30, Release 12, Give way 0.3. Thighs: Softness 0.35, Bulge 0.4, Max depth 40, Press 30, Release 12 (no give way). Plus `"Colliders" / "Legs press each other"` = true.
- Produces: `static class AreaSwitches { AreaMask Load(IDictionary<string, object>? data); void Save(AreaMask on, IDictionary<string, object> data); }` — keys `"butt"`, `"thighs"` (bool, written only when false); missing = on. Breasts keep the existing `EnabledKey`.
- Character tab: three toggles "Breasts / Butt / Thighs" under the main switch.

- [ ] **Step 1: Write failing tests:** `Load(null) == Breasts|Butt|Thighs`; `Load({"butt": false}) == Breasts|Thighs`; `Save(Breasts)` writes `butt=false, thighs=false` and nothing else; round trip.
- [ ] **Step 2:** `--filter AreaSwitchesTests` FAIL. **Step 3:** implement. **Step 4:** PASS + full suite.
- [ ] **Step 5:** Commit `feat: area settings and switches`.

### Task 7: Thigh area and leg capsules

**Files:**
- Create: `src/BustSquish/Unity/ThighArea.cs`, `src/BustSquish/Unity/LegCapsules.cs`, `src/BustSquish/Core/LegPress.cs`
- Modify: `SquishController.cs` (add area), `ColliderGather.cs` (leg capsules as sources)
- Test: `tests/BustSquish.Tests/LegPressTests.cs`

**Interfaces:**
- Consumes: `RegionSelect.SelectArea`, `BodyMesh.AddSection`, `Area`.
- Produces: `LegCapsules.Collect(ChaControl chara, Box3 area, ShapePool pool, List<Shape> into)` — per leg a thigh capsule (`cf_J_LegUp00` → `cf_J_LegLow01`) and a lower-leg capsule (`cf_J_LegLow01` → `cf_J_Foot01`), radii fitted from the body mesh like `ArmCapsules` (reuse `Core/CapsuleFit`). Shapes carry `Part` = leg side.
- Produces: `static bool LegPress.Presses(bool sameCharacter, int legSide, int areaSide, bool legsPressEachOther)` — a leg never presses its own thigh; own other leg only when the setting is on; other characters' legs always.
- `ThighArea`: two sides (L/R as region side), dent only, no give-way; garments in Task 9.

- [ ] **Step 1: Failing tests:** `Presses(true, 0, 0, true) == false`; `(true, 0, 1, true) == true`; `(true, 0, 1, false) == false`; `(false, 0, 0, false) == true`.
- [ ] **Step 2:** FAIL. **Step 3:** implement Core + Unity. **Step 4:** PASS + suite + builds.
- [ ] **Step 5 (in game):** cameras 1–3, "Thigh off" → "Thigh 1": both hands sink in, no seam at knee/hip, `timing` still scene ≈ breasts-still level after 1 s; a crossed-legs pose: the upper thigh flattens the lower; capture before/after.
- [ ] **Step 6:** Commit `feat: thigh area and leg capsules`.

### Task 8: Butt area

**Files:**
- Create: `src/BustSquish/Unity/ButtArea.cs`; Modify: `SquishController.cs`
- If Task 1 ruled "via bone": Create `src/BustSquish/Unity/ButtRoots.cs` (mirrors `BreastRoots` on the measured bone, firmer `BreastMove` params from `Settings.Area(Butt).GiveWay`).

**Interfaces:**
- Consumes: Task 1 ruling, `SelectArea` (butt seeds/stops; claimed = thigh core so the crease belongs to the thighs — order: Breasts, Thighs, Butt), `Area`.

- [ ] **Step 1:** Implement; give-way only from the measured bone, never on a DynamicBone-driven one; skin-only otherwise.
- [ ] **Step 2:** Suite + builds.
- [ ] **Step 3 (in game):** camera 4, "Ass off" → "Ass 1": hand sinks in, cheek yields a little and springs back firmer than a breast; no seam at the crease; the dent rides on the jiggle (move the character / play an animation: no tremble); still scene rests.
- [ ] **Step 4:** Commit `feat: butt area`.

### Task 9: Clothing on butt and thighs

**Files:**
- Modify: `src/BustSquish/Unity/Clothing/Garments.cs`, `ClothingTab.cs`, `SquishController.cs`, areas

**Interfaces:**
- Consumes: `GarmentSettings.AreasOf`, `BodyMesh.AddSection`.
- Garment meshes are shared per renderer per character: one part `BodyMesh` per garment renderer; each area it belongs to adds a section over the garment vertices weighted to that area's bones (breasts: today's chest bones; thighs: thigh seed bones; butt: butt seed bones + `cf_J_Kosi02_s`). Each area binds and applies only its own sections, with its own body section's offsets; PushUpAI originals stay a breast-area matter.
- Clothing tab: per garment, an "Also follows" row with toggles for the areas not in its slot default; writes `AddAreas`. Bottoms, pantyhose, socks are listed like tops.

- [ ] **Step 1:** Implement.
- [ ] **Step 2:** Suite + builds.
- [ ] **Step 3 (in game):** pantyhose + tight bottom on the test character: "Thigh off → 1" and "Ass off → 1" — fabric follows, no skin through (`skinout` through ≤ today's breast level); a top-slot swimsuit with the Butt override follows on the butt; an ignored garment unchanged; breasts with a top unchanged vs Task 5.
- [ ] **Step 4:** Commit `feat: clothing follows on butt and thighs`.

### Task 10: Finish

**Files:** `src/BustSquish/Unity/DebugDraw.cs`, `README.md`, `DevCommands.cs` (`state`/`timing` per area)

- [ ] **Step 1:** Debug drawing shows every area's region; `state` and `timing` report per area.
- [ ] **Step 2:** README: areas, switches, settings sections, "Also follows", legs pressing each other, limits (no thigh give-way, skirts left alone).
- [ ] **Step 3 (in game):** full pass: breasts promo 7/9 cost and look vs v0.2.2; legs together still scene ≈ 1.2 ms; animated scene `2026_0724_1945_26_232` no breakouts; old scene `2025_0830_1129_39_056` loads clean.
- [ ] **Step 4:** Suite green, release build contains no dev strings, commit `docs: butt and thighs`.
