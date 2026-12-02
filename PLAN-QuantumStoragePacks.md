# Feature: Mini Storage Buffer Packs

Create a new item: **Quantum Storage Pack**.

## Crafting
- Crafted at the Fabrication Bench.
- Cost: 1 Advanced Component, 100 Steel, 100 Plasteel.
- Research: requires existing Dematerializer research (or a small sub-research if preferred).

## Stats & Behavior
- Max capacity: **500 kg**(or 5000 units)  of a **single ThingDef** only, whichever is less.
- Must be charged before use (requires a 500 W charge). 
- Once charged, it holds the stored mass for 5 days with zero power loss. Then it loses 1 Watt per hour, ejecting the smallest 1 kg of stuff first, as it loses power.
- When used (gizmo), it will empty all of its contents directly onto the floor around it. If there is not enough space to spawn, those items will remain in the pack.
- Selected stacks of the chosen type should be loaded into the charged pack as if it were a Shelf (with lots of storage space).
- Packs are minifiable, stackable in the sense of multiple packs, and can be caravaned.

## Implementation notes
- New ThingDef + Comp that owns a small `ThingOwner` limited to one def and 500 kg.
- Reuse `DematerializerBuffer` mass calculation and `findThingMass` logic.
- Charging can be a CompPowerBattery-style or a simple “charge” job that consumes 500 W from the grid.
- Place the def in the same Defs folder structure as the main Dematerializer.


