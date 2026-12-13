# Body Contact Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Two characters' breasts, butts and thighs meet without a gap and both dent, each by half.

**Architecture:** Core gets a `SharedShape` wrapper (scales pushes), a least-squares `SphereFit`, and a filter for the
game's body hit colliders. Unity gets `BodyShapes` (fitted breast and cheek spheres per character, carried by bones
our give-way does not move) and the gather skips other characters' body hit colliders and wraps shapes standing for
another character's soft area in `SharedShape(0.5)`.

**Tech Stack:** C# net472, Unity 2018 (HS2), xUnit tests in tests/BustSquish.Tests.

**Spec:** docs/superpowers/specs/2026-12-13-body-contact-design.md

## Global Constraints

- Dev-only code under `#if DEVTOOLS` or in DevCommands.cs; release DLL has no dev strings.
- Existing option **Fitted arm capsules** (`UseFittedArms`) switches the fitted body shapes; no new config entry.
- World units: 10 = 1 m.

## Review Focus

- A character whose area is off (or BustSquish off for her): her shapes press others fully (share 1), no half dents.
- Own body: her own spheres never press her own areas.
- A character without a built body / missing bones: no shapes, no exceptions.
- Body mesh swapped (clothes state, load): spheres re-measured.
- Clothing over the areas: garments use the same shapes (fabric meets fabric).

---

### Task 1: SharedShape

**Files:** Modify `src/BustSquish/Core/Shapes.cs`; Test `tests/BustSquish.Tests/SharedShapeTests.cs`

**Interfaces:** Produces `public sealed class SharedShape : Shape { public Shape Inner; public float Share; public void Set(Shape inner, float share); }`
(copies SourceId, Part, Fine; Bounds, Thickness, RaysFromOutside from inner; `Push`: inner's target scaled to p + (t − p)·share; `PushAlong`: same scaling of the exit point).

- [ ] Test `Sphere_HalfShare_PushesHalfAsFar` (point 20 mm inside a 100 mm sphere → target 10 mm out from p) and `PushAlong_HalfShare_HalfTheWay`; `Outside_NoPush`.
- [ ] Run, fail; implement; run, pass; commit.

### Task 2: SphereFit

**Files:** Create `src/BustSquish/Core/SphereFit.cs`; Test `tests/BustSquish.Tests/SphereFitTests.cs`

**Interfaces:** Produces `public static bool SphereFit.Fit(IReadOnlyList<Vector3> pts, out Vector3 center, out float radius)` (algebraic least squares; false under 8 points or singular; then caller falls back).

- [ ] Test `RecoversSphere_FromCapOfPoints` (points on a 60° cap of a sphere r 0.9 at (1,2,3), centre within 1 mm, radius within 1 mm); `TooFewPoints_False`.
- [ ] Fail, implement (solve 4×4 normal equations), pass, commit.

### Task 3: Body hit filter

**Files:** Modify `src/BustSquish/Core/ColliderFilter.cs`; Test `tests/BustSquish.Tests/EnclosingColliderTests.cs` (same file, new class section)

**Interfaces:** Produces `public static bool ColliderFilter.IsBodyHit(string name)`: true for names starting `cf_hit_Siri`, `cf_hit_Mune`, `cf_hit_LegUp`, `cf_hit_Kosi`.

- [ ] Test true/false cases; implement; commit.

### Task 4: BodyShapes in the gather

**Files:** Create `src/BustSquish/Unity/BodyShapes.cs`; Modify `Unity/ColliderGather.cs`, `Unity/SquishController.cs`, `Unity/Settings.cs` (description), `README.md`.

**Interfaces:** Consumes Tasks 1-3. Produces `BodyShapes.Collect(ChaControl chara, Box3 area, ShapePool pool, List<Shape> into, GripSources sources, float breastShare, float buttShare)`;
Part range 90..93 (breast L/R, cheek L/R); `ShapePool.Shared(Shape inner, float share)`.

- [ ] Measure per body mesh: rest positions skinned now; cheek points weight > 0.5 on `cf_J_Siri_s_L/R`, breast points weight > 0.5 summed on `cf_J_Mune*` bones of that side; fit spheres; store centre local to `cf_J_SiriDam01_L/R` / `cf_J_Mune00_t_L/R`.
- [ ] Gather: for every other character (not owner, not coincident) when `UseFittedArms`: add her spheres overlapping the area, wrapped in `SharedShape(0.5)` where her controller has squish on and the area on; skip her DB colliders with `IsBodyHit`. Leg capsules of other characters' thighs wrapped likewise (CollectLegs gets the owner).
- [ ] Build both configs, suite green, commit.

### Task 5: In game

- [ ] Besties 08/01/20 (dev `group`): gap under ~10 mm, both sides dent within a few mm, `meshwob` no flicker, cost about the same; extend `hitfit` with the fitted spheres' fit error. README limits line about bodies updated. Commit.
