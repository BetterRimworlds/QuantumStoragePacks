# Quantum Storage Pack Thingification

## Goal and agreed direction

Convert the Quantum Storage Pack from a minifiable building into a genuine,
haulable item with internal contents, storage settings, inspection tabs, and
gizmos.

Add a **1×1 powered charging pad**, suitable for placement beside the Fabrication
Bench. The pad charges the pack; the pack remains an item everywhere, including
while charging. Moving a pack requires hauling, not uninstalling or installing.

This document is an implementation plan, not an implementation.

## Feasibility and existing foundations

The current storage engine in `Source/CompQuantumStoragePack.cs` already owns
contents through `ThingOwner`, enforces capacity, saves charge and decay state,
and supplies the Empty Pack gizmo. These features can remain component-based.

The locally inspected decompiled game code supports item-based integration:

- `ThingWithComps.GetGizmos()` enumerates component gizmos.
- `ITab_Storage` obtains settings through `IStoreSettingsParent`.
- `Thing` registers and unregisters `IHaulDestination` during its map lifecycle.
- Non-slot storage destination searches operate through `IHaulDestination`.

These findings establish feasibility, but do not prove that the entire vanilla
hauling path works unchanged in every supported version. Verify that path first.
Vanilla power code contains building-specific assumptions, so power-network
participation belongs on the charging pad rather than on the portable item.

## Intended player experience

1. Craft a pack at the Fabrication Bench using the existing research and recipe.
2. Have a pawn haul the pack to a nearby charging pad.
3. Charge the pack using the pad's power connection.
4. Configure the pack's storage filters and priority.
5. Haulers load eligible cargo directly into the charged pack.
6. Carry the loaded pack as an ordinary item, including in caravans and transports.
7. Drop the pack to inspect, load, or empty it without installation.
8. Return it to a pad when recharging is needed.

Preserve the existing capacity and charge/retention balance unless a deliberate
gameplay change is approved:

- One cargo definition per pack.
- Maximum 500 kg or 5,000 units, whichever limit is reached first.
- Existing 5 kg base pack mass and intended quantum mass compression.
- Existing charging rate and full-charge threshold.
- Five days of off-grid retention, followed by the existing decay/ejection rules.

The existing charge fields use watt terminology for accumulated charge. Keep
their saved values compatible during this refactor; a units redesign is separate.

## Architecture

### Portable pack

Introduce `Thing_QuantumStoragePack : ThingWithComps`, implementing:

- `IThingHolder` for access to the component-owned contents.
- `IStoreSettingsParent` for filters and priority.
- `IHaulDestination` for loading while spawned on a map.

Retain `CompQuantumStoragePack` as the authoritative owner of cargo, capacity,
charge, and decay state. Expose a small charging API so the pad does not modify
private fields or duplicate state.

Ensure the holder graph exposes contents once, with consistent parent ownership.
Audit traversal by saving, caravan enumeration, and other container consumers.

### Charging pad

Introduce a 1×1 building with normal vanilla power integration and a dedicated
pack-storage destination on its cell.

- Accept quantum packs only.
- Hold one pack at a time.
- Keep the pack spawned as an item on the pad cell.
- Supply charge only when genuinely powered.
- Maintain the existing powered retention behavior while an occupied pad has
  live power.
- Draw the existing charging wattage while charging; use zero idle draw initially
  to preserve the current behavior.
- Stop supplying charge immediately when the pack leaves or power is lost.
- Provide clear occupied, charging, full, and unpowered inspection states.

A storage-building implementation may be appropriate, but verify its item
placement, reservation, and stacking behavior in supported versions. The pad must
not require minification or wrap the pack in a second portable object.

## Implementation phases

### Phase 1 — Prove item loading and interaction

Create a minimal item prototype and verify the entire loading path before
implementing migration or broad UI changes.

- Use an item definition with hauling and selection enabled.
- Set `stackLimit` to 1: contents and charge belong to individual packs.
- Provide storage settings, a contents tab, and component gizmos.
- Verify destination registration, priority selection, reservations, arrival,
  capacity calculation, and final transfer into the internal container.
- Check faction eligibility explicitly: ordinary items may have no faction,
  while vanilla non-slot storage searches can require matching faction.
- Verify that moving or picking up the pack safely interrupts loading jobs.

Prefer existing vanilla hauling where it works. If a version requires additional
integration, use a dedicated loading job or narrowly scoped compatibility patch.
Do not assume implementing the interfaces alone completes hauling support.

**Exit criterion:** a pawn loads a charged ground item through normal hauling,
and the item can be picked up and dropped without losing its contents.

### Phase 2 — Refactor the production pack

- Add the new item definition under a new defName for safe legacy coexistence.
- Reuse graphics, research, recipe costs, and capacity.
- Switch crafting output to the new item once migration support is ready.
- Remove building-only properties and minification from the new definition.
- Move default/fixed storage configuration out of `def.building` into
  pack-specific properties.
- Preserve filter and priority serialization.
- Generalize `ITab_QuantumStoragePack` to resolve the storage component.
- Update `Patch_TransferableUtility_TransferAsOne` to recognize item packs while
  retaining legacy support during migration.
- Show cargo-aware labels and charge inspection on ordinary items.
- Preserve copy/paste storage settings and Empty Pack.

Explicitly reject quantum packs as cargo. The existing rejection of
`MinifiedThing` will no longer prevent pack nesting after conversion.
Use a component-based check that also covers legacy packs and wrappers.

Audit same-cell absorption: a portable item must not consume forbidden cargo,
another pack, or cargo being handled by an incompatible job. Prefer explicit
hauling transfers where practical rather than depending on incidental overlap.

### Phase 3 — Add the charging pad and hauling workflow

- Define the 1×1 powered pad and its building/component implementation.
- Connect its power state to the pack's charging API.
- Allow automatic hauling of packs to an available pad.
- Verify that the pad's pack storage and the pack's cargo storage coexist.
- Coordinate reservations so charging placement and cargo loading cannot move
  or duplicate the same pack concurrently.
- Avoid automatic hauling loops between the pad and ordinary stockpiles.
- Establish explicit behavior for a fully charged pack: initially leave it on
  the pad until moved, rather than introduce automatic relocation immediately.
- When moving is needed, support a practical pawn-operated workflow; validate
  whether vanilla hauling controls suffice or a focused command/job is needed.

Pad construction cost, research placement, and artwork remain implementation
decisions. Reuse the existing pack research unless another progression is agreed.

**Exit criterion:** a newly crafted pack can be hauled to a pad, charged, loaded,
and removed as an ordinary item.

### Phase 4 — Portable lifecycle and elapsed-time handling

Do not assume `CompTickRare` runs for every unspawned inventory or caravan item.

- Separate elapsed-time charge/decay calculations from map-only operations.
- Select and verify an update mechanism for inventory and world-held packs.
- Use saved timestamps consistently and prevent double processing.
- Preserve off-grid time across pickup, drop, save/load, and caravan transitions.
- Audit stored cargo ticking, including spoilage, against intended existing
  behavior; avoid accidentally changing preservation semantics.
- Resolve unloading destinations through the actual holder context.
- Retain cargo if placement or ownership transfer fails.
- Handle destruction on the map and while held without orphaning contents.

Proposed off-map decay policy:

- In caravans, transfer ejected cargo into valid caravan inventory when feasible,
  with the resulting ordinary mass accounted for.
- Where no valid destination exists, retain cargo and record pending ejection.
- Never silently delete cargo because a map or receiving inventory is absent.

Confirm this policy before implementing world-map unloading. Pending ejection
must not be cleared by recharging in a way that creates a decay exploit.

Ground selection supplies the initial full interaction UI. Inventory and caravan
screens need separate integration to expose management actions; normal item
gizmos do not automatically appear there. Initially guarantee correct transport,
labels, saving, and decay. Add direct inventory/caravan management if requested.

### Phase 5 — Existing-save migration

Retain the old building class and definition while introducing the new item.
Do not simply replace the existing building definition's runtime class.

Implement a controlled, one-time conversion that handles:

- Installed legacy buildings.
- Spawned minified packs.
- Legacy packs inside pawn inventories, caravans, and transport holders.

Preserve:

- Cargo objects, quantities, and metadata.
- Charge, retention timestamps, and pending ejection.
- Filters and priority.
- Hit points and applicable ownership/forbidden state.

Perform conversion after the required loading and reference-resolution stages.
Transfer ownership rather than cloning cargo. Replace the old object only when
placement or insertion of its replacement succeeds. Leave an unconvertible
legacy pack intact for retry.

Audit references to the old pack, including jobs and reservations. Safely cancel
or retarget those references instead of leaving invalid targets.

For installed packs, decide whether migration should also place a charging pad
at the old location. Recommended: preserve a working powered setup where valid,
without overwriting an occupied cell or duplicating construction refunds.
Confirm this migration policy before implementation.

### Phase 6 — Verification and release readiness

Build using the repository's existing version configurations and output layout.
Probe version-sensitive APIs against the actual assemblies. Keep Harmony patch
application isolated per type.

Run focused in-game scenarios:

| Area | Required checks |
| --- | --- |
| Loading | Filters, priorities, partial stacks, mass/unit limits, competing haulers |
| Mobility | Pickup during loading, drop, hauling to and from a pad |
| Charging | Empty/full pad, outage, reconnection, removal mid-charge |
| Ownership | Single owner per cargo object, no recursive packs, no duplication |
| Saving | Full pack on ground, pad, pawn, caravan, and transport |
| Decay | Five-day threshold, elapsed-time catch-up, no double processing |
| Ejection | Blocked map placement, held pack, caravan, failed receiving transfer |
| Mass/UI | Compressed carry mass, contents labels, grouping of unlike packs |
| Destruction | Spawned and held destruction, cargo recovery |
| Migration | Installed/minified/held legacy packs, retries, reference cleanup |
| Compatibility | Startup and hauling paths on every supported game version |

Use focused automated checks for ownership and elapsed-time behavior if a
practical harness is available; runtime gameplay checks remain necessary.

## Expected source changes

- Add `Source/Thing_QuantumStoragePack.cs`.
- Add charging-pad building/component code.
- Refactor `Source/CompQuantumStoragePack.cs`.
- Update `Source/ITab_QuantumStoragePack.cs`.
- Update `Source/Patch_TransferableUtility_TransferAsOne.cs`.
- Retain `Source/Building_QuantumStoragePack.cs` for migration compatibility.
- Add migration and any required job/version-integration code.
- Add item and charging-pad definitions and localized UI text.
- Preserve existing project structure and build configurations.

## Completion criteria

The pack is a real item throughout its lifecycle, supports reliable ground
loading and interaction, charges on a 1×1 pad, travels with intact contents, and
preserves existing saves through tested migration. No install/uninstall step is
required for the new pack.
