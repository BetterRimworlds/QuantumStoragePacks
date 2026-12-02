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
using RimWorld.Planet;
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

    // Legacy building packs use def.building.defaultStorageSettings instead.
    public StoragePriority defaultStoragePriority = StoragePriority.Preferred;

    public CompProperties_QuantumStoragePack()
    {
        this.compClass = typeof(CompQuantumStoragePack);
    }
}

public class QuantumPackThingOwner : ThingOwner<Thing>
{
    private readonly CompQuantumStoragePack packComp;
    private bool bypassLimits;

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

        if (this.bypassLimits)
        {
            return baseCount;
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
        bool prevBypass = this.bypassLimits;
        this.bypassLimits = true;
        try
        {
            if (base.TryAdd(item, canMergeWithExistingStacks))
            {
                this.packComp?.Notify_ItemAdded(itemDef);
                return true;
            }

            return false;
        }
        finally
        {
            this.bypassLimits = prevBypass;
        }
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
    private bool pendingFullEject = false;

    private CompPowerTrader powerComp;
    private bool wasCargoFull;

    public CompProperties_QuantumStoragePack Props => (CompProperties_QuantumStoragePack)this.props;

    public bool IsCharged => this.storedCharge >= this.Props.chargeWatts - 0.001f;

    public bool NeedsCharge => !this.IsCharged;

    public bool IsCargoFull
    {
        get
        {
            if (this.innerContainer == null || this.innerContainer.Count == 0)
            {
                return false;
            }

            if (this.StoredUnitCount >= this.Props.maxUnits)
            {
                return true;
            }

            float remainingMass = this.Props.maxMassKg - this.StoredMass;
            foreach (Thing item in this.innerContainer.InnerListForReading)
            {
                if (FitsOneUnit(remainingMass, item.GetStatValue(StatDefOf.Mass)))
                {
                    return false;
                }
            }

            return true;
        }
    }

    public bool CanAcceptAnyNewItems =>
        this.IsCharged
        && !this.pendingFullEject
        && this.pendingEjectKg <= 0f
        && this.StoredUnitCount < this.Props.maxUnits
        && this.StoredMass < this.Props.maxMassKg - 0.0001f;

    public bool IsMinified => this.parent?.ParentHolder is MinifiedThing;

    public bool IsPortableItem => this.parent is Thing_QuantumStoragePack;

    public float StoredCharge => this.storedCharge;

    public float ChargeCapacity => this.Props.chargeWatts;

    public float PendingEjectKg => this.pendingEjectKg;

    public bool PendingFullEject => this.pendingFullEject;

    public bool HasActiveOffGridTimer => this.offGridStartTick >= 0;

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

        this.RefreshCargoHauling();
    }

    private void RefreshCargoHauling()
    {
        if (this.parent is not Thing_QuantumStoragePack || !this.parent.Spawned)
        {
            return;
        }

        bool isFull = this.IsCargoFull;
        if (isFull != this.wasCargoFull)
        {
            this.wasCargoFull = isFull;
            this.parent.Map.listerHaulables.RecalcAllInCell(this.parent.Position);
        }
    }

    public override void PostSpawnSetup(bool respawningAfterLoad)
    {
        base.PostSpawnSetup(respawningAfterLoad);
        this.powerComp = this.parent.GetComp<CompPowerTrader>();
        this.EnsureQuantumContainer();
        this.SyncStoredDef();
        this.RefreshElapsedTime(allowEjection: true);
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
        IntVec3 previousPos = this.parent != null ? this.parent.Position : IntVec3.Invalid;
        this.RecoverContentsBeforeDestroy(mode, previousMap, previousPos, this.parent?.ParentHolder);
    }

    /// <summary>
    /// Extracts stored cargo before the pack is detached from its parent
    /// container on destruction (e.g., pawn inventory or caravan).
    /// </summary>
    public void RecoverContentsBeforeDestroy(DestroyMode mode, Map previousMap, IntVec3 previousPos, IThingHolder previousHolder)
    {
        if (mode == DestroyMode.Vanish || this.innerContainer == null || this.innerContainer.Count == 0)
        {
            return;
        }

        this.RefreshElapsedTime(allowEjection: false);

        List<Thing> snapshot = this.innerContainer.InnerListForReading.ToList();
        for (int i = 0; i < snapshot.Count; i++)
        {
            Thing item = snapshot[i];
            this.innerContainer.Remove(item);

            bool recovered = false;
            if (previousMap != null && previousPos.IsValid)
            {
                recovered = this.TryPlaceAroundPack(item, previousPos, previousMap)
                    || GenPlace.TryPlaceThing(item, previousPos, previousMap, ThingPlaceMode.Near);
            }
            else if (this.TryGetDropLocationFromHolder(null, previousHolder, out IntVec3 dropPos, out Map dropMap))
            {
                recovered = this.TryPlaceAroundPack(item, dropPos, dropMap)
                    || GenPlace.TryPlaceThing(item, dropPos, dropMap, ThingPlaceMode.Near);
            }
            else if (TryGetCaravanFromHolder(previousHolder, out Caravan caravan))
            {
                recovered = this.TryGiveToCaravan(item, caravan);
            }

            if (!recovered)
            {
                Log.Error($"[QuantumStoragePacks] Could not recover {item.LabelShort} from destroyed {this.parent?.LabelShort ?? "Quantum Storage Pack"}.");
            }
        }

        this.storedDef = null;
        this.pendingEjectKg = 0f;
        this.pendingFullEject = false;
        this.offGridStartTick = -1;
        this.lastDecayTick = -1;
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
        Scribe_Values.Look(ref this.pendingFullEject, "pendingFullEject", false);

        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            this.EnsureQuantumContainer();
#if RIMWORLD16 || RIMWORLD17
            this.innerContainer.dontTickContents = true;
#endif
            this.SyncStoredDef();
            this.RefreshElapsedTime(allowEjection: false);
        }
    }

    private void SyncStoredDef()
    {
        if (this.InnerContainer.Count == 0)
        {
            // An already-empty pack can be configured for its next delivery.
            if (this.storedDef != null)
            {
                this.storedDef = null;
                if (this.parent is IStoreSettingsParent storage)
                {
                    storage.GetStoreSettings().filter.SetDisallowAll();
                }
            }
        }
        else if (this.storedDef == null)
        {
            this.storedDef = this.InnerContainer[0].def;
        }

        this.RefreshCargoHauling();
    }

    internal CompQuantumChargingPad ChargingPad
    {
        get
        {
            if (!(this.parent is Thing_QuantumStoragePack) || !this.parent.Spawned || this.parent.Map == null)
            {
                return null;
            }

            Building_QuantumChargingPad pad = this.parent.Position.GetFirstThing<Building_QuantumChargingPad>(this.parent.Map);
            return pad?.GetComp<CompQuantumChargingPad>();
        }
    }

    private bool HasLiveGridPower()
    {
        if (this.parent is Thing_QuantumStoragePack)
        {
            CompQuantumChargingPad pad = this.ChargingPad;
            return pad != null && pad.HasLivePower;
        }

        return this.parent.Spawned
            && this.powerComp != null
            && this.powerComp.PowerNet != null
            && this.powerComp.PowerNet.HasActivePowerSource;
    }

    private bool IsGridPowerOn()
    {
        if (this.parent is Thing_QuantumStoragePack)
        {
            CompQuantumChargingPad pad = this.ChargingPad;
            return pad != null && pad.HasLivePower;
        }

        return this.powerComp != null && this.powerComp.PowerOn;
    }

    private void UpdatePowerDraw()
    {
        if (this.parent is Thing_QuantumStoragePack)
        {
            CompQuantumChargingPad pad = this.ChargingPad;
            if (pad != null)
            {
                pad.SyncPowerDraw(this);
            }
            return;
        }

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

    /// <summary>
    /// Public entry point used by the charging pad and by elapsed-time catch-up
    /// when a pack has been held off the map.
    /// </summary>
    public void Notify_ElapsedTime()
    {
        this.RefreshElapsedTime(allowEjection: true);
        this.UpdatePowerDraw();
    }

    /// <summary>
    /// Supplies charge from an active charging pad while maintaining pending
    /// ejection debt so recharging cannot erase missed off-grid decay.
    /// </summary>
    public void ReceiveGridChargeFromPad(int elapsedTicks)
    {
        if (this.parent == null || elapsedTicks <= 0)
        {
            return;
        }

        this.offGridStartTick = -1;
        this.lastDecayTick = -1;
        this.TryEjectPendingMass();

        if (!this.IsCharged)
        {
            float chargeGain = this.Props.chargePerHour * (elapsedTicks / (float)GenDate.TicksPerHour);
            this.storedCharge = Mathf.Min(this.Props.chargeWatts, this.storedCharge + chargeGain);
            if (this.IsCharged)
            {
                this.storedCharge = this.Props.chargeWatts;
            }
        }
    }

    public void GetProjectedCharge(out float projectedCharge, out bool projectedIsCharged)
    {
        this.ComputeProjectedState(out projectedCharge, out _, out _, out _, out _);
        projectedIsCharged = projectedCharge >= this.Props.chargeWatts - 0.001f;
    }

    private void ComputeProjectedState(
        out float projectedCharge,
        out float projectedPendingEjectKg,
        out bool projectedPendingFullEject,
        out int remainingHoldTicks,
        out bool isDecaying)
    {
        projectedCharge = this.storedCharge;
        projectedPendingEjectKg = this.pendingEjectKg;
        projectedPendingFullEject = this.pendingFullEject;
        remainingHoldTicks = 0;
        isDecaying = false;

        if (this.HasLiveGridPower())
        {
            return;
        }

        if (this.InnerContainer.Count == 0)
        {
            projectedPendingEjectKg = 0f;
            projectedPendingFullEject = false;
            return;
        }

        int now = Find.TickManager?.TicksGame ?? 0;
        int startTick = this.offGridStartTick >= 0 ? this.offGridStartTick : now;
        int holdTicks = Mathf.RoundToInt(this.Props.holdDays * GenDate.TicksPerDay);
        int decayStartTick = startTick + holdTicks;

        if (now < decayStartTick)
        {
            remainingHoldTicks = decayStartTick - now;
            return;
        }

        isDecaying = true;
        int decayAnchorTick = Math.Max(this.lastDecayTick, decayStartTick);
        int elapsedDecayTicks = now - decayAnchorTick;
        int hoursElapsed = elapsedDecayTicks / GenDate.TicksPerHour;

        if (hoursElapsed > 0)
        {
            float wattsLost = Mathf.Min(projectedCharge, hoursElapsed * this.Props.decayWattsPerHour);
            projectedCharge = Mathf.Max(0f, projectedCharge - wattsLost);
            projectedPendingEjectKg += wattsLost * this.Props.ejectKgPerWatt;
        }

        if (projectedCharge <= 0f)
        {
            projectedPendingFullEject = true;
        }
    }

    private void RefreshElapsedTime(bool allowEjection)
    {
        if (this.parent == null)
        {
            return;
        }

        this.powerComp ??= this.parent.GetComp<CompPowerTrader>();
        this.SyncStoredDef();

        if (this.HasLiveGridPower())
        {
            this.offGridStartTick = -1;
            this.lastDecayTick = -1;
            if (allowEjection)
            {
                this.TryEjectPendingMass();
            }
            return;
        }

        this.ProcessOffGridDecay(allowEjection);
    }

    private void ProcessOffGridDecay(bool allowEjection)
    {
        // Off-grid handling: hold stored mass for 5 days with zero loss, then
        // lose 1 W/hr and eject 1 kg/hr. The timestamps are deliberately based
        // on game ticks rather than map-only tick callbacks so held packs catch
        // up after caravans, save/load, and transport transitions.
        if (this.InnerContainer.Count == 0)
        {
            this.offGridStartTick = -1;
            this.lastDecayTick = -1;
            this.pendingEjectKg = 0f;
            this.pendingFullEject = false;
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

        if (this.storedCharge <= 0f && this.InnerContainer.Count > 0)
        {
            this.pendingFullEject = true;
        }

        if (allowEjection)
        {
            this.TryEjectPendingMass();
        }
    }

    public override void CompTickRare()
    {
        base.CompTickRare();

        this.powerComp ??= this.parent.GetComp<CompPowerTrader>();
        this.SyncStoredDef();

        if (this.IsPortableItem)
        {
            if (this.HasLiveGridPower())
            {
                // The charging pad drives ReceiveGridChargeFromPad and power draw.
                // Still clear off-grid hold timers and discharge any pending debt.
                this.offGridStartTick = -1;
                this.lastDecayTick = -1;
                this.TryEjectPendingMass();
            }
            else
            {
                this.ProcessOffGridDecay(allowEjection: true);
            }

            return;
        }

        bool hasLiveGrid = this.HasLiveGridPower();
        bool powerOn = this.IsGridPowerOn();

        if (hasLiveGrid && powerOn)
        {
            // Connected to live power: keep hold timers fresh. Pending ejection
            // debt is retained until it can actually be discharged, so
            // recharging cannot erase missing decay.
            this.offGridStartTick = -1;
            this.lastDecayTick = -1;
            this.TryEjectPendingMass();

            if (!this.IsCharged)
            {
                this.UpdatePowerDraw();

                float chargeGain = this.Props.chargePerHour * (GenTicks.TickRareInterval / (float)GenDate.TicksPerHour);
                this.storedCharge = Mathf.Min(this.Props.chargeWatts, this.storedCharge + chargeGain);

                if (this.IsCharged)
                {
                    this.storedCharge = this.Props.chargeWatts;
                    this.UpdatePowerDraw();
                }
            }
            else
            {
                this.UpdatePowerDraw();
            }

            // Legacy installed packs still absorb loose items on their cell.
            // New item packs use explicit hauling transfers instead, which
            // avoids fighting a haul job that is already carrying the item.
            this.AbsorbItemsOnCell();
            return;
        }

        this.UpdatePowerDraw();
        this.ProcessOffGridDecay(allowEjection: true);
    }

    public int GetMaxAcceptableCount(Thing item)
    {
        if (item == null || item.Destroyed || item.stackCount <= 0)
        {
            return 0;
        }

        if (this.parent is IStoreSettingsParent storage && !storage.GetStoreSettings().AllowedToAccept(item))
        {
            return 0;
        }

        this.ComputeProjectedState(
            out float projectedCharge,
            out float projectedPendingEjectKg,
            out bool projectedPendingFullEject,
            out _,
            out _
        );

        if (projectedCharge < this.Props.chargeWatts - 0.001f
            || projectedPendingFullEject
            || projectedPendingEjectKg > 0f)
        {
            return 0;
        }

        if (item == this.parent
            || item is Pawn
            || item is MinifiedThing
            || item.def.category != ThingCategory.Item
            || QuantumStoragePackUtility.IsQuantumStoragePackOrWrapper(item)
            || QuantumStoragePackUtility.IsInsideQuantumStoragePack(item))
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
            if (!FitsOneUnit(remainingMass, unitMass))
            {
                return 0;
            }

            maxByMass = Mathf.FloorToInt((remainingMass + 0.0001f) / unitMass);
        }

        int allowed = Math.Min(item.stackCount, Math.Min(remainingUnits, maxByMass));
        return Math.Max(0, allowed);
    }

    public int GetMaxAcceptableCountForHaulJob(Thing item, Pawn excludePawn = null)
    {
        int physicalMax = this.GetMaxAcceptableCount(item);
        if (physicalMax <= 0)
        {
            return 0;
        }

        QuantumStoragePackUtility.GetInFlightHaulCargo(
            this.parent,
            excludePawn,
            out ThingDef pendingDef,
            out int inFlightUnits,
            out float inFlightMass
        );

        if (pendingDef != null && pendingDef != item.def)
        {
            return 0;
        }

        if (inFlightUnits <= 0 && inFlightMass <= 0f)
        {
            return physicalMax;
        }

        int remainingUnits = this.Props.maxUnits - this.StoredUnitCount - inFlightUnits;
        if (remainingUnits <= 0)
        {
            return 0;
        }

        float remainingMass = this.Props.maxMassKg - this.StoredMass - inFlightMass;
        float unitMass = item.GetStatValue(StatDefOf.Mass);

        int maxByMass;
        if (unitMass <= 0f)
        {
            maxByMass = remainingUnits;
        }
        else
        {
            if (!FitsOneUnit(remainingMass, unitMass))
            {
                return 0;
            }

            maxByMass = Mathf.FloorToInt((remainingMass + 0.0001f) / unitMass);
        }

        int allowed = Math.Min(physicalMax, Math.Min(remainingUnits, maxByMass));
        return Math.Max(0, allowed);
    }

    private static bool FitsOneUnit(float remainingMass, float unitMass)
    {
        return unitMass <= 0f || remainingMass >= unitMass - 0.0001f;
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

        List<Thing> thingsAtCell = this.parent.Map.thingGrid.ThingsListAt(this.parent.Position).ToList();
        for (int i = 0; i < thingsAtCell.Count; i++)
        {
            Thing thing = thingsAtCell[i];
            if (thing == this.parent || thing.Destroyed || thing.def.category != ThingCategory.Item)
            {
                continue;
            }

            this.TryAbsorb(thing);
        }
    }

    private bool TryGetDropLocation(out IntVec3 position, out Map map)
    {
        return this.TryGetDropLocationFromHolder(this.parent, this.parent?.ParentHolder, out position, out map);
    }

    private bool TryGetDropLocationFromHolder(Thing packThing, IThingHolder holder, out IntVec3 position, out Map map)
    {
        if (packThing != null && packThing.Spawned && packThing.Map != null)
        {
            position = packThing.Position;
            map = packThing.Map;
            return true;
        }

        if (holder is MinifiedThing minified && minified.Spawned && minified.Map != null)
        {
            position = minified.Position;
            map = minified.Map;
            return true;
        }

        IThingHolder rootTarget = holder ?? this;
        map = ThingOwnerUtility.GetRootMap(rootTarget);
        position = ThingOwnerUtility.GetRootPosition(rootTarget);
        return map != null && position.IsValid;
    }

    private bool TryGetCaravan(out Caravan caravan)
    {
        return TryGetCaravanFromHolder(this.parent?.ParentHolder, out caravan);
    }

    private static bool TryGetCaravanFromHolder(IThingHolder holder, out Caravan caravan)
    {
        for (IThingHolder current = holder; current != null; current = current.ParentHolder)
        {
            if (current is Caravan found)
            {
                caravan = found;
                return true;
            }
        }

        caravan = null;
        return false;
    }

    private bool TryGiveToCaravan(Thing thing, Caravan caravan)
    {
        Pawn pawn = CaravanInventoryUtility.FindPawnToMoveInventoryTo(
            thing,
            caravan.PawnsListForReading,
            null
        );

        return pawn != null && pawn.inventory.innerContainer.TryAdd(thing);
    }

    private bool TryPlaceEjectedThing(Thing thing)
    {
        if (this.TryGetDropLocation(out IntVec3 dropCenter, out Map map))
        {
            return this.TryPlaceAroundPack(thing, dropCenter, map);
        }

        if (this.TryGetCaravan(out Caravan caravan))
        {
            return this.TryGiveToCaravan(thing, caravan);
        }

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

    private void TryEjectPendingMass()
    {
        if (this.InnerContainer.Count == 0)
        {
            this.pendingEjectKg = 0f;
            this.pendingFullEject = false;
            return;
        }

        if (this.pendingFullEject)
        {
            if (this.EmptyContents(silent: true, refreshElapsed: false))
            {
                this.pendingEjectKg = 0f;
                this.pendingFullEject = false;
            }
            return;
        }

        if (this.pendingEjectKg > 0f)
        {
            this.TryEjectSmallestMass(ref this.pendingEjectKg);
        }
    }

    private void TryEjectSmallestMass(ref float massToEject)
    {
        if (!this.TryGetDropLocation(out _, out _) && !this.TryGetCaravan(out _))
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
            if (!this.TryPlaceEjectedThing(toEject))
            {
                // No valid destination (blocked map cell, no caravan pawn, a
                // transport holder, and so on): keep the cargo and the debt.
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

    public bool EmptyContents(bool silent = false, bool refreshElapsed = true)
    {
        if (refreshElapsed)
        {
            this.RefreshElapsedTime(allowEjection: false);
        }

        if (this.InnerContainer.Count == 0)
        {
            return true;
        }

        List<Thing> snapshot = this.InnerContainer.InnerListForReading.ToList();
        int remainingStacks = 0;

        for (int i = 0; i < snapshot.Count; i++)
        {
            Thing item = snapshot[i];
            this.InnerContainer.Remove(item);

            if (!this.TryPlaceEjectedThing(item))
            {
                remainingStacks++;
                if (!item.Destroyed && item.stackCount > 0)
                {
                    this.InnerContainer.TryAddBypassLimits(item, canMergeWithExistingStacks: true);
                }
            }
        }

        this.SyncStoredDef();
        if (this.InnerContainer.Count == 0)
        {
            this.pendingEjectKg = 0f;
            this.pendingFullEject = false;
            this.offGridStartTick = -1;
            this.lastDecayTick = -1;
        }

        if (!silent && remainingStacks > 0)
        {
            Messages.Message(
                "BRW_QSP_NotEnoughSpace".Translate(),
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
            defaultLabel = "BRW_QSP_EmptyPackLabel".Translate(),
            defaultDesc = "BRW_QSP_EmptyPackDesc".Translate(),
            icon = UI_EMPTY_PACK,
            activateSound = SoundDefOf.Click,
            action = () => this.EmptyContents()
        };

        if (this.InnerContainer.Count == 0)
        {
            emptyAction.Disable("BRW_QSP_PackEmptyDisabled".Translate());
        }

        yield return emptyAction;
    }

    public override string TransformLabel(string label)
    {
        string result = base.TransformLabel(label);
        if (!this.IsPortableItem && !this.IsMinified)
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

    private string GetChargeStatusString(float charge)
    {
        if (charge >= this.Props.chargeWatts - 0.001f)
        {
            return "BRW_QSP_StatusCharged".Translate();
        }

        if (this.HasLiveGridPower() && this.IsGridPowerOn())
        {
            return "BRW_QSP_StatusCharging".Translate();
        }

        return "BRW_QSP_StatusUncharged".Translate();
    }

    private void AppendHoldStatusLine(StringBuilder sb, int remainingHoldTicks, bool isDecaying)
    {
        if (this.HasLiveGridPower())
        {
            return;
        }

        if (remainingHoldTicks > 0)
        {
            float remainingDays = remainingHoldTicks / (float)GenDate.TicksPerDay;
            sb.Append('\n');
            sb.Append("BRW_QSP_HoldRemaining".Translate(remainingDays.ToString("F1")));
        }
        else if (isDecaying)
        {
            sb.Append('\n');
            sb.Append("BRW_QSP_PowerDecaying".Translate());
        }
    }

    public string GetMinifiedInspectString()
    {
        this.ComputeProjectedState(
            out float projectedCharge,
            out float projectedPendingEjectKg,
            out bool projectedPendingFullEject,
            out int remainingHoldTicks,
            out bool isDecaying
        );

        StringBuilder sb = new StringBuilder();
        ThingDef itemDef = this.EffectiveStoredDef;

        if (itemDef != null)
        {
            sb.Append("BRW_QSP_MinifiedStored".Translate(
                itemDef.LabelCap,
                this.StoredUnitCount,
                this.Props.maxUnits,
                this.StoredMass.ToString("F1"),
                this.Props.maxMassKg.ToString("F0")
            ));
        }
        else
        {
            sb.Append("BRW_QSP_StoredEmpty".Translate(this.Props.maxMassKg.ToString("F0")));
        }

        sb.Append('\n');
        sb.Append("BRW_QSP_ChargeLine".Translate(
            projectedCharge.ToString("F0"),
            this.Props.chargeWatts.ToString("F0"),
            this.GetChargeStatusString(projectedCharge)
        ));

        if (itemDef != null)
        {
            this.AppendHoldStatusLine(sb, remainingHoldTicks, isDecaying);
        }

        if (projectedPendingFullEject)
        {
            sb.Append('\n');
            sb.Append("BRW_QSP_PendingFullEjection".Translate());
        }
        else if (projectedPendingEjectKg > 0f)
        {
            sb.Append('\n');
            sb.Append("BRW_QSP_PendingEjection".Translate(projectedPendingEjectKg.ToString("F1")));
        }

        return sb.ToString();
    }

    public override string CompInspectStringExtra()
    {
        this.ComputeProjectedState(
            out float projectedCharge,
            out float projectedPendingEjectKg,
            out bool projectedPendingFullEject,
            out int remainingHoldTicks,
            out bool isDecaying
        );

        StringBuilder sb = new StringBuilder();
        sb.Append("BRW_QSP_ChargeLine".Translate(
            projectedCharge.ToString("F0"),
            this.Props.chargeWatts.ToString("F0"),
            this.GetChargeStatusString(projectedCharge)
        ));

        ThingDef itemDef = this.EffectiveStoredDef;
        if (itemDef != null)
        {
            sb.Append('\n');
            sb.Append("BRW_QSP_InspectStored".Translate(itemDef.LabelCap, this.StoredUnitCount, this.Props.maxUnits));
            sb.Append('\n');
            sb.Append("BRW_QSP_InspectMass".Translate(this.StoredMass.ToString("F1"), this.Props.maxMassKg.ToString("F0")));
            this.AppendHoldStatusLine(sb, remainingHoldTicks, isDecaying);
        }
        else
        {
            sb.Append('\n');
            sb.Append("BRW_QSP_StoredEmpty".Translate(this.Props.maxMassKg.ToString("F0")));
        }

        if (projectedPendingFullEject)
        {
            sb.Append('\n');
            sb.Append("BRW_QSP_PendingFullEjection".Translate());
        }
        else if (projectedPendingEjectKg > 0f)
        {
            sb.Append('\n');
            sb.Append("BRW_QSP_PendingEjection".Translate(projectedPendingEjectKg.ToString("F1")));
        }

        return sb.ToString();
    }

    public bool ContentsGroupCompatibleWith(CompQuantumStoragePack other)
    {
        if (other == null)
        {
            return false;
        }

        if (this.IsCharged != other.IsCharged
            || Mathf.RoundToInt(this.StoredCharge) != Mathf.RoundToInt(other.StoredCharge)
            || Mathf.RoundToInt(this.PendingEjectKg * 10f) != Mathf.RoundToInt(other.PendingEjectKg * 10f)
            || this.PendingFullEject != other.PendingFullEject
            || this.HasActiveOffGridTimer != other.HasActiveOffGridTimer
            || this.EffectiveStoredDef != other.EffectiveStoredDef
            || this.StoredUnitCount != other.StoredUnitCount)
        {
            return false;
        }

        if (this.StoredUnitCount > 0)
        {
            if (Mathf.Abs(this.StoredMass - other.StoredMass) > 0.05f)
            {
                return false;
            }

            Thing firstA = this.innerContainer != null && this.innerContainer.Count > 0 ? this.innerContainer[0] : null;
            Thing firstB = other.innerContainer != null && other.innerContainer.Count > 0 ? other.innerContainer[0] : null;
            if (firstA != null && firstB != null)
            {
                if (firstA.Stuff != firstB.Stuff)
                {
                    return false;
                }

                bool hasQualA = firstA.TryGetQuality(out QualityCategory qualA);
                bool hasQualB = firstB.TryGetQuality(out QualityCategory qualB);
                if (hasQualA != hasQualB || (hasQualA && qualA != qualB))
                {
                    return false;
                }
            }
        }

        return true;
    }
}
