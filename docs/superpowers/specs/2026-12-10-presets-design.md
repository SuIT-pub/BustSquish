# BustSquish presets — design

Status: draft, awaiting the user's approval (approach 3 chosen 2026-12-10).

## Why
With the default shape settings the whole breast mostly gives way and dents are soft and wide: lovely in motion, but
on a still picture (promo cards, users' renders) the squish barely shows. The user found settings that show it
clearly (sharp finger dents, flesh bulging between the fingers). The defaults must stay as they are. Instead, users
pick a named look with one click, per character, and the plugin ships a few. Clothing gets the same idea: a bikini
barely holds the breast, a bra does; today every garment is tuned by hand (the user did that for a micro bikini).

## Goals
- Breast presets: a named set of shape values, applied **per character**, saved with the scene/card.
- Clothing presets: a named set of garment values, applied to a garment (garment settings stay global, as today).
- Shipped presets for both; users save, overwrite and delete their own.
- Scenes look the same on every PC, whatever presets that PC has.

## Non-goals
- Changing the default values.
- Automatic garment-type detection (push-up detection stays a later idea).
- Per-character collider, debug or general settings.
- Per-scene garment settings.

## Anti-goals
- Old scenes or cards changing how they look.
- A shared scene silently looking different because the receiver lacks a preset.

## Approaches (breast presets)
1. Character stores only the preset name. Editing a preset updates every character using it; a shared scene falls
   back to Standard where the receiver lacks the preset.
2. Character stores a copy of the values; the preset only fills them in. Portable, but no trace of where they came from.
3. **Chosen:** character stores the values and the preset's name. Portable; the window shows "Defined" or
   "Defined (changed)" when the character's values no longer match the preset; "Apply again" refreshes them from the
   preset.

## Breast presets
- **Values in a preset:** Softness, Bulge share, Skin thickness mm, Max depth mm, Max chest dent mm, Give way, Grip,
  Press speed, Release speed (today's Shape and Timing sections). Colliders, Debug, General stay global.
- **Character without a preset** (every existing scene): uses the global config values exactly as today. Nothing is
  saved for it. The Settings tab's Shape/Timing values are those globals ("for characters without their own preset").
- **Character with a preset:** saved in its extended data (version 2): preset name + the nine values. Loading reads
  the values; the name is only a label. A name this PC does not know still shows, with its values.
- **Window, Character tab, new card "Breasts":** a picker: "Global settings" + shipped + user presets. Picking one
  copies its values into the character. Below, the character's nine sliders (only when it has a preset). Buttons:
  "Apply again" (when changed), "Save as preset…" (name field; same name overwrites a user preset, never a shipped one),
  "Delete preset" (user presets only; characters keep their values and name).
- **Shipped (values: my call, tuned in game before shipping):**
  - Standard: today's defaults.
  - Defined: the user's settings of 2026-12-10 (Softness 0.085, Give way 0.65, Skin thickness 0.72 mm, Max chest dent
    0 mm, rest default).
  - Soft: wide soft dents, gives way readily (Softness 0.8, Give way 0.9, rest default).
- **Storage of user presets:** `BepInEx/config/BustSquish.presets.tsv`, one preset per line (kind, name, values), same
  text style as the clothing file. Shipped presets live in code, never in the file.

## Clothing presets
- **Values in a preset:** Stiffness, Finger gap mm, Hold (not Ignore, not the name).
- **Window, Clothing tab, per garment:** a picker of garment presets; picking one writes its values into that garment's
  entry (as if the sliders were moved). The card shows the preset name, or "(changed)", like the breast card. "Save as
  preset…" stores the garment's values as a user preset.
- **Garment entry** additionally keeps the preset name (new last column of `BustSquish.clothing.tsv`; older files
  without it load as before).
- **Shipped (values: my call):** Bikini (stiffness 0, gap 1.5, hold 0), Bra (0.6, 1.5, 0), Push-up (0.6, 1.5, 0.7),
  Top/shirt (0.1, 2, 0), Thick top/jacket (0.3, 4, 0).
- **Storage:** same presets file as breast presets (kind column).

## Constraints
- Old scenes, cards and clothing files load unchanged; a scene saved with a preset loads on an older plugin version
  as "no preset" (extended data version check).
- No per-frame allocations from looking up a character's values (hot path).
- Tests for preset file load/save, character data round trip, "changed" detection, old data.

## Left to the builder
- The picker widget (there is no dropdown yet): an expanding list or a row of chips.
- Where per-character values plug into the controller (today it reads `Plugin.Cfg.Params`, `GiveWay`, `Grip`,
  `MaxChestDent`, timing).
- Exact README wording.
