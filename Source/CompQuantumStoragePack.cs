/*
 * This file is part of QuantumStoragePacks, a Better Rimworlds Project.
 *
 * Copyright © 2024-2026 Theodore R. Smith
 * Author: Theodore R. Smith <hopeseekr@gmail.com>
 *   GPG Fingerprint: D8EA 6E4D 5952 159D 7759  2BB4 EEB6 CE72 F441 EC41
 *   https://github.com/BetterRimworlds/QuantumStoragePacks
 *
 * This file is licensed under the Creative Commons No-Derivations v4.0 License.
 * Most rights are reserved.
 */

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using RimWorld;
using UnityEngine;
using Verse;

namespace BetterRimworlds.QuantumStoragePacks;

public class CompProperties_QuantumStoragePack : CompProperties
{
    public float maxMassKg = 500f;
    public int maxUnits = 5000;
    public float chargeWatts = 500f;
    public float holdDays = 5f;
    public float decayWattsPerHour = 1f;
    public float ejectKgPerWatt = 1f;
    public float chargePerHour = 250f;

    public CompProperties_QuantumStoragePack()
    {
        this.compClass = typeof(CompQuantumStoragePack);
    }
}

public class QuantumPackThingOwner : ThingOwner<Thing>
{
    private readonly CompQuantumStoragePack packComp;

    public QuantumPackThingOwner()
        : base()
    {
    }

    public QuantumPackThingOwner(IThingHolder owner)
        : base(owner, false, LookMode.Deep)
    {
        this.packComp = owner as CompQuantumStoragePack;
    }

    public QuantumPackThingOwner(IThingHolder owner, bool oneStackOnly, LookMode contentsLookMode = LookMode.Deep)
        : base(owner, oneStackOnly, contentsLookMode)
    {
        this.packComp = owner as CompQuantumStoragePack;
    }

    public override int GetCountCanAccept(Thing item, bool canMergeWithExistingStacks = true)
    {
        int baseCount = base.GetCountCanAccept(item, canMergeWithExistingStacks);
        if (baseCount <= 0 || this.packComp == null)
        {
            return 0;
        }

        return Math.Min(baseCount, this.packComp.GetMaxAcceptableCount(item));
    }

    public override int TryAdd(Thing item, int count, bool canMergeWithExistingStacks = true)
    {
        if (this.packComp == null || item == null)
        {
            return 0;
        }

        int allowed = this.packComp.GetMaxAcceptableCount(item);
        int clamped = Math.Min(count, allowed);
        if (clamped <= 0)
        {
            return 0;
        }

        ThingDef itemDef = item.def;
        int added = base.TryAdd(item, clamped, canMergeWithExistingStacks);
        if (added > 0)
        {
            this.packComp.Notify_ItemAdded(itemDef);
        }

        return added;
    }

    public override bool TryAdd(Thing item, bool canMergeWithExistingStacks = true)
    {
        if (this.packComp == null || item == null)
        {
            return false;
        }

        int allowed = this.packComp.GetMaxAcceptableCount(item);
        if (allowed <= 0)
        {
            return false;
        }

        ThingDef itemDef = item.def;
        if (allowed < item.stackCount)
        {
            Thing split = item.SplitOff(allowed);
            if (base.TryAdd(split, canMergeWithExistingStacks))
            {
                this.packComp.Notify_ItemAdded(itemDef);
            }
            else if (!split.Destroyed && split.stackCount > 0)
            {
                item.TryAbsorbStack(split, respectStackLimit: false);
            }

            return false;
        }

        if (base.TryAdd(item, canMergeWithExistingStacks))
        {
            this.packComp.Notify_ItemAdded(itemDef);
            return true;
        }

        return false;
    }

    public bool TryAddBypassLimits(Thing item, bool canMergeWithExistingStacks = true)
    {
        if (item == null)
        {
            return false;
        }

        ThingDef itemDef = item.def;
        if (base.TryAdd(item, canMergeWithExistingStacks))
        {
            this.packComp?.Notify_ItemAdded(itemDef);
            return true;
        }

        return false;
    }
}

[StaticConstructorOnStartup]
public class CompQuantumStoragePack : ThingComp, IThingHolder
{
    private static readonly Texture2D UI_EMPTY_PACK = ContentFinder<Texture2D>.Get("UI/StargateGUI-Out", true);

    private ThingOwner<Thing> innerContainer;
    private ThingDef storedDef;
    private float storedCharge = 0f;
    private int offGridStartTick = -1;
    private int lastDecayTick = -1;
    private float pendingEjectKg = 0f;

    private CompPowerTrader powerComp;

    public CompProperties_QuantumStoragePack Props => (CompProperties_QuantumStoragePack)this.props;

    public bool IsCharged => this.storedCharge >= this.Props.chargeWatts - 0.001f;

    public bool CanAcceptAnyNewItems =>
        this.IsCharged
        && this.StoredUnitCount < this.Props.maxUnits
        && this.StoredMass < this.Props.maxMassKg - 0.0001f;

    public bool IsMinified => this.parent?.ParentHolder is MinifiedThing;

    public ThingDef EffectiveStoredDef
    {
        get
        {
            if (this.innerContainer == null || this.innerContainer.Count == 0)
            {
                return null;
            }

            return this.storedDef ?? this.innerContainer[0]?.def;
        }
    }

    public ThingDef StoredDef => this.storedDef;

    public float StoredMass => this.innerContainer == null
        ? 0f
        : MassUtility.CalculateTotalMass(this.innerContainer.InnerListForReading);

    public int StoredUnitCount
    {
        get
        {
            if (this.innerContainer == null)
            {
                return 0;
            }

            int count = 0;
            List<Thing> list = this.innerContainer.InnerListForReading;
            for (int i = 0; i < list.Count; i++)
            {
                count += list[i].stackCount;
            }
            return count;
        }
    }

    private QuantumPackThingOwner InnerContainer
    {
        get
        {
            this.EnsureQuantumContainer();
            return (QuantumPackThingOwner)this.innerContainer;
        }
    }

    private void EnsureQuantumContainer()
    {
        if (this.innerContainer is QuantumPackThingOwner)
        {
            return;
        }

        var upgraded = new QuantumPackThingOwner(this);
#if RIMWORLD16 || RIMWORLD17
        upgraded.dontTickContents = true;
#endif
        if (this.innerContainer != null && this.innerContainer.Count > 0)
        {
            List<Thing> snapshot = this.innerContainer.InnerListForReading.ToList();
            for (int i = 0; i < snapshot.Count; i++)
            {
                Thing thing = snapshot[i];
                this.innerContainer.Remove(thing);
                upgraded.TryAddBypassLimits(thing, canMergeWithExistingStacks: true);
            }
        }

        this.innerContainer = upgraded;
    }

    internal void Notify_ItemAdded(ThingDef itemDef)
    {
        if (itemDef != null)
        {
            this.storedDef ??= itemDef;
        }
    }

    public override void PostSpawnSetup(bool respawningAfterLoad)
    {
        base.PostSpawnSetup(respawningAfterLoad);
        this.powerComp = this.parent.GetComp<CompPowerTrader>();
        this.EnsureQuantumContainer();
        this.SyncStoredDef();
        this.UpdatePowerDraw();
    }

    public void Notify_DeSpawning()
    {
        if (this.InnerContainer.Count > 0 && this.offGridStartTick < 0)
        {
            this.offGridStartTick = Find.TickManager.TicksGame;
            this.lastDecayTick = -1;
        }
    }

    public override void PostDestroy(DestroyMode mode, Map previousMap)
    {
        base.PostDestroy(mode, previousMap);
        if (mode != DestroyMode.Vanish && previousMap != null && this.innerContainer != null && this.innerContainer.Count > 0)
        {
            this.innerContainer.TryDropAll(this.parent.Position, previousMap, ThingPlaceMode.Near);
            this.storedDef = null;
        }
    }

    public ThingOwner GetDirectlyHeldThings()
    {
        return this.InnerContainer;
    }

    public void GetChildHolders(List<IThingHolder> outChildren)
    {
        ThingOwnerUtility.AppendThingHoldersFromThings(outChildren, this.GetDirectlyHeldThings());
    }

    public override void PostExposeData()
    {
        base.PostExposeData();
        Scribe_Deep.Look(ref this.innerContainer, "innerContainer", this);
        Scribe_Defs.Look(ref this.storedDef, "storedDef");
        Scribe_Values.Look(ref this.storedCharge, "storedCharge", 0f);
        Scribe_Values.Look(ref this.offGridStartTick, "offGridStartTick", -1);
        Scribe_Values.Look(ref this.lastDecayTick, "lastDecayTick", -1);
        Scribe_Values.Look(ref this.pendingEjectKg, "pendingEjectKg", 0f);

        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            this.EnsureQuantumContainer();
#if RIMWORLD16 || RIMWORLD17
            this.innerContainer.dontTickContents = true;
#endif
            this.SyncStoredDef();
        }
    }

    private void SyncStoredDef()
    {
        if (this.InnerContainer.Count == 0)
        {
            this.storedDef = null;
        }
        else if (this.storedDef == null)
        {
            this.storedDef = this.InnerContainer[0].def;
        }
    }

    private bool HasLiveGridPower()
    {
        return this.parent.Spawned
            && this.powerComp != null
            && this.powerComp.PowerNet != null
            && this.powerComp.PowerNet.HasActivePowerSource;
    }

    private void UpdatePowerDraw()
    {
        if (this.powerComp == null)
        {
            return;
        }

        if (!this.IsCharged)
        {
            this.powerComp.PowerOutput = -this.Props.chargeWatts;
        }
        else
        {
            this.powerComp.PowerOutput = 0f;
        }
    }

    public override void CompTickRare()
    {
        base.CompTickRare();

        this.powerComp ??= this.parent.GetComp<CompPowerTrader>();
        this.SyncStoredDef();

        bool hasLiveGrid = this.HasLiveGridPower();

        // Charging phase: draw 500 W from grid until fully charged.
        if (!this.IsCharged)
        {
            this.UpdatePowerDraw();

            if (hasLiveGrid && this.powerComp.PowerOn)
            {
                float chargeGain = this.Props.chargePerHour * (GenTicks.TickRareInterval / (float)GenDate.TicksPerHour);
                this.storedCharge = Mathf.Min(this.Props.chargeWatts, this.storedCharge + chargeGain);

                if (this.IsCharged)
                {
                    this.storedCharge = this.Props.chargeWatts;
                    this.offGridStartTick = -1;
                    this.lastDecayTick = -1;
                    this.pendingEjectKg = 0f;
                    this.UpdatePowerDraw();
                    this.AbsorbItemsOnCell();
                }

                return;
            }
        }
        else
        {
            this.UpdatePowerDraw();

            if (hasLiveGrid)
            {
                // Connected to live power: keep hold timer fresh and absorb items on cell.
                this.offGridStartTick = -1;
                this.lastDecayTick = -1;
                this.pendingEjectKg = 0f;
                this.AbsorbItemsOnCell();
                return;
            }
        }

        // Off-grid handling: hold stored mass for 5 days with zero loss, then lose 1 W/hr and eject 1 kg/hr.
        if (this.InnerContainer.Count == 0)
        {
            this.offGridStartTick = -1;
            this.lastDecayTick = -1;
            this.pendingEjectKg = 0f;
            if (this.IsCharged)
            {
                this.AbsorbItemsOnCell();
            }
            return;
        }

        int now = Find.TickManager.TicksGame;
        if (this.offGridStartTick < 0)
        {
            this.offGridStartTick = now;
            this.lastDecayTick = -1;
        }

        int holdTicks = Mathf.RoundToInt(this.Props.holdDays * GenDate.TicksPerDay);
        int decayStartTick = this.offGridStartTick + holdTicks;

        if (now < decayStartTick)
        {
            // Still inside the 5-day zero-loss hold period.
            if (this.IsCharged)
            {
                this.AbsorbItemsOnCell();
            }
            return;
        }

        if (this.lastDecayTick < decayStartTick)
        {
            this.lastDecayTick = decayStartTick;
        }

        int elapsedDecayTicks = now - this.lastDecayTick;
        int hoursElapsed = elapsedDecayTicks / GenDate.TicksPerHour;

        if (hoursElapsed > 0)
        {
            float wattsLost = Mathf.Min(this.storedCharge, hoursElapsed * this.Props.decayWattsPerHour);
            this.storedCharge = Mathf.Max(0f, this.storedCharge - wattsLost);
            this.pendingEjectKg += wattsLost * this.Props.ejectKgPerWatt;
            this.lastDecayTick += hoursElapsed * GenDate.TicksPerHour;
            this.UpdatePowerDraw();
        }

        if (this.pendingEjectKg > 0f && this.InnerContainer.Count > 0)
        {
            this.TryEjectSmallestMass(ref this.pendingEjectKg);
        }

        if (this.storedCharge <= 0f && this.InnerContainer.Count > 0)
        {
            this.EmptyContents(silent: true);
        }
    }

    public int GetMaxAcceptableCount(Thing item)
    {
        if (item == null || item.Destroyed || item.stackCount <= 0)
        {
            return 0;
        }

        if (!this.IsCharged)
        {
            return 0;
        }

        if (item == this.parent || item is Pawn || item is MinifiedThing || item.def.category != ThingCategory.Item)
        {
            return 0;
        }

        if (this.storedDef != null && item.def != this.storedDef)
        {
            return 0;
        }

        int remainingUnits = this.Props.maxUnits - this.StoredUnitCount;
        if (remainingUnits <= 0)
        {
            return 0;
        }

        float remainingMass = this.Props.maxMassKg - this.StoredMass;
        float unitMass = item.GetStatValue(StatDefOf.Mass);

        int maxByMass;
        if (unitMass <= 0f)
        {
            maxByMass = remainingUnits;
        }
        else
        {
            if (remainingMass < unitMass - 0.0001f)
            {
                return 0;
            }

            maxByMass = Mathf.FloorToInt((remainingMass + 0.0001f) / unitMass);
        }

        int allowed = Math.Min(item.stackCount, Math.Min(remainingUnits, maxByMass));
        return Math.Max(0, allowed);
    }

    public bool CanAccept(Thing item)
    {
        return this.GetMaxAcceptableCount(item) > 0;
    }

    public bool TryAbsorb(Thing item)
    {
        int countToTake = this.GetMaxAcceptableCount(item);
        if (countToTake <= 0)
        {
            return false;
        }

        IntVec3 oldPos = item.Position;
        Map oldMap = item.Map;

        Thing toAdd = item;
        if (countToTake < item.stackCount)
        {
            toAdd = item.SplitOff(countToTake);
        }

        if (!this.InnerContainer.TryAdd(toAdd, canMergeWithExistingStacks: true))
        {
            if (!toAdd.Destroyed && !toAdd.Spawned && oldMap != null)
            {
                GenPlace.TryPlaceThing(toAdd, oldPos, oldMap, ThingPlaceMode.Near);
            }
            return false;
        }

        if (!toAdd.Destroyed && toAdd.Spawned)
        {
            toAdd.DeSpawn();
        }

        this.storedDef ??= item.def;
        return true;
    }

    private void AbsorbItemsOnCell()
    {
        if (!this.parent.Spawned || this.parent.Map == null || !this.IsCharged)
        {
            return;
        }

        var storage = this.parent as IStoreSettingsParent;
        List<Thing> thingsAtCell = this.parent.Map.thingGrid.ThingsListAt(this.parent.Position).ToList();
        for (int i = 0; i < thingsAtCell.Count; i++)
        {
            Thing thing = thingsAtCell[i];
            if (thing == this.parent || thing.Destroyed || thing.def.category != ThingCategory.Item)
            {
                continue;
            }

            if (storage != null && !storage.GetStoreSettings().AllowedToAccept(thing))
            {
                continue;
            }

            this.TryAbsorb(thing);
        }
    }

    private bool TryGetDropLocation(out IntVec3 position, out Map map)
    {
        if (this.parent.Spawned && this.parent.Map != null)
        {
            position = this.parent.Position;
            map = this.parent.Map;
            return true;
        }

        if (this.parent.ParentHolder is MinifiedThing minified && minified.Spawned && minified.Map != null)
        {
            position = minified.Position;
            map = minified.Map;
            return true;
        }

        position = IntVec3.Invalid;
        map = null;
        return false;
    }

    private bool TryPlaceAroundPack(Thing thing, IntVec3 center, Map map)
    {
        return GenPlace.TryPlaceThing(
            thing,
            center,
            map,
            ThingPlaceMode.Near,
            null,
            cell => cell != center
        );
    }

    private void TryEjectSmallestMass(ref float massToEject)
    {
        if (!this.TryGetDropLocation(out IntVec3 dropCenter, out Map map))
        {
            return;
        }

        while (massToEject > 0f && this.InnerContainer.Count > 0)
        {
            // Find the smallest-mass stack first.
            Thing smallest = null;
            float smallestMass = float.MaxValue;
            var list = this.InnerContainer.InnerListForReading;
            for (int i = 0; i < list.Count; i++)
            {
                Thing candidate = list[i];
                float candidateMass = MassUtility.FindThingMass(candidate);
                if (candidateMass < smallestMass)
                {
                    smallestMass = candidateMass;
                    smallest = candidate;
                }
            }

            if (smallest == null)
            {
                break;
            }

            float unitMass = smallest.GetStatValue(StatDefOf.Mass);
            int countToEject;
            if (unitMass <= 0f)
            {
                countToEject = 1;
            }
            else if (smallestMass <= massToEject)
            {
                countToEject = smallest.stackCount;
            }
            else
            {
                countToEject = Mathf.Max(1, Mathf.FloorToInt((massToEject + 0.0001f) / unitMass));
                countToEject = Math.Min(countToEject, smallest.stackCount);
            }

            Thing toEject;
            bool removedWholeStack = countToEject >= smallest.stackCount;
            if (removedWholeStack)
            {
                this.InnerContainer.Remove(smallest);
                toEject = smallest;
            }
            else
            {
                toEject = smallest.SplitOff(countToEject);
            }

            float ejectedMass = MassUtility.FindThingMass(toEject);
            if (!this.TryPlaceAroundPack(toEject, dropCenter, map))
            {
                // Not enough space around the pack: keep remaining items inside.
                if (!toEject.Destroyed && toEject.stackCount > 0)
                {
                    this.InnerContainer.TryAddBypassLimits(toEject, canMergeWithExistingStacks: true);
                }
                break;
            }

            massToEject = Math.Max(0f, massToEject - (unitMass <= 0f ? 1f : ejectedMass));
        }

        this.SyncStoredDef();
    }

    public bool EmptyContents(bool silent = false)
    {
        if (this.InnerContainer.Count == 0)
        {
            return true;
        }

        if (!this.TryGetDropLocation(out IntVec3 dropCenter, out Map map))
        {
            return false;
        }

        List<Thing> snapshot = this.InnerContainer.InnerListForReading.ToList();
        int remainingStacks = 0;

        for (int i = 0; i < snapshot.Count; i++)
        {
            Thing item = snapshot[i];
            this.InnerContainer.Remove(item);

            if (!this.TryPlaceAroundPack(item, dropCenter, map))
            {
                remainingStacks++;
                if (!item.Destroyed && item.stackCount > 0)
                {
                    this.InnerContainer.TryAddBypassLimits(item, canMergeWithExistingStacks: true);
                }
            }
        }

        this.SyncStoredDef();

        if (!silent && remainingStacks > 0)
        {
            Messages.Message(
                "Not enough space around Quantum Storage Pack; remaining items stayed in the pack.",
                this.parent,
                MessageTypeDefOf.CautionInput
            );
        }

        return this.InnerContainer.Count == 0;
    }

    public override IEnumerable<Gizmo> CompGetGizmosExtra()
    {
        foreach (Gizmo gizmo in base.CompGetGizmosExtra())
        {
            yield return gizmo;
        }

        Command_Action emptyAction = new Command_Action
        {
            defaultLabel = "Empty Pack",
            defaultDesc = "Empty all stored contents directly onto the floor around this pack. Items that cannot fit will remain in the pack.",
            icon = UI_EMPTY_PACK,
            activateSound = SoundDefOf.Click,
            action = () => this.EmptyContents()
        };

        if (this.InnerContainer.Count == 0)
        {
            emptyAction.Disable("Pack is empty.");
        }

        yield return emptyAction;
    }

    public override string TransformLabel(string label)
    {
        string result = base.TransformLabel(label);
        if (!this.IsMinified)
        {
            return result;
        }

        ThingDef itemDef = this.EffectiveStoredDef;
        if (itemDef == null || itemDef.label.NullOrEmpty())
        {
            return result;
        }

        return $"{itemDef.label} {result}";
    }

    private string GetChargeStatusString()
    {
        if (this.IsCharged)
        {
            return "Charged";
        }

        if (this.HasLiveGridPower() && this.powerComp != null && this.powerComp.PowerOn)
        {
            return "Charging";
        }

        return "Uncharged";
    }

    private void AppendHoldStatusLine(StringBuilder sb)
    {
        if (this.HasLiveGridPower() || this.offGridStartTick < 0)
        {
            return;
        }

        int holdTicks = Mathf.RoundToInt(this.Props.holdDays * GenDate.TicksPerDay);
        int remainingHoldTicks = (this.offGridStartTick + holdTicks) - Find.TickManager.TicksGame;
        sb.Append('\n');
        if (remainingHoldTicks > 0)
        {
            float remainingDays = remainingHoldTicks / (float)GenDate.TicksPerDay;
            sb.Append($"Hold remaining: {remainingDays:F1} days");
        }
        else
        {
            sb.Append("Power decaying: -1 W/hr (ejecting 1 kg/hr)");
        }
    }

    public string GetMinifiedInspectString()
    {
        StringBuilder sb = new StringBuilder();
        ThingDef itemDef = this.EffectiveStoredDef;

        if (itemDef != null)
        {
            sb.Append($"Stored: {itemDef.LabelCap} ({this.StoredUnitCount} / {this.Props.maxUnits} units, {this.StoredMass:F1} / {this.Props.maxMassKg:F0} kg)");
        }
        else
        {
            sb.Append($"Stored: Empty (0 / {this.Props.maxMassKg:F0} kg)");
        }

        sb.Append('\n');
        sb.Append($"Charge: {this.storedCharge:F0} / {this.Props.chargeWatts:F0} W ({this.GetChargeStatusString()})");

        if (itemDef != null)
        {
            this.AppendHoldStatusLine(sb);
        }

        return sb.ToString();
    }

    public override string CompInspectStringExtra()
    {
        StringBuilder sb = new StringBuilder();
        sb.Append($"Charge: {this.storedCharge:F0} / {this.Props.chargeWatts:F0} W ({this.GetChargeStatusString()})");

        ThingDef itemDef = this.EffectiveStoredDef;
        if (itemDef != null)
        {
            sb.Append('\n');
            sb.Append($"Stored: {itemDef.LabelCap} ({this.StoredUnitCount} / {this.Props.maxUnits} units)");
            sb.Append('\n');
            sb.Append($"Mass: {this.StoredMass:F1} / {this.Props.maxMassKg:F0} kg");
            this.AppendHoldStatusLine(sb);
        }
        else
        {
            sb.Append('\n');
            sb.Append($"Stored: Empty (0 / {this.Props.maxMassKg:F0} kg)");
        }

        return sb.ToString();
    }
}
