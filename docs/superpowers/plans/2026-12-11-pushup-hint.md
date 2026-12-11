# Push-up hint Implementation Plan

**Goal:** suggest the "Push-up" garment preset where PushUpAI pushes a worn bra/top up.
**Spec:** docs/superpowers/specs/2026-12-11-pushup-hint-design.md

### Task 1: decision (Core, tested)
- `BustSquish.Clothing.PushUpHint.Suggest(int slot, bool braPushUp, bool topPushUp, bool ownSetting) : bool`
  in `src/BustSquish/Core/Clothing/PushUpHint.cs`; true for slot 2 with braPushUp or slot 0 with topPushUp, never with ownSetting.
- Tests `tests/BustSquish.Tests/PushUpHintTests.cs`: bra slot + bra on → true; top slot + top on → true; bra slot + only
  top on → false; other slot → false; own setting → false.

### Task 2: reader + UI (Unity, checked in game)
- `src/BustSquish/Unity/Clothing/PushUpAi.cs`: `static bool Read(ChaControl cha, out bool bra, out bool top)` — finds
  type `PushUpAI.PushUpController` once, `GetComponent`, `Info` → `Bra`/`Top` → `EnablePushUp`; any failure → false.
- ClothingTab card: when `PushUpHint.Suggest(...)`, a paragraph + button "Use Push-up preset" → `ApplyPreset(..., "Push-up")`.
- Dev `pushup` (read), `pushup-set bra|top on|off` (in memory only, for the test; restored after).
- In game: Luna, bikini; set bra on → hint in Clothing tab (window capture), click path via ApplyPreset → hint gone; restore
  clothing.tsv from backup.
