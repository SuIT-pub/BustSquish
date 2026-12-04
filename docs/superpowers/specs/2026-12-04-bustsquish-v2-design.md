# BustSquish v2: the breast gives way

Status: draft, awaiting the user's approval. Approach A was chosen in conversation on 2026-12-04, after v0.1 was
merged into `main`.

## Why
v0.1 dents the surface locally, but the breast itself stays where it is. The user changed Luna's pose (forearm across
one breast, hand on the other) and found the result looks very odd:
- The forearm sits deeper than the dent may go (2× Max depth), so it cuts through the breast with a steep edge.
- The own upper-arm colliders are much thicker than the visible arm (`HS2_Colliders_cf_J_ArmUp02_*` from a collider
  mod and the game's `cf_J_ArmUp02_s_*`). They dent the side of the breast where no arm touches it.

A real breast mostly moves out of the way and only flattens where it cannot move further. Pressure from below lifts
it, pressure from the left pushes it to the right. In the user's words: "So wie eine echte Brust sich halt verhalten
würde."

The user runs the breasts on physics (DynamicBone) even with FK/IK on. They pointed to HS2PE's module that sets force
and gravity on the breasts as a model.

## Goals
- A contact pushes the whole breast in the direction of the pressure. The breast keeps its jiggle, and when the
  contact ends it springs back through the breast's own physics.
- Division of work: the breast gives way as far as its physics lets it (stiffness, elasticity, move limit), and the
  v0.1 dent takes what is left. A setting controls how readily the breast gives way.
- Grip: a hand resting on the breast and moving takes the breast along a little before it slips out of the hand
  (user: "Wenn man die Hand vorne auf die Brust legt und die Hand dann anhebt, würde die Brust auch etwas
  hochwandern bevor sie aus der Hand fällt"). Firmer pressure holds better. This holds for everything that touches,
  not only hands. A setting controls the grip (0 = slides off as without grip).
- The own character's arm and hand colliders match the visible arm, so that contact starts where the skin visibly
  touches.
- Works in FK and IK as long as the breast physics runs. This is the user's setup.
- Coexists with HS2PE: whatever force or gravity a user sets there stays in effect, and BustSquish adds its share on
  top.
- Cost stays within the v0.1 frame budget. With nothing touching, the added cost is about 0.

## Non-goals (v2)
- Breasts with their physics turned off, for example posed purely with breast FK: there is nothing to push. Those
  breasts only get the v0.1 dent.
- Rebuilding the breast physics or replacing DynamicBone.
- Clothing (still later, as in v1).
- The other body parts (buttocks and so on). The hip DynamicBones are built the same way, so the code should not rule
  them out.

## Anti-goals
- A breast that drifts away, oscillates or keeps moving while nothing changes.
- A breast pushed away by a collider that does not visibly touch it.
- Overwriting the force or gravity values the user set in HS2PE, or leaving our force behind when the plugin, the
  character or the contact goes away.
- The v0.1 failure modes coming back: tearing, crumpling, jitter.

## Approaches considered
- **A: feed the contact force into the breast physics (chosen).** Each step, `DynamicBone_Ver02` adds
  `Gravity + Force` to every particle of the breast chain, and elasticity and stiffness pull the chain back to the
  pose. BustSquish sums the dent per breast into one push vector and adds it to `Force`. When the breast gives way, the
  dent gets smaller and so does the force: the breast settles where the push balances its spring. Whatever the physics
  does not let it move, the dent takes. Jiggle and rebound come for free and match the character's breast settings.
  Cost: the reaction lags one frame, and our share has to be layered on top of the user's own force.
- **B: hang our own hidden colliders into the breast physics' collider list.** This is how the game already behaves
  (only the particle point is pushed out, rigidly; broad contacts such as a forearm are caught badly), and the user
  is unhappy with exactly that. Rejected.
- **C: our own spring, moving the breast bones after the physics.** Full control, but it runs a second physics
  system next to the breast's own. The rebound would not match the jiggle and the move limits would be ignored.
  Rejected.

## How (approach A)

### The push per breast
- Each update the v0.1 solver already knows every region vertex that sits inside a collider and the vector that
  moves it out (the contact push, before the falloff spreads it).
- Per side (the region already knows left and right), sum the pushes weighted by vertex area. That gives one vector:
  its direction is where the collider pushes the breast, its size how much is in contact.
- `Force` per side = push × "Give way" setting, limited to a maximum. It is smoothed over time like the v0.1 easing
  (fast in, softer out), so a contact flickering on and off does not shake the breast.
- The force is written to the side's `DynamicBone_Ver02` (`ChaControl.GetDynamicBoneBustAndHip(BreastL/BreastR)`)
  after the solve. It takes effect in the next physics step, so the breast moves next frame, the dent shrinks and the
  force with it: the loop settles by itself.
- Units are a builder's call. The force is applied per physics step and scaled by `ObjectScale`, so the mapping from
  push to force must be measured in game: a set push should give a set displacement at the default "Give way",
  independent of frame rate.

### Grip (static friction with anchors; chosen in conversation over a rigid attach and a speed-based drag)
- Every shape knows its source (collider, finger or arm capsule) by a stable id. Per side and source, the contact
  centroid on the breast (area-weighted over the groups that source pushes) is the contact point.
- When a source starts touching a side, two anchors are stored: the contact point in the source's local space
  (it moves with the hand) and in the local space of the breast's root bone (it moves with the breast).
- Each update, the gap between the two anchors in world space, projected onto the plane across the push
  direction, is the drag. Tangential force = drag × grip stiffness, limited to Grip × the size of that source's push
  force (Coulomb). Over the limit the anchors slip: the breast anchor is moved along so that the drag sits exactly at
  the limit.
- The tangential force is added to the side's force share, so it goes through the same easing, limit and layering.
- When a source stops touching, its anchors are dropped and its part of the force eases out: the breast falls back.
- Only the breast as a whole is dragged. The skin under the hand does not shear locally (could come later).

### Layering with other plugins (HS2PE)
- BustSquish never takes over `Force`. Each update it removes the share it added last time and adds the new one, so
  a value another plugin sets in between is kept.
- If `Force` is not the value BustSquish wrote last time (HS2PE or another plugin wrote it, possibly every frame),
  the current value counts as the new foreign base and our share is only added on top. Nothing is subtracted from a
  value someone else wrote. (My call.)
- The contact push for the force is taken before the v0.1 dent limits apply (Max depth, fading out deep contacts),
  so that a deep forearm pushes hard instead of being ignored. (My call.)
- When contact ends, the character is reloaded or deleted, the per-character switch is turned off or the plugin is
  disabled, our share eases out to zero and is removed.

### Own arm and hand colliders
- Like the v0.1 finger capsules: capsules along upper arm, forearm and hand of every character, fitted to the visible
  arm. A builder's call how: radius from the body mesh around the bone (measured once per character) or a fixed table
  per bone; whatever matches the mesh in the debug view.
- For the owner's own breast, the plugin ignores the owner's own DynamicBone and Unity colliders on arm and hand
  bones (`cf_J_ArmUp*`, `cf_J_ArmLow*`, `cf_J_Hand*`, including the `HS2_Colliders_*` copies) and uses the fitted
  capsules instead. Whether other characters' arm colliders are replaced the same way is a builder's call after a
  look at them in game: replace them if they are just as oversized.
- The game's own collision of the breast physics with its collider list is left alone.

### Settings (new)
- Shape > "Give way" 0..1, default to be tuned in game: how readily the whole breast moves (0 = v0.1 behaviour, only
  the dent).
- Shape > "Grip" 0..1, default to be tuned in game (0 = no grip).
- Colliders > "Fitted arm capsules", on by default.

### Per frame order
DynamicBone (with last frame's force) → BustSquish solve (dent, push per side) → new force written for the next step.

## Testing
- Unit tests (Core, no Unity): grip anchors (stick below the limit, slip at the limit, drop on release, only the
  tangential part counts), push summation per side (area weighting, direction, left/right separation),
  force easing and limit, the layering bookkeeping (add, remove, a foreign value set in between survives), and
  capsule fitting from a sample cross-section of the real body mesh (`body_luna.txt` already holds the vertices).
- In game (own Studio instance, the dev job and StudioLink as in v0.1):
  - the user's pose (forearm across the breast, hand on the other): the breast is pushed aside, with no edge where
    the forearm crosses;
  - a probe from below lifts the breast, a probe from the side pushes it away;
  - grip: a probe pressing on the front and then moving up takes the breast up a little before it slips; with Grip 0
    it slides off;
  - releasing: the breast springs back and settles;
  - HS2PE force set by hand: still in effect while squishing and after release;
  - debug view: the fitted capsules lie on the arm, and the side of the breast is no longer dented where no arm
    touches.
  - Timing with contact and without, as in v0.1.

## Left to the builder
- The push-to-force units, the grip stiffness, and the defaults for "Give way" and "Grip" (measured in game).
- How the arm capsules are fitted, and whether other characters' arms get them too.
- Whether the dent solver needs any change once the breast moves. The expectation is that it doesn't, because it
  reads the skinned positions after the physics.
