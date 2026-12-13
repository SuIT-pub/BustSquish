# Finer mesh only under the hands — design

## Why
The finer mesh over butt and thighs (split ~6x) makes the skin form between spread fingers, but each area solves its
whole skin net every round: cost grows with the number of vertices in the area, not with the size of the contact. In
the animation scene `2026_0724_1945_26_232` Luna costs 188–245 ms per tick with the finer mesh, 35 ms with the coarse one
(breasts alone 18 ms, unchanged). Fine detail only matters under fingers and hands; leg against leg, other bodies and
props look the same on the coarse net.

## Goal
- Cost of butt and thighs back near the coarse mesh (animation scene ~35–45 ms for Luna), whatever presses.
- Under hands and fingers the skin forms between the fingers as it does now.
- No change to the mesh at runtime (no rebuild when a hand comes or goes, nothing new for other plugins to see).

## Non-goals
- Breasts (not split, unchanged).
- Garment cost (the big mod skirt, ~20 ms) — its own topic.
- Runtime re-splitting (approach C, rejected: 100–300 ms hitch per change).

## Approaches (user picked A)
- **A — two levels (picked):** coarse net over the original vertices everywhere; the added vertices solve only in a
  window around hand and finger shapes, elsewhere they take the mean offset of their parents.
- B — one solve window near any contact: simpler, but leg-on-leg contact covers the whole inner thigh and stays costly.
- C — split the mesh at runtime where pressed: hitches and changing meshes; rejected.

## Design
1. **Parents.** MeshSplit records, per added vertex, the two vertices of the edge it splits (in creation order, so a
   parent is always earlier). Copies of a split mesh (HS2ClothesFit) find them through the same record match as Revert.
2. **Coarse net per area.** Besides the fine topology, each butt/thigh area builds a second RegionTopology over its
   original vertices with the original triangles (from the split record), and a SkinSolver on it. It solves every tick
   with all shapes, exactly as the area does today on an unsplit mesh.
3. **Fine window.** Shapes from hands and fingers carry a flag (set where FingerCapsules and the hand part of
   ArmCapsules make them). Fine groups within 3 cm (my call) of such a shape's bounds, plus one ring of neighbours, form
   the window. The fine solver runs on the window only: its edge ring held at the coarse result (interpolated), the
   inside starting from it and colliding with all shapes. No hand near: no fine solve at all.
4. **Everywhere else** an added vertex's offset is the mean of its parents' offsets (recursively, in creation order),
   so the skin between coarse vertices stays smooth and exactly on the coarse result.
5. **Output** as today: one offset per region vertex, written by the area; give-way, grip, garments, rest detection
   and the sink under garments keep working on the full vertex set.

## Left to the builder
- How the window is held at its edge (fixed ring vs. blend), as long as no seam shows where window meets interpolation.
- Whether the window solver is a SkinSolver restricted to a group subset or a small new one.
- Window radius tuning (start 3 cm) after an in-game look.

## Checks
- Animation scene: Luna with all areas, finer mesh: ~35–45 ms (was 188–245).
- Thigh 2 / Ass 2 (spread fingers): skin forms between the fingers as now (side-by-side capture).
- No visible seam at the window edge; pantyhose follows as now.
- Tests: parents of a split, interpolation of offsets, window selection, window solve vs. full fine solve on a patch.
