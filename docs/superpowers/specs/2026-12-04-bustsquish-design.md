# BustSquish — design

Status: draft, awaiting the user's approval (approach A chosen in conversation 2026-12-04; clothing deferred, compressibility and per-character switch added the same day).

## Why
In StudioNEOV2 the breasts are moved only by the bust DynamicBones (`DynamicBone_Ver02`, bones `cf_J_Mune*`). When an
arm collides, the whole breast gets pushed aside, and only while FK/IK is off. Nothing squishes: a hand, arm or
other object pressing into the breast should dent the surface, and the tissue should bulge out around the contact.
Goal: realism in Studio scenes.

The user tried this before with their own HS2BoobyGrip plugin, which didn't work. This plugin is a fresh start and
does not reuse or copy anything from it.

## Goals
- Visible local deformation of the breast surface wherever a collider presses in: a dent the shape of the
  collider (finger-sized dents included), soft falloff around it, and bulging tissue so the volume looks conserved.
- Works with everything that has a collider: DynamicBone colliders (arms and hands of every character),
  Unity colliders (sphere, capsule, box, convex mesh) on characters and Studio items, and finger capsules that
  the plugin generates itself (HS2 has none).
- Works whether FK/IK is on or off: the deformation runs after skinning and never depends on the native bust collision.
- Keeps the existing DynamicBone jiggle: the plugin adds deformation on top and does not replace the bust physics.
- Stable in stills (no jitter) and in animation (no popping); the dent springs back smoothly when contact ends.
- Cost: about 0 when nothing touches the breasts; target ≤ 1.5 ms per character in contact.
- The breast may compress: the pushed-in volume does not have to come back 1:1 as bulge. How much comes back is a setting.
- On/off per character at runtime in Studio.

## Non-goals (v1)
- Clothing does not deform with the body in v1 (a bra or top can clip). The user wants it later, so the design must not block it (see Clothing, later).
- No own dynamics (inertia, wobble from the squish itself). The motion still comes from DynamicBones.
- No deformation of other body parts (buttocks, belly, thighs). The code should not block this later.
- Main game / H-scenes: Studio only for v1.
- Non-convex mesh colliders: only if they turn out to be cheap enough (builder's call). Otherwise skipped.

## Anti-goals (failure even if it "works")
- Visible seams or lighting jumps at the edge of the deformed area.
- Breaking other plugins that touch the body mesh or its material (overlays, wetness, PregnancyPlus, ABMX,
  MeshDeformer, PhysicsEngine), or an FPS drop when nobody is touching anything.
- A breast that explodes, jitters or stays dented.

## Approaches considered
- **A — CPU surface deformation with mesh writeback (chosen).** Each frame, skin only the breast-region vertices
  on the CPU, push those inside colliders to the collider surface, spread the displacement smoothly, add a
  volume bulge, convert the offset back into bind-pose space and write it into a private copy of the body
  mesh. Detail as fine as the mesh; independent of FK/IK; the risk is coordinating with other mesh-writing plugins.
- **B — extra "squish bones".** Re-rig the breast with 30–60 helper bones and only move bones at runtime.
  Very cheap and compatible, but coarse: no finger dents, no tissue bulging between fingers. Rejected for detail.
- **C — volumetric soft body (PBD/FEM).** Most realistic in motion, but replaces DynamicBone jiggle, hard to keep
  stable, highest cost and tuning effort. Rejected for v1; could be layered on A later.

## How (approach A)

### Per character, on load / body change
- Body renderer: `ChaControl.cmpBody.targetCustom.rendBody` (SkinnedMeshRenderer). Female characters only (sex != 0),
  like the native bust physics.
- Clone its `sharedMesh` once into a private mesh (MarkDynamic) and assign it to the renderer. Keep the original
  vertex/normal arrays as the rest state.
- **Region:** vertices whose summed skin weight on the bust bones (`cf_J_Mune*`, incl. nipple bones) exceeds a
  threshold, per side (L/R). Plus a pinned boundary ring that is never displaced, so the edge cannot seam.
  Build mesh adjacency (vertices welded by position, so UV/normal splits move together), per-vertex area, and the
  triangles touching the region (for local normal recomputation).
- Rebuild when the renderer's mesh is replaced (character reload, body change, another plugin swapping the mesh).

### Per frame (LateUpdate, after the bust DynamicBones)
1. **Skin** the region on the CPU from the live bone matrices and bind poses, including active blendshape deltas
   for those vertices. This gives the current world positions including jiggle, ABMX scaling and the pose.
2. **Gather colliders** whose bounds overlap the breast's bounds: DynamicBoneColliders, Unity colliders, and the
   plugin's own finger capsules. Exclusions: colliders on the character's own torso/breast/body bones; on the own
   character only arm, hand, finger and leg chains count. Colliders on other characters and items count fully.
3. **Contact:** each vertex inside a collider (plus a small skin thickness) gets a target on the collider's surface.
4. **Spread:** a few relaxation iterations over the mesh adjacency. Contact vertices are held at their targets, the
   boundary ring stays at zero, and the rest follows smoothly. A softness setting controls how wide.
5. **Volume:** estimate the volume pushed in (displacement · normal · area) and give a configurable share of it back as an outward bulge in a ring around the contacts (setting "bulge share": 0 = the breast only compresses, 1 = all of it bulges out; default about 0.5). The bulge is kept out of the colliders too.
6. **Temporal smoothing:** ease each vertex's offset toward its target (a fast press, a softer release) so contact
   changes never pop.
7. **Write back:** convert each world offset into bind-pose space with the inverse of the vertex's blended skin
   matrix (3×3), add it to the rest vertex, recompute normals only for the region's triangles (also converted to bind
   space), and upload. With no offset left, restore the rest data once and skip uploading.

### Clothing, later
Kept apart on purpose: the solver produces a world-space offset field over the breast region (steps 1–6), and a separate writer applies it to a mesh (step 7). v1 has one writer, the body. A later clothing writer maps each garment vertex near the breast to the body surface at rest (nearest region vertices plus its height above the skin) and applies the same offset, so the cloth follows the dent and the bulge. Nothing in v1 may assume that the body is the only mesh that receives the field.

### Finger colliders
The plugin keeps capsules along each finger segment and the palm. They are internal shapes, not Unity colliders,
so they cause no physics side effects. Radius is configurable.

### Settings (BepInEx config)
Master enable; softness / spread width; bulge strength; skin thickness; max dent depth; press and release speed;
bulge share; finger capsules on/off and radius; collider sources on/off (DynamicBone, Unity, fingers); debug draw of the region
and colliders. No new hotkeys.

### Per character switch
In Studio's character state panel (via HS2API, already installed) a toggle "Bust squish" per character, on by default. Switching off restores the rest mesh at once. The state is saved with the scene (ExtensibleSaveFormat through HS2API), so a scene reloads with the same switches.

### Coexistence with other plugins
- ABMX and other bone scaling work automatically, because skinning uses the live bones.
- Blendshape plugins (e.g. PregnancyPlus) work if the region skinning includes blendshape deltas.
- If another plugin replaces the body mesh, rebuild from the new mesh.
- If something else writes the same mesh's vertices every frame, detect it, log once, and stand down for that
  character instead of fighting.
- Every failure disables the plugin for that character and logs the error. The game never breaks.

## Testing
- **Unit tests (xunit, net472):** the pure math, without Unity: collider closest point and penetration
  (sphere/capsule/box), bind-space inverse of a blended skin matrix, relaxation with pinned contacts and boundary,
  volume bulge conservation, and easing.
- **In-game:** a dev job file (like AnimBrowser's `run-studio.ps1` harness) loads a test scene and spawns a test
  sphere/capsule that presses into the breast at fixed depths. It captures images through StudioLink
  (`mcp__studio__capture`) and logs per-frame timing. A run without contact checks for zero cost.
- **Studio rules:** start or quit Studio only when it's my own instance; quitting needs a confirmation (`quit` twice);
  leave Studio running after the final check.

## Repo and build
`H:/Dateien/Dokumente/Repos/BustSquish` (local git). Layout and build follow StudioPerformance:
`src/BustSquish` (net472, BepInEx 5.4.21, UnityEngine.Modules 2018.4.30, IllusionLibs HS2 Assembly-CSharp),
`tests/BustSquish.Tests`, `scripts/run-studio.ps1`. Installed to `BepInEx/plugins/BustSquish/BustSquish.dll`.

## Left to the builder
Exact region weight threshold, relaxation scheme and iteration count, bulge ring shape, collider broadphase,
whether to recompute tangents, and the default values. The first in-game step is a spike to confirm the
writeback path (static dent visible, no seam, timing) before building the full pipeline.
