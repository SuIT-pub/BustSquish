# BustSquish: butt and thighs — design

Status: approved by the user 2026-12-12 (approach A, clothing split, one-piece override, socks).

## Intent

BustSquish dents the breasts where hands, arms and other bodies press them, makes them give way, and has the
clothing over them follow. The user wants the same for the **butt** and the **thighs**: a hand on the butt or
on a thigh sinks in a little, as on the breasts, and tight clothing there follows the skin. Feedback on the
breasts has been good; this is the next body area people pose hands on.

## Goals

1. **Thighs** dent under what presses them, all round (outer and inner side), from the hip to just above the
   knee. No give-way.
2. **Butt** dents under what presses it, cheeks down to the crease below them, and **gives way** a little by its
   own bones: firmer than a breast (moves less, springs back quicker).
3. What presses: everything that presses the breasts today (own hands and arms, fingers, other characters,
   colliders), **plus the character's own other leg** (crossed legs, thighs pressed together) — on by default.
   The other leg presses as capsules fitted to the thigh and lower leg, like the fitted arm capsules.
4. **Clothing follows** where it is tight: the breast area takes the slots **top** and **inner top** (as now);
   butt and thighs take **bottom**, **inner bottom** and **pantyhose** (user's split), plus **socks** (user decision:
   thigh-high stockings reach the thigh; short socks never reach the region and are skipped by the geometry
   anyway). Per-garment settings (stiffness, hold, finger gap, ignore, presets) work there as for tops.
5. Each area only costs while something touches it, and rests like the breasts in a still scene (pose and
   pressers unchanged for a second). A hand on the thigh does not recompute the breasts.
6. Per character, each area can be switched on and off. Reset, Freeze and "Reset all characters" cover all areas.

## Non-goals

- Skirts (loose, the game's own skirt behaviour is the problem — maybe a separate plugin).
- Give-way for the thighs.
- Character presets for butt/thigh in this round (my call: presets stay breast-only; butt/thigh use the global
  area settings — can follow later, same mechanism).
- Other areas (belly, calves, arms).
- Renaming the plugin.

## Anti-goals

- Anything that makes the breasts worse or more expensive than v0.2.2.
- Constant cost with legs together in a still scene (thigh-on-thigh must rest like everything else).
- Skin showing through tight bottoms or pantyhose where it did not before.
- A garment marked "ignore" changing in any way; the PushUpAI handling of tops changing.

## Constraints

- HS2 body bones (measured on Luna, 2026-12-12):
  - Thighs: `cf_J_LegUp01_s` / `LegUp02_s` / `LegUp03_s` and `cf_J_LegUpDam_s`, per side `_L`/`_R`.
  - Butt: `cf_J_Siri_s_L/R` (about 317 vertices each, weak weights — average about 0.13); most of the butt skin
    is carried by `cf_J_Kosi02_s` and `cf_J_Kosi01_s`. The game jiggles the butt through a DynamicBone_Ver02 on
    `cf_J_SiriDam_L/R` (on by default).
- The dent must follow the game's butt jiggle (as it follows breast physics now).
- Clothing slots 0..7 = top, bottom, inner top, inner bottom, gloves, pantyhose, socks, shoes (Wardrobi layers
  carry the same slot numbers).
- Existing user data must keep working: `BustSquish.clothing.tsv`, character presets, scene/card data,
  the `.cfg` keys.
- Dev tools only in builds with `-p:DevTools=true`; game test data stays local.

## Approaches

- **A) Areas inside the existing controller (chosen).** One controller per character holds a list of areas
  (breasts, butt, thighs). Each area has its own skin selection, solver and give-way (breast as now, butt
  firmer, thighs none). Shared: collider gathering, still-scene rest, frame budget, reset/freeze, garment
  binding. Costs the largest refactor (pull the breast-specific parts — left/right side, root bones, clothing
  logic — out of the controller), after which each area is cheap. Only approach that keeps leg-on-leg and
  hand-on-butt cheap and the code maintainable.
- **B) One solver over everything.** Extend the skin selection; fastest to build, but every touch anywhere
  solves the whole surface and all areas only rest together. Rejected: costly with legs in animations.
- **C) A copied component per area.** Quick start, but colliders gathered three times and every fix made three
  times. Rejected.

## Decided with the user

- Approach A.
- Butt gives way by its own bones, firmer than a breast.
- Thighs: dent only. Own other leg presses, on by default (the still-scene rest takes care of the cost).
- Tight clothing follows on butt and thighs; skirts left out.
- Clothing split by slot: top + inner top → breasts; bottom + inner bottom + pantyhose → butt and thighs.

## Design

**Area.** An area is a skin selection (vertices, a mask of how far each may move, a left/right side), a solver
over it, an optional give-way, its tuning, and the garments bound to it. The breast area is today's behaviour
unchanged. Each area keeps its own "settled" state; the controller's still-scene check runs per area, so a
moving hand on the thigh leaves the breasts resting.

**Skin selection.**
- Thigh: vertices weighted to the `LegUp*_s` / `LegUpDam_s` bones of a side, with the existing banded fade at
  the edges; cut off a little above the knee (`LegKnee*` weights) and below the hip crease so it does not
  overlap the butt.
- Butt: seeded by the `Siri_s` weights and grown across the skin by distance (the existing band mechanism),
  because the weights alone are too weak to outline the cheek; bounded towards the thighs and the crotch.
- Overlap between butt and thigh at the crease: each vertex belongs to one area; the border fades to fixed.

**Butt give-way.** Driven on the butt's own bones like the breasts' roots, firmer. Early in the build I measure
whether moving those bones moves enough skin (weights are weak). If not, the butt gives way through the skin
solve only (a wider, softer dent), with no bone move. Either way it must follow the game's jiggle and never
fight it.

**Leg capsules.** Each character gets capsules fitted to thigh and lower leg (measured from the mesh like the
arm capsules). They press the **other** leg's thigh area and, as now with everything, other characters. A leg
never presses its own thigh.

**Clothing.** A garment binds to the areas its slot belongs to (above). Its existing per-garment settings
apply in every area, plus the per-garment area override (see Resolved). The clothing tab lists bottoms/pantyhose/socks like tops; garment presets apply as they
are (my call: no new presets now). Tops keep the PushUpAI handling; bottoms bind against the body bones
directly.

**Settings.**
- Per character (Character tab): one switch per area — Breasts / Butt / Thighs — saved with scene and card.
  Missing data in old scenes/cards = breasts as saved, butt and thighs on.
- Global (Settings window, `.cfg`): the Shape and Timing values per area (Breasts keep their current keys;
  Butt and Thighs get their own sections with firmer defaults), plus "Legs press each other" (on).
- Debug drawing shows all areas' regions.

**Cost.** Each area solves only while touched and rests in still scenes. Measured target: a still scene with
legs together and a hand on the butt costs no more than a still scene today (about 1 ms); moving one area
costs about what moving breasts cost now, for that area only.

## Left to the builder

- Exact region boundaries (knee cut, crease, crotch) — tuned in game with the user's test scene (cameras 1–3
  thighs, 4 butt; poses "Test/Thigh off → Thigh 1", "Test/Ass off → Ass 1").
- Firmer default values for butt and thigh.
- How areas share the frame budget.
- Internal names and file layout.

## Resolved with the user

- **One-piece garments** (swimsuits, bodysuits, leotards in the top slot): the slot decides a garment's default
  areas; per garment the Clothing tab can add areas ("also follows: butt / thighs", and "breasts" for a bottom
  that reaches up). Saved with the garment's other settings.
- **Socks** count for the thighs (thigh-highs).

## Testing

- Unit tests for the new pure logic (area selection boundaries on recorded meshes where available, per-area
  still-scene rest, slot→area mapping, old-data defaults).
- In game: the user's test scene, off → 1 pose switches for thighs and butt, nude and clothed (pantyhose,
  tight bottoms), legs crossed, an animated scene; breasts re-checked against v0.2.2 (look and cost).
