# Push-up hint (short design)

**Intent.** Push-ups in StudioNeoV2 come only from the PushUpAI plugin (mikke.pushUpAI 2.1.4), not from the garment mesh.
When it pushes a worn garment up, BustSquish should notice and *suggest* the "Push-up" garment preset (Hold 0.7);
the user decides (user decision 2026-12-11: detect and suggest, never set by itself).

**Goals.** In the Clothing tab, the card of a worn bra (slot 2) or top (slot 0) that PushUpAI has push-up enabled for
shows a line and a button that applies the shipped "Push-up" preset. Shown only while the garment has no setting of
the user's own (`store.Has` false). Without PushUpAI: nothing changes.

**Non-goals.** No automatic change of values; no mapping of PushUpAI's Firmness/Lift onto Hold; Wardrobi layers and
other slots get no hint.

**Approaches.** (1) Read PushUpAI's state by reflection: `PushUpAI.PushUpController` component on the character,
public `Info.Bra/Top.EnablePushUp` — exact, no hard dependency. (2) Guess from the garment's shape — rejected, a
push-up here is not a property of the mesh. (3) Name keywords — rejected, unreliable. Picked: (1).

**Left to the builder.** Wording (UI is English), dev command to read the state.
