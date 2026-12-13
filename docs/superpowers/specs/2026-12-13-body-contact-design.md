# Body against body: fitted shapes and a shared dent

## Why

Two characters pressing breasts or butts together (user's scene, PoseBrowser groups Besties 08/01/20) show a
gap of up to a few cm, and usually only one side dents. Measured (dev `hitfit`): the game's hit colliders that
stand for the other body (`cf_hit_Siri_s_L/R`, `cf_hit_Mune02_s_L/R`, `cf_hit_LegUp01_s_L/R`, `cf_hit_Kosi02_s`)
stand out of the skin by up to 45-53 mm. `cf_hit_Siri_s` hangs under `cf_J_Siri_L/R`, the bone the butt's
give-way moves, and `cf_hit_Mune02_s` under the breast bones the breast's give-way turns: the side that gives
way first pushes its own collider into the other side.

## Goal

- Body against body: the skins meet, no visible gap (left: the fit error of the shapes, aim under 10 mm).
- Both sides dent, each by its share of the overlap, whatever order the characters are solved in.
- Giving way never pushes the other body.

Non-goals: skin against the other's actually dented skin (approach B); skirts; hair; male characters.

## Approaches

- **A (chosen by the user):** fitted shapes for breasts and butt cheeks of every character, a shared dent.
- B: the other's real, dented skin as the surface. Exact, far more costly, largest rebuild.
- C: shrink the game colliders and detach them from the give-way bones. Fast, still coarse, asymmetry stays.

## Design

1. **Fitted body shapes** (new `BodyShapes`, like `LegCapsules`): per character, measured once per body mesh from
   the undented rest mesh (`BodyMesh.RestVertices` where built, else the shared mesh) skinned in the current pose:
   - each butt cheek: a sphere fitted (least squares) to the skin points weighted over 0.5 to `cf_J_Siri_s_L/R`,
     carried by `cf_J_SiriDam01_L/R` (follows the game's jiggle, not our give-way bone `cf_J_Siri_L/R`);
   - each breast: a sphere fitted to the skin points weighted over 0.5 to the breast bones (`cf_J_Mune*` of that
     side), carried by `cf_J_Mune00_t_L/R` (the parent of the root our give-way turns; the breast's jiggle is not
     followed).
   They press only **other** characters' areas (breasts, butt, thighs), tagged with their own `Part` range.
2. **Game hit colliders of other characters are skipped** for body contact when fitted shapes are on: `cf_hit_Siri*`,
   `cf_hit_Mune*`, `cf_hit_LegUp*`, `cf_hit_Kosi*`. Fitted leg capsules (already there) stand for the thighs. The
   existing **Fitted arm capsules** option switches all fitted shapes (its text says so).
3. **Shared dent:** a wrapper `SharedShape(inner, share)` scales every push of the inner shape by `share`
   (`Push` and `PushAlong`: p + (target − p) × share). Shapes standing for a soft area of another character press
   with share 0.5: the fitted breast and butt spheres, and the thigh capsules (not the calf), when that character
   has the area on; else 1. Two overlapping soft bodies then dent half each and the skins meet.
4. Clothing over the areas uses the same shapes (it already does), so fabric meets fabric the same way.

## Left to the builder

The exact weight thresholds and fit method (least-squares sphere; fall back to centroid + median distance when the
fit is degenerate); bounds checks; dev command to report fit error (extend `hitfit`).

## Checks

- Unit: `SharedShape` halves the push of a sphere and a capsule (`Push`, `PushAlong`); the sphere fit recovers a
  known sphere from points on part of its surface.
- In game, Besties 08 / 01 / 20: gap between the butts (and the breasts in a breast pose) under ~10 mm; both sides
  dent within a few mm of each other; no flicker (dev `meshwob`); cost about the same.

## Ruling during the build

Measured with the butts pushed 20-60 mm into each other: spheres left behind by the give-way kept a 6-9 mm gap
(both sides dented half and also moved away whole). Now a cheek's sphere is shifted by as much as its pressed skin
moved with the give-way (bone move × how much that skin follows, ~0.3), and a breast's sphere is carried by the
root the give-way turns (cf_J_Mune00_L/R). Giving way moves away from the press, so the other side presses less:
it settles (measured 3.7 / 3.0 / 0.8 mm gap, dents within 1 mm of each other, no flicker).
