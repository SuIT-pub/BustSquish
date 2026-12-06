# BustSquish

A BepInEx plugin for Honey Select 2 StudioNEOV2. Breasts react where something presses into them: a hand, fingers, an
arm, another character, an item. The whole breast gives way in the direction of the pressure (pressure from below
lifts it, pressure from the side pushes it across), and what it cannot give way dents the skin, with a little bulge
around the dent. A hand resting on the breast holds it a little when it moves, until the breast slips out.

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
- **Give way:** how deep the contacts sit in each breast becomes one push that is fed into that breast's own physics
  (DynamicBone `Force`), so the breast moves away and springs back with its own jiggle. "Give way" is the share of the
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
  arm, clear of the armpit.
- **Other plugins:** the plugin adds its share to the breast physics only during the breast's own physics step and
  takes it out again right after. Force or gravity set by HS2PE (or anyone else) stays in effect and is never
  overwritten.

## Studio

**Chara > Current State > BustSquish > Bust squish** switches the effect on or off for the selected characters. The
setting is saved with the scene and the card, but only when it is off.

## Settings (F1 / Configuration Manager)

| Section | Setting | Default | |
|---|---|---|---|
| General | Enabled | on | Master switch |
| General | Skip covered breasts | on | Does nothing while a top or bra covers the breasts (see Limits) |
| General | Frame budget ms | 4 | Time all characters together may take per frame. Characters over the budget update a few frames later (at most 15) and keep their dent meanwhile |
| Shape | Give way | 0.8 | Share of a contact's depth the whole breast takes by moving (0 = it stays put and only dents; up to 0.95) |
| Shape | Grip | 0.5 | How well what touches the breast holds it when it moves along the skin (0 = it slides off) |
| Shape | Softness | 0.5 | How far a dent spreads: the skin follows over about 6 mm (0) to 48 mm (1), 27 mm at 0.5 |
| Shape | Bulge share | 0.5 | Share of the pushed-in volume that bulges out (0 = only compresses) |
| Shape | Skin thickness mm | 2 | Gap kept between skin and collider |
| Shape | Max depth mm | 60 | Deepest a contact pushes. Skin deeper than twice this inside a collider is left alone, because it is hidden in the other body |
| Timing | Press speed / Release speed | 30 / 8 | How fast the skin follows and springs back |
| Colliders | DynamicBone colliders, Unity colliders, Finger capsules | on | Sources to use |
| Colliders | Finger radius mm | 9 | Radius of the finger capsules |
| Colliders | Fitted arm capsules | on | Capsules fitted to every character's arms and hands, instead of their oversized arm colliders |
| Colliders | Mesh collider vertex cap | 400 | Vertex tests per mesh collider and frame (0 = ignore mesh colliders) |
| Debug | Draw region and colliders | off | Draws the breast region and the colliders in reach |
| Debug | Breast spring | 0.046 | Force per world unit of breast movement (measured for HS2 breasts; tuning only) |
| Debug | Force speed | 3 | How fast the force follows the contacts. Slowed down for high Give way so the breast cannot swing |

## Limits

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
- **Clothing:** this version squishes the nude body only. The design leaves room to add clothing later.
- **Mesh colliders** must be convex. PhysX finds no penetration inside non-convex meshes such as map walls and tables.
- **Breast to breast / body to body:** another body is only as solid as its DynamicBone colliders, and they are
  smaller than its visible mesh. Two bodies therefore still overlap partly before they dent.
- **Duplicates:** a character standing inside another one (a fresh duplicate in Studio, hips within 10 cm) is ignored
  until it is moved away.
- **Faceted convex mesh colliders** can crumple the contact patch a little.

## Coexistence

The body mesh is written in place whenever it already belongs to that character alone, which HS2 normally
guarantees. Otherwise the plugin uses a private clone. When another plugin or the game copies the dented mesh, the
plugin removes its dent from the copy and keeps the other plugin's own edits. Tested with HS2ClothesFit.

If something replaces a character's body mesh more than 3 times in 10 s, BustSquish stops for that character
until the character is reloaded, and logs a warning.

## Build

Two editions come from the same source, both as `BustSquish.dll` with the same plugin GUID (one replaces the other):

- **Free** (default): everything except clothing. Published openly.
- **Plus**: Free plus every file under a folder named `Plus` (namespace `BustSquish.Plus`) and code under `#if PLUS`.
  The Free build leaves that code out entirely, so it cannot be switched on.

```
powershell -File scripts/build-editions.ps1          # bin/Release/Free and bin/Release/Plus
dotnet build src/BustSquish -c Release -p:Edition=Plus
dotnet test tests/BustSquish.Tests -c Release        # the tests always cover the Plus code
```

`build-editions.ps1` fails if the Free DLL contains any `BustSquish.Plus` code. `scripts/run-studio.ps1` installs
the Plus DLL by default (`-Edition Free` for the other) and starts Studio. It installs the DLL and starts Studio. `scripts/send-job.ps1` sends dev commands to a
running Studio, for example `probe sphere 15`, `probe sphere 30 L below`, `probe finger 6 L side`,
`probe arm 15 L rear`, `profile` (how far the dent around a probe spreads), `probe-move 0 0.3 0 1`, `force`, `grip`,
`arms`, `pose <file under UserData/studio/pose>`, `state`, `timing`, `toggle off`, `scene-roundtrip`, `dup`,
`delete-last` and `quit`. The commands are listed in `src/BustSquish/Unity/DevCommands.cs`.
