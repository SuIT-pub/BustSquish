# BustSquish

A BepInEx plugin for Honey Select 2 StudioNEOV2. Breasts dent where something presses into them: a hand, fingers, an
arm, another character, an item. Around the dent the tissue bulges out a little. Without the plugin the breast only
hangs on its DynamicBones and is pushed away as a whole.

## How it works

- For each female character, the plugin finds everything with a collider near her breasts. That covers
  DynamicBone colliders, Unity sphere/capsule/box colliders, convex mesh colliders, and capsules it lays along every
  character's fingers and palm.
- Skin inside a collider moves onto its surface. The skin around it follows with a soft falloff, and part of the
  pushed-in volume bulges out in a ring around the dent.
- The dent is written into the body mesh after DynamicBone has run, so it moves with jiggle, poses and animation.
  It eases in when something presses and springs back when it lets go.
- The nipple and areola move with the skin.

## Studio

**Chara > Current State > BustSquish > Bust squish** switches the effect on or off for the selected characters. The
setting is saved with the scene and the card, but only when it is off.

## Settings (F1 / Configuration Manager)

| Section | Setting | Default | |
|---|---|---|---|
| General | Enabled | on | Master switch |
| General | Skip covered breasts | on | Does nothing while a top or bra covers the breasts (see Limits) |
| General | Frame budget ms | 4 | Time all characters together may take per frame. Characters over the budget update a few frames later (at most 15) and keep their dent meanwhile |
| Shape | Softness | 0.5 | How far a dent spreads |
| Shape | Bulge share | 0.5 | Share of the pushed-in volume that bulges out (0 = only compresses) |
| Shape | Skin thickness mm | 2 | Gap kept between skin and collider |
| Shape | Max depth mm | 60 | Deepest a contact pushes. Skin deeper than twice this inside a collider is left alone, because it is hidden in the other body |
| Timing | Press speed / Release speed | 30 / 8 | How fast the skin follows and springs back |
| Colliders | DynamicBone colliders, Unity colliders, Finger capsules | on | Sources to use |
| Colliders | Finger radius mm | 9 | Radius of the finger capsules |
| Colliders | Mesh collider vertex cap | 400 | Vertex tests per mesh collider and frame (0 = ignore mesh colliders) |
| Debug | Draw region and colliders | off | Draws the breast region and the colliders in reach |

## Limits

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

```
dotnet build src/BustSquish -c Release
dotnet test tests/BustSquish.Tests -c Release
```

`scripts/run-studio.ps1` installs the DLL and starts Studio. `scripts/send-job.ps1` sends dev commands to a
running Studio, for example `probe sphere 15`, `state`, `timing`, `toggle off`, `scene-roundtrip`, `dup`,
`delete-last` and `quit`. The commands are listed in `src/BustSquish/Unity/DevCommands.cs`.
