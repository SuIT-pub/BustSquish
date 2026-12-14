# BustSquish

A BepInEx plugin for Honey Select 2 StudioNEOV2. Breasts react where something presses into them: a hand, fingers, an
arm, another character, an item. The whole breast gives way in the direction of the pressure (pressure from below
lifts it, pressure from the side pushes it across), and what it cannot give way dents the skin, with a little bulge
around the dent. A hand resting on the breast holds it a little when it moves, until the breast slips out.

The butt and the thighs dent the same way: a hand on the butt sinks in and the cheek yields a little (firmer than a
breast), fingers on a thigh sink into it, and her legs press each other where they cross or close.

## Install

Requirements: Honey Select 2 with BepInEx 5.4 and the usual mod pack plugins, in particular the HS2 Modding API
(KKAPI) 1.46.1 or newer with ExtensibleSaveFormat, and Sideloader. BustSquish runs only in StudioNEOV2.

Copy `BustSquish.dll` into `BepInEx/plugins` and start Studio. It is on for every female character right away; the
**Bust squish** button in Studio's left toolbar opens its window.

Optional, used when present: PushUpAI (see Clothing), HS2ClothesFit (see Coexistence).

## How it works

- For each female character, the plugin finds everything with a collider near her breasts. That covers
  DynamicBone colliders, Unity sphere/capsule/box colliders, convex mesh colliders, and capsules it lays along every
  character's fingers and palm.
- Skin inside a collider moves onto its surface and is held there (it does not slide across the collider). The skin
  around it sinks in with it, falling off smoothly with distance like elastic tissue: a fingertip pressed 6 mm pulls
  the skin 1–2 cm away about 1 mm in. How far the dent reaches is a length on the body ("Softness"), the same on the
  finely meshed nipple as on the rest of the breast. Nothing sinks deeper than the deepest contact pushes. Part of
  the pushed-in volume bulges out in a ring around the dent.
- The dent is written into the body mesh after DynamicBone has run, so it moves with jiggle, poses and animation.
  It eases in when something presses and springs back when it lets go.
- The nipple and areola move with the skin.
- **Give way:** how deep the contacts sit in each breast becomes one push. With the skin net (the default) the
  breast's root bone takes it: pressed near the tip the breast turns, near its base it slides. With the net off it is
  fed into the breast's own physics (DynamicBone `Force`), so the breast moves away and springs back with its own jiggle. "Give way" is the share of the
  depth the breast takes by moving (0.8: a hand pressing 10 mm moves the breast 8 mm, the skin dents 2 mm). Each
  contact counts with the share its skin follows the breast: an arm resting on the flank or in the fold under the
  breast barely moves it. The breast slides along the chest wall rather than into or off it: an arm pressing on the
  side of the breast from behind pushes it toward the middle. A collider deep in the breast (deeper than half its
  thickness) pushes it to the side most of the breast lies on: an arm through the lower half lifts it, an upper arm in
  its flank pushes it across. Contacts move a breast at most 30 mm, and at most 10 mm toward the other one (nothing
  keeps the two apart).
- **A hand pressed deeper than it is thick** (a finger, a forearm) stays in front of the skin: the skin under it
  moves with it as one sheet, along the way it presses, and keeps to the side the hand came from instead of tearing
  open or closing over it. Each breast takes its own way in, so a hand in the cleavage presses each into itself. The
  nipple rises with the areola instead of being pushed apart.
- **Loaded deep:** a pose or scene loaded with the arms already deep in the breasts (arms crossed over them, posed
  without the plugin) is pressed in as if the arms had come from outside: they are moved back to where they just touch
  the skin and eased in from there over a fraction of a second, all parts of an arm (and crossed arms) the same way.
  The breasts give way behind and beside them. When the pose is loaded over another, the arms are left out while
  Studio moves them there and come back together once they stopped.
- **Grip:** whatever touches a breast holds it by static friction. When the hand moves along the skin, the breast is
  dragged along until the friction limit (Grip × how hard it presses, at most about 1.5 cm of carry) is reached, then
  it slips. When the contact ends, the breast falls back. Friction on skin that barely follows the breast (the flank)
  barely holds it.
- **Fitted arm capsules:** the game and collider mods put colliders on the arms that are much thicker than the
  visible arm (upper arm 35–38 mm against about 26 mm of arm). The plugin fits capsules to every character's upper
  arm, forearm and hand from the body mesh and uses those instead. The upper arm capsule starts a quarter down the
  arm, clear of the armpit. A sleeve or glove makes them thicker by how far it lies out from the arm (measured on the
  worn clothes when they change, at most 20 mm), so the breast is pressed by the fabric and a sleeve does not sink
  into it. A sleeve that covers less than half of a segment (a short sleeve's end) does not count.
- **Body against body:** the game's colliders standing for breasts, butt, thighs and hips stand out of the skin by
  up to 50 mm, and the breast's and butt's move with the bones the give-way moves. Against another character the
  plugin uses spheres fitted to her breasts and butt cheeks and her fitted leg capsules instead, carried by bones the
  give-way leaves alone. Where both bodies dent (BustSquish on for both, the area on), each gives way by half the
  overlap, so the skins meet and both sides dent whichever is solved first. The spheres are a fit: the skins can
  still keep a few mm apart or overlap a little.
- **Still scenes:** once the pose, everything that touches the breasts and the settings have stayed the same for a
  second, the dent is kept as it is and nothing is computed until something moves again (a character touched in a
  still pose costs about as little as one that is not touched at all).
- **Other plugins:** the plugin adds its share to the breast physics only during the breast's own physics step and
  takes it out again right after. Force or gravity set by HS2PE (or anyone else) stays in effect and is never
  overwritten.

## Butt and thighs

- **Areas:** the butt (both cheeks down to the crease below them) and each thigh (all around, from the hip to just
  above the knee). Each area solves on its own: a hand on the butt costs nothing for the breasts, and each area rests
  on its own once nothing moves.
- **Butt:** the cheek gives way a little by its own bone (`cf_J_Siri`), on top of the game's butt jiggle, and springs
  back fast. The dent rides on the jiggle.
- **Thighs:** they only dent. Her own legs press the other thigh as capsules fitted to thigh and lower leg (setting
  **Legs press each other**); a leg never presses its own thigh or her butt. Other characters press them as they press
  the breasts.
- A still pose costs about as much as one without contact: after a second without movement every area rests.
- **Finer mesh:** the game meshes the butt and thighs about twice as coarse as the breasts (edges around 15 mm), too
  coarse for the skin to bulge between spread fingers. When something first touches them, BustSquish splits the body
  mesh there finer (edges around 5 mm; once, about 60 ms). New vertices take the mean of their neighbours' weights,
  UVs, normals and blend shapes, so the body looks the same at rest. The skin is solved at the game's resolution
  everywhere and at the finer one only within 15 mm of hands and fingers: legs pressing each other, other bodies and
  props dent it as coarsely as without the split, and cost about the same. A still pose rests as before. Switch
  **Finer mesh on butt and thighs** off per character to keep the game's mesh: the split is taken back at once.

## Studio

**Chara > Current State > BustSquish > Bust squish** switches the effect on or off for the selected characters. It is
saved with the scene and the card, together with the character's hand gaps and breast, butt and thigh presets (a character with none
of these set saves nothing).

The **Bust squish** button in Studio's left toolbar opens the window (translucent, in the Pose Browser's Glass look).
Point at any option to see what it does and what the ends of its range mean.

- **Character:** the selected character: BustSquish on or off for her, with a switch each for her **Breasts**,
  **Butt** and **Thighs** (saved with the scene and card; older scenes have all three on), her **breast, butt and thigh presets** (one card each, see Presets), and the **hand gap** per hand (0–20 mm): extra
  room the skin and the clothing keep from that hand, for a hand that sinks into the breast or lies under the
  fabric. Saved with the scene.
  **Finer mesh on butt and thighs** (on by default, saved with the scene) splits her body mesh finer there, see Butt
  and thighs; off takes it back.
  **Freeze** keeps her breasts, butt and thighs in the shape they have and computes nothing for her (for heavy scenes
  and animations); hands or legs that move then go through them. Not saved; loading a pose or changing her body mesh
  (clothing state) thaws her.
  **Reset** puts her breasts, butt, thighs and clothing back as the game draws them and builds the squish anew from
  how she is now, for skin or clothing that looks wrong.
- **Settings:** every setting below, for all characters, and **Reset all characters** (the reset above, for everyone).
  **Settings presets** on top saves or loads all of them at once (see Presets). Then one card per body area in body
  order: General, Breasts, Butt, Thighs (each with a preset picker for its global values), What presses (Colliders),
  and Debug last.
- **Clothing:** the garments the selected character wears, each with its own settings (see Clothing).

## Presets

Breasts, butt and thighs each have their own presets. A **breast preset** is a named set of the Breasts section's
values plus on/off; a **butt preset** or **thigh preset** a named set of the Butt or Thighs section's values (the skin
thickness stays the global one, on/off is the character's area switch). Pick one per character in the Character tab's
**Breasts**, **Butt** or **Thighs** card: the character takes a copy of its values, saved with the scene and card. Each
card has one preset row: the picker, then small buttons beside it. Move a slider and the card shows **(changed)**;
the **back arrow** goes back to the preset, the **disk** saves the values under a name of your own (a name field with
**Save** opens below), the **bin** deletes one of yours (characters using it keep their values).
A scene from another PC keeps its characters' values even when the preset is not saved here. **Global settings**
(no preset) uses the Settings tab's values.

The same presets work for the global values: the **Preset** picker in the Settings tab's Breasts, Butt and Thighs
cards sets that section's values to a preset's (**Custom** when they match none), the disk keeps the current global
values as a preset. (A breast preset that switches the character off, such as Off, is not offered
there.)

| Breast preset | |
|---|---|
| Standard | The default values |
| Defined | Sharp, deep dents: Softness 0.085, Give way 0.65, Skin thickness 0.72 mm, Max chest dent 0 |
| Soft | Wide, soft dents, the breast gives way readily: Softness 0.8, Give way 0.9 |
| Off | BustSquish off for the character |

Butt and thighs come with **Standard** (the default values of their sections).

**For new characters** (in the Settings tab's Breasts, Butt and Thighs cards, under the preset row) gives a preset to
characters added to the scene without one; characters that come with a loaded scene keep what it saved. (Before
0.3.3 the breasts' one was in General; its value is taken over on the first start.)

A **settings preset** holds every setting of the Settings tab at once (General, Breasts, Butt, Thighs, What presses,
Debug; not the window's position). Pick one in the **Settings presets** card to load it, the disk to keep the current
settings, **Defaults** to put everything back to the plugin's defaults. Characters' own presets stay as
they are. A setting added in a later version, which an older settings preset does not hold, keeps its value when
that preset is loaded.

A **garment preset** sets a garment's Stiffness, Finger gap and Hold (Clothing tab, per garment): Bikini (0, 1.5 mm,
0), Bra (0.6, 1.5 mm, 0), Push-up (0.6, 1.5 mm, 0.7), Top/shirt (0.1, 2 mm, 0), Thick top/jacket (0.3, 4 mm, 0).

Your own presets are kept in `BepInEx/config/BustSquish.presets.tsv`.

## Clothing

With **Skip covered breasts** off (the default), clothing over the breasts takes part, and so does clothing over
the butt and thighs. Which area a garment follows comes from its slot: top and bra follow the breasts; bottom,
panties, pantyhose and socks (overknees, thigh-highs) follow the butt and thighs. **Also follows** in a garment's
card adds the other areas, for a swimsuit or bodysuit in the top slot that also covers the butt. Skirts are left
alone: parts of a garment that swing on the game's skirt bones never follow.

- The fabric follows the dented and moved breast, and a hand or arm rests on the fabric instead of passing through
  it; the skin under it dents as if the fabric were not there. Fabric is never left behind the skin.
- Wardrobi layers count like the garment slots.
- Each garment has its own settings, kept wherever it is worn (every character, every scene) in
  `BepInEx/config/BustSquish.clothing.tsv`:

| Setting | Default | |
|---|---|---|
| Ignore | off | Leaves the garment exactly as the game draws it |
| Stiffness | bra 0.6, others 0.1 | How much it holds the breast: 0 dents like bare skin, 1 keeps its shape and the breast moves as a whole instead |
| Hold | 0 | For push-up tops: 0 the breast gives way as usual, 1 it stays put and only dents |
| Finger gap mm | bra 1.5, others 2 | Room between the fingers and the skin under the garment (how thick the fabric is) |

**Push-ups** come from the PushUpAI plugin, not from the garment. When PushUpAI has push-up enabled for the bra or
top a character wears, that garment's card suggests the **Push-up** preset with a button, as long as you have not set
anything for the garment yourself. Nothing changes until you click it.

A mod garment is recognised by its mod's GUID and its id in the mod (from Sideloader), so its settings survive mods
being added or removed. Settings saved by an older version under the game's number move to that key the first time
the garment is worn, if its name still matches.

## Settings (F1 / Configuration Manager)

The Breasts, Butt and Thighs sections apply to characters without a preset of their own for that area. (Before 0.3.0 it was two sections,
Shape and Timing; their values are taken over on the first start.)

| Section | Setting | Default | |
|---|---|---|---|
| General | Enabled | on | Master switch |
| General | Skip covered breasts | off | Does nothing while a top or bra covers the breasts (off: the clothing takes part, see Clothing) |
| General | Ignore chest posing | off | Studio's breast FK has no effect: posed breasts keep their physics and give way |
| Breasts / Butt / Thighs | Preset for new characters | none | Preset of that area a character added to the scene gets (see Presets) |
| General | Frame budget ms | 4 | Time all characters together may take per frame. Characters over the budget update a few frames later (at most 15) and keep their dent meanwhile |
| Breasts | Give way | 0.8 | Share of a contact's depth the whole breast takes by moving (0 = it stays put and only dents; up to 0.95) |
| Breasts | Grip | 0.5 | How well what touches the breast holds it when it moves along the skin (0 = it slides off) |
| Breasts | Softness | 0.5 | How far a dent spreads: the skin follows over about 6 mm (0) to 48 mm (1), 27 mm at 0.5 |
| Breasts | Bulge share | 0.5 | Share of the pushed-in volume that bulges out (0 = only compresses) |
| Breasts | Skin thickness mm | 0 | Gap kept between skin and collider (per hand more: hand gap in the window) |
| Breasts | Max depth mm | 120 | Deepest a contact pushes. Skin deeper than twice this inside a collider is left alone, because it is hidden in the other body |
| Breasts | Max chest dent mm | 4 | How deep the skin over the ribcage (around and under the breast) dents; a breast can be pressed flat onto it, not deeper (see Limits) |
| Breasts | Press speed / Release speed | 30 / 8 | How fast the skin follows and springs back |
| Butt | Softness / Bulge share / Max depth mm | 0.35 / 0 / 80 | As for the breasts |
| Butt | Press speed / Release speed | 30 / 12 | As for the breasts |
| Butt | Give way | 0.3 | How readily the cheek moves away as a whole (0 = it only dents) |
| Thighs | Softness / Bulge share / Max depth mm | 1 / 0.1 / 35 | As for the breasts |
| Thighs | Press speed / Release speed | 30 / 12 | As for the breasts |
| Colliders | Legs press each other | on | Her own legs press her other thigh (crossed legs, thighs together) |
| Colliders | DynamicBone colliders, Unity colliders, Finger capsules | on | Sources to use. Unity colliders that hold a whole area (a skybox sphere, a room volume) are skipped: they are backdrops, not something pressing |
| Colliders | Finger radius mm | 9 | Radius of the finger capsules |
| Colliders | Fitted arm capsules | on | Capsules fitted to every character's arms and hands, and spheres fitted to her breasts and butt cheeks, instead of the game's oversized colliders there. Two bodies pressing each other dent half each |
| Colliders | Sleeves and gloves | on | Sleeves and gloves make the fitted arm capsules thicker by how far they lie out from the arm (at most 20 mm) |
| Colliders | Mesh collider vertex cap | 400 | Vertex tests per mesh collider and frame (0 = ignore mesh colliders) |
| Debug | Draw region and colliders | off | Draws the breast, butt and thigh regions and the colliders in reach |
| Debug | Breast spring | 0.046 | Force per world unit of breast movement (measured for HS2 breasts; tuning only) |
| Debug | Force speed | 3 | How fast the force follows the contacts. Slowed down for high Give way so the breast cannot swing |
| General | Skin net | on | Solves the skin as one net; the breasts give way by their root bones. Off: the older per-point solver, the breasts give way by their physics (DynamicBone `Force`); a garment's Hold, Finger gap and stiffness against giving way work only with the net |

## Limits

- **Body against body:** another character's breasts and butt press as fitted spheres, not as her actual skin.
  Where they touch the skins meet, but beside the contact a narrow gap can stay, and the dent is rounder than an
  imprint of the other body. Body contact is solved on the coarse mesh (the finer mesh works under hands only), so
  its edge is less smooth than a finger's.
- **Breast physics off** (for example breasts posed with FK and physics disabled): there is nothing to push, so
  those breasts only dent, as with Give way 0.
- **Grip** drags the breast as a whole; the skin under the hand does not shear locally. After a hand moved away and
  back, friction can keep the breast held a little off its rest position as long as the hand stays on it.
- **Deep contacts:** a hand or arm deeper in the breast than twice Max depth is left alone by the dent; the breast
  then covers it. Giving way usually keeps contacts from getting that deep.
- **Loaded deep:** arms posed far into the breasts (crossed under them, the forearms 9 cm deep) are pressed in from
  the front. The breasts are lifted a little, but they end up mostly flattened behind the forearms rather than resting
  on them. Switching back and forth between such a pose and another one leaves a few creases at the elbow.
  An arm dragged through the breast deeper than Max depth (its far side more than 60 mm in) tears the skin along
  it; less deep, the nipple trailing behind it creases a little.
- **Clothing:** the fabric follows the skin and lies on it; it does not fold, wrinkle or stretch on its own.
  Some tops shape the breast themselves (push-up tops that squeeze it so it swells out above): set their Hold (the
  Push-up preset, suggested where PushUpAI pushes the garment up), or the breast gives way and swells out less.
- **Pose blends:** while a pose blend plugin (such as Galatea) blends one pose into the next, the game draws the
  clothing a little behind the body; skin can show through a cup for a moment, with BustSquish off as well.
- **Chest skin:** the ribcage is estimated per breast as a plane through the breast's root bone at the height of the
  chest skin around it. Where the ribcage curves away (the flank) the limit is stricter than needed. An arm or hand
  pressed deeper than the breast is thick sinks into the body: that is the pose, move it out a little. Small breasts
  show this most.
- **Thighs** do not give way, they only dent. **The butt** gives way only a little: its bone carries a small share
  of the skin, most of it hangs on the hips.
- **Skirts** are left alone (see Clothing); a skirt does not move away from a hand under it. A skirt modelled without
  skirt bones (hanging on the hip and thigh bones) is treated as clothing and follows the dents; a large one costs a
  lot while something presses through it (a 37,000-vertex skirt with a hand on the butt in an animation: about 50 ms a
  frame). Set **Ignore** on it in the Clothing tab, or switch Butt and Thighs off for that character.
- **Mesh colliders** must be convex. PhysX finds no penetration inside non-convex meshes such as map walls and tables.
- **Breast to breast / body to body:** another body is only as solid as its DynamicBone colliders, and they are
  smaller than its visible mesh. Two bodies therefore still overlap partly before they dent.
- **Duplicates:** a character standing inside another one (a fresh duplicate in Studio, hips within 10 cm) is ignored
  until it is moved away.
- **Faceted convex mesh colliders** can crumple the contact patch a little.

## Coexistence

The body mesh is written in place whenever it already belongs to that character alone, which HS2 normally
guarantees. Otherwise the plugin uses a private clone. When another plugin or the game copies the dented mesh, the
plugin removes its dent from the copy and keeps the other plugin's own edits. Tested with HS2ClothesFit, which
copies the body mesh several times while a scene loads. When another plugin writes a new body shape into the mesh
BustSquish shares with it, BustSquish takes that shape as the new rest instead of overwriting it.

If something replaces a character's body mesh more than 3 times in 10 s, BustSquish stops for that character
until the character is reloaded, and logs a warning.

## Build

```
dotnet build src/BustSquish -c Release                     # bin/Release/BustSquish.dll, the release build
dotnet build src/BustSquish -c Release -p:DevTools=true    # the same with the dev tools (also every Debug build)
dotnet test tests/BustSquish.Tests -c Release
```

Tests marked `RealDataFact`/`RealDataTheory` replay a body mesh and pose recordings taken from the game; that data is
not in this repository, so they are skipped here.

The tests read the game's own UnityEngine.CoreModule: set `HS2Managed` to your `StudioNEOV2_Data/Managed` folder
(see `tests/BustSquish.Tests/BustSquish.Tests.csproj`).

Dev tools exist only in a build with them (never in a release): `scripts/run-studio.ps1` installs the built DLL and
starts Studio. `scripts/send-job.ps1` sends dev commands to a running Studio, for example `probe sphere 15`, `probe sphere 30 L below`, `probe finger 6 L side`,
`probe arm 15 L rear`, `profile` (how far the dent around a probe spreads), `probe-move 0 0.3 0 1`, `force`, `grip`,
`arms`, `pose <file under UserData/studio/pose>`, `coord <file under UserData/coordinate/female>`, `chara <card>`,
`nude on|off`, `clothes`, `garment <slot> <id> stiff|hold|gap <value>`, `chestdent`, `sleeves`, `skinout`, `clothtime`, `net`, `window <tab>`, `state`, `timing`,
`toggle off`, `scene-roundtrip`, `dup`, `delete-last`, `preset <name>|none`, `garment-preset <slot> <name>` and `quit`. The commands are listed in `src/BustSquish/Unity/DevCommands.cs`.

## License

MIT, see [LICENSE](LICENSE). Use it freely; whoever passes the code or the DLL on, in particular in anything
commercial, keeps the copyright notice (credit to SuIT-pub).
