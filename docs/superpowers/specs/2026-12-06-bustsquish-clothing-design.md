# BustSquish clothing (Plus) and settings window — design

Status: draft, awaiting the user's approval (approach A+ and the window agreed in conversation 2026-12-06).

## Intent

Today BustSquish does nothing while a top or bra covers the breasts ("Skip covered breasts"). The user wants
the breasts to behave with clothes on as they do nude, with the clothing taking part:

- A top without a bra keeps the breast soft. The fingers rest on the fabric, not on the skin under it.
- Some garments hold the breast (a bra), others barely (a bikini, a tank top). The game cannot tell a bra from a
  bikini (same slot, free names, mod items), and mesh "thickness" does not exist (garments are single surfaces).
  So every garment's behaviour is set by the user in a window, once per garment, and holds wherever it is worn.
- Garments are not always on the skin: bikini strings span the cleavage and run under the breasts, a sweater
  spans from the underside of the breast to the belly, straps lie tight over the breast. A hand must press such
  free-hanging fabric in, not pass through it.

Business reason (user decision 2026-12-06): clothing is the paid **Plus** edition. Free (everything nude) is
published on Discord; the public Patreon post can show only clothed material. See README "Build" for editions.

## Goals

1. Clothing over the breasts follows the skin's dent and the breast's give-way (root-bone move).
2. Fabric that floats off the skin is pushed by hands, fingers and arms itself, and never ends up under the skin.
3. Where fabric lies on the skin, the fingers rest on it: the skin solve keeps a per-garment finger gap.
4. Per garment: stiffness (how much it holds the breast) and finger gap, plus "ignore". Set in a window.
5. A settings window opened from Studio's toolbar: all existing configuration values (Free and Plus) and, in Plus,
   the clothing tab.

## Non-goals

- Cloth simulation: no folds, no stretching back, a pressed string does not cinch the breast.
- Garments other than those whose mesh reaches the breast region (skirts, shoes, gloves are left alone).
- Accessories (may come later, same mechanism).
- Automatic bra/bikini detection or measured fabric thickness.

## Anti-goals

- Fabric visibly behind or inside the skin where it was outside before (worse than today's "nothing").
- A garment the user marks "ignore" changes in any way.
- The Free DLL containing any clothing code (it must not be switch-on-able).
- Frame cost that makes clothed scenes noticeably slower than nude ones (the existing frame budget applies).

## Approaches considered

- **A — fabric follows the skin:** every garment vertex near the breast is bound at rest to the body surface
  under it (nearest region vertices and its height above the skin) and gets the same dent. Cheap. Fails for fabric
  that floats off the skin (strings, the sweater's underside): a hand goes through it.
- **B — every garment solves against the colliders itself** (like the skin net): right everywhere, but 2–3× the
  cost and garments passing through each other or the body need their own rules.
- **C — only stop the skin poking through:** no dent in the fabric. Not what the user wants.
- **Chosen: A+** (user, 2026-12-06): A as the base, plus a cheap per-vertex collision of the garment against the
  same colliders the skin uses, never deeper than the skin under it. Free fabric is carried by the hand; fabric on
  the skin follows the skin's dent.

## Design

### Garments in play

Per character, after each rebuild (outfit change, clothes state change, coordinate load): every active
`SkinnedMeshRenderer` under `ChaControl.objClothes[slot]` (all slots) whose mesh has vertices within the binding
reach of the breast region takes part, unless the garment is set to "ignore". Renderers with a Unity `Cloth`
component are skipped. The garment's identity for its settings is slot + item id from the current coordinate
(`nowCoordinate.clothes.parts[slot].id`), with the list name kept for display. Half state (`objTopHalf`) counts as
its own renderer of the same garment.

Like the body (`BodyMesh`), each garment mesh is written in place when it belongs to this character alone,
otherwise into a private clone, and is restored when we stop.

### Binding (A)

At rest (bind once per rebuild, in bind-pose space like the body region): for every garment vertex within reach
(world: 40 mm above the skin), the nearest body region vertices (3, inverse-distance weights) and the height above
the skin along the skin normal. Vertices farther than the reach are not bound and never written.

Each frame, a bound vertex gets the weighted body offset of its skin vertices. The offset fades with height:
full on the skin (height ≤ 5 mm), down to 0 at the reach, so a string bridging the cleavage is not dragged by one
breast's dent. The breast's give-way needs nothing: it moves the root bones, which the garments are skinned to.

### Collision (the +)

After the follow step, every bound vertex is tested against the frame's shapes (the same `Shape` list the skin
solve uses, with the same fitted finger/arm capsules). A vertex inside a shape is pushed out along the shortest
way, but never below the skin: its height above the (dented) skin is kept ≥ the garment's finger gap. If the
shortest way out would take it below the skin, it is placed on the skin + gap instead (the skin under it is then
dented by the solve anyway, see below). Neighbouring vertices are carried along by one smoothing pass over the
garment's own edges (weights fall off within 15 mm), so a pressed string is a smooth dip, not a spike.

### Fingers on the fabric (gap)

The skin solve gets a per-region-vertex extra gap: the finger gap of the outermost garment covering that skin
vertex (covered = a bound garment vertex within 5 mm of the skin over it). It replaces today's global "Skin
thickness" where larger. So a hand on a tight top dents the skin by the gap less and visibly rests on the fabric.

### Stiffness

Per breast, the highest stiffness s (0–1) of the garments covering it. s = 0 behaves as nude. With s > 0 the dent
is shallower and the breast gives way more as a whole: the skin's dent depth is scaled by (1 − s) and the
remaining press is passed to the give-way (root-bone move), within its existing limits (max shift 40 mm, max turn
20°). Exact split is the builder's call, tuned in game; s = 1 means "no dent, all give-way".

### Settings and defaults

Per garment: Stiffness 0–1, Finger gap mm 0–20, Ignore. Defaults by slot when the garment has no entry: inner
top (slot 2, bra/bikini) stiffness 0.6, gap 1.5 mm; any other slot stiffness 0.1, gap 2 mm. Stored globally in
`BepInEx/config/BustSquish.clothing.json`, keyed `slot:id` (with the display name), written on change.

### The window

A toolbar toggle (KKAPI `SimpleToolbarToggle`, icon "BS") opens an IMGUI window, draggable, remembered position.

- Tab **Settings** (Free and Plus): every existing configuration entry, grouped as in the config file, with the
  same ranges; changes go through BepInEx `ConfigEntry` so the config file and Configuration Manager stay in step.
- Tab **Clothing** (Plus only): the selected character's garments in play, one row each: name, slot, stiffness
  slider, finger gap slider, ignore toggle, "default" button. Changes apply live.

### Editions

All clothing code lives under `Plus` folders (namespace `BustSquish.Plus`); the controller calls into it only
under `#if PLUS`. The window and its Settings tab are in both editions. In Free, "Skip covered breasts" works as
today. In Plus, covered breasts are squished with clothing; "Skip covered breasts" stays as an option (default off
in Plus).

### Dev and test

- Dev command `coord <file under UserData/coordinate>`: loads an outfit onto the first female
  (`OCIChar.LoadClothesFile`). Test outfits (user, Luna Clark): `Luna_Clark_Uniform_01`, `_03`, `_04`, `_06`,
  `Luna_Clark_Party`, `Luna_Clark_Casual` (files end in `.png.wbrename.raw`). The user's three example pictures
  (strap over the breast, bikini strings, sweater spanning under the breast) are among them.
- Dev command `clothes`: per garment in play: vertices bound, collided last frame, deepest push, settings.
- Offline tests (Core, pure math): binding weights and fade, collision push never below skin + gap, smoothing,
  stiffness split, settings store round trip and defaults.
- In game: Promo poses 2 and 7 (hands, crossed arms) in each test outfit; check fabric never behind skin, strings
  carried by the hand, fingers resting on tight fabric, ignore leaves the garment untouched.

## Left to the builder

- Data layout of bindings, smoothing implementation, exact fade curve, how the stiffness split feeds the give-way.
- Performance tuning within the existing frame budget; measure clothed vs nude with `timing`.
- Window look (follow the existing dark Studio style).
