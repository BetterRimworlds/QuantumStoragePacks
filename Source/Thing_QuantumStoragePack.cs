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

using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace BetterRimworlds.QuantumStoragePacks;

[StaticConstructorOnStartup]
public class Thing_QuantumStoragePack : ThingWithComps, IStoreSettingsParent, IHaulDestination
{
    private static readonly Texture2D UI_MOVE_PACK = ContentFinder<Texture2D>.Get("UI/Designators/Haul", true);

    public StorageSettings settings;

    private CompQuantumStoragePack packComp;

    public CompQuantumStoragePack PackComp => this.packComp ??= this.GetComp<CompQuantumStoragePack>();

    public bool StorageTabVisible => this.PackComp?.EffectiveStoredDef == null;

    public bool HaulDestinationEnabled
    {
        get
        {
            CompQuantumStoragePack comp = this.packComp ??= this.GetComp<CompQuantumStoragePack>();
            return comp != null && comp.CanAcceptAnyNewItems;
        }
    }

    public StorageSettings GetStoreSettings()
    {
        return this.settings ?? this.EnsureStorageSettings();
    }

    public StorageSettings GetParentStoreSettings()
    {
        return null;
    }

    public void Notify_SettingsChanged()
    {
        QuantumStoragePackUtility.EnforcePackStoragePriority(this.settings);
        if (this.Spawned && this.Map != null)
        {
            this.Map.haulDestinationManager.Notify_HaulDestinationChangedPriority();
            this.PackComp?.SyncStoredHaulables(force: true);
        }
    }

    public bool Accepts(Thing t)
    {
        if (!this.Spawned)
        {
            return false;
        }

        CompQuantumStoragePack comp = this.packComp ??= this.GetComp<CompQuantumStoragePack>();
        return comp != null && comp.CanAccept(t);
    }

    private StorageSettings EnsureStorageSettings()
    {
        if (this.settings != null)
        {
            return this.settings;
        }

        this.settings = new StorageSettings(this);
        QuantumStoragePackUtility.EnforcePackStoragePriority(this.settings);
        return this.settings;
    }

    public void CopySettingsFrom(StorageSettings other)
    {
        if (other == null)
        {
            return;
        }

        this.EnsureStorageSettings();
        this.settings.CopyFrom(other);
    }

    public override void PostMake()
    {
        base.PostMake();
        this.EnsureStorageSettings();
    }

    public override void SpawnSetup(Map map, bool respawningAfterLoad)
    {
        this.EnsureStorageSettings();
        QuantumStoragePackUtility.EnforcePackStoragePriority(this.settings);
        base.SpawnSetup(map, respawningAfterLoad);
        Patch_StoreUtility_NonSlotFaction.RegisterPack(map, this);
        this.PackComp?.Notify_ElapsedTime();
        this.PackComp?.SyncStoredHaulables(force: true);
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Deep.Look(ref this.settings, "settings", this);

        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            this.EnsureStorageSettings();
            QuantumStoragePackUtility.EnforcePackStoragePriority(this.settings);
        }
    }

    public override void DeSpawn(DestroyMode mode = DestroyMode.Vanish)
    {
        Map map = this.Map;
        IntVec3 pos = this.Position;
        Patch_StoreUtility_NonSlotFaction.UnregisterPack(map, this);
        QuantumStoragePackUtility.CancelDestinationJobsTargeting(map, this);
        base.DeSpawn(mode);

        if (map != null && pos.IsValid)
        {
            CompQuantumChargingPad padComp = pos.GetFirstThing<Building_QuantumChargingPad>(map)?.GetComp<CompQuantumChargingPad>();
            padComp?.SyncPowerDraw(padComp.PackOnPad?.PackComp);
        }
    }

    public override void Destroy(DestroyMode mode = DestroyMode.Vanish)
    {
        Map prevMap = this.Spawned ? this.Map : null;
        IntVec3 prevPos = this.Spawned ? this.Position : IntVec3.Invalid;
        IThingHolder prevHolder = this.ParentHolder;
        this.PackComp?.RecoverContentsBeforeDestroy(mode, prevMap, prevPos, prevHolder);
        base.Destroy(mode);
    }

    public override IEnumerable<Gizmo> GetGizmos()
    {
        foreach (Gizmo gizmo in base.GetGizmos())
        {
            yield return gizmo;
        }

        foreach (Gizmo gizmo in StorageSettingsClipboard.CopyPasteGizmosFor(this.GetStoreSettings()))
        {
            yield return gizmo;
        }

        Command_Action moveAction = new Command_Action
        {
            defaultLabel = "BRW_QSP_MovePackLabel".Translate(),
            defaultDesc = "BRW_QSP_MovePackDesc".Translate(),
            icon = UI_MOVE_PACK,
            activateSound = SoundDefOf.Click,
            action = this.BeginMoveTargeting
        };

        if (!this.Spawned)
        {
            moveAction.Disable("BRW_QSP_MovePackNotOnMap".Translate());
        }

        yield return moveAction;
    }

    public override IEnumerable<FloatMenuOption> GetFloatMenuOptions(Pawn selPawn)
    {
        foreach (FloatMenuOption option in base.GetFloatMenuOptions(selPawn))
        {
            yield return option;
        }

        CompQuantumStoragePack comp = this.PackComp;
        if (selPawn == null
            || !this.Spawned
            || this.Map == null
            || comp == null
            || !comp.NeedsCharge
            || comp.ChargingPad != null)
        {
            yield break;
        }

        string label = "BRW_QSP_RechargeNowLabel".Translate();

        if (selPawn.WorkTagIsDisabled(WorkTags.Hauling)
            || !selPawn.health.capacities.CapableOf(PawnCapacityDefOf.Manipulation))
        {
            yield return new FloatMenuOption(
                "BRW_QSP_RechargeNowCannotHaul".Translate(label),
                null
            );
            yield break;
        }

        if (!selPawn.CanReach(this, PathEndMode.ClosestTouch, Danger.Deadly))
        {
            yield return new FloatMenuOption($"{label}: {"NoPath".Translate()}", null);
            yield break;
        }

        if (!selPawn.CanReserve(this, 1, -1))
        {
            yield return new FloatMenuOption($"{label}: {"Reserved".Translate()}", null);
            yield break;
        }

        Building_QuantumChargingPad pad = WorkGiver_ChargeQuantumPack.FindNearestAvailablePad(
            selPawn,
            this,
            Danger.Deadly
        );
        if (pad == null)
        {
            yield return new FloatMenuOption("BRW_QSP_RechargeNowNoPad".Translate(label), null);
            yield break;
        }

        yield return FloatMenuUtility.DecoratePrioritizedTask(
            new FloatMenuOption(
                label,
                () =>
                {
                    Building_QuantumChargingPad targetPad = WorkGiver_ChargeQuantumPack.FindNearestAvailablePad(
                        selPawn,
                        this,
                        Danger.Deadly
                    );
                    if (targetPad == null)
                    {
                        return;
                    }

                    Job job = JobMaker.MakeJob(
                        QuantumChargingDefOf.BRW_ChargeQuantumPack,
                        this,
                        targetPad,
                        targetPad.Position
                    );
                    job.count = 1;
                    selPawn.jobs.TryTakeOrderedJob(job, JobTag.Misc);
                },
                MenuOptionPriority.High
            ),
            selPawn,
            this
        );
    }

    private void BeginMoveTargeting()
    {
        Map map = this.Map;
        if (!this.Spawned || map == null)
        {
            return;
        }

        TargetingParameters targetParams = new TargetingParameters
        {
            canTargetLocations = true,
            canTargetPawns = false,
            canTargetBuildings = false,
            canTargetItems = false,
            canTargetFires = false,
            validator = target => target.Cell.IsValid
                && target.Cell.InBounds(map)
                && !target.Cell.Fogged(map)
                && target.Cell != this.Position
                && GenPlace.HaulPlaceBlockerIn(this, target.Cell, map, checkBlueprintsAndFrames: true) == null
        };

        Find.Targeter.BeginTargeting(targetParams, target => this.OrderMove(target.Cell, map));
    }

    private void OrderMove(IntVec3 destination, Map map)
    {
        Pawn pawn = this.FindBestHauler(destination, map);
        if (pawn == null)
        {
            Messages.Message(
                "BRW_QSP_NoReachableHauler".Translate(),
                this,
                MessageTypeDefOf.RejectInput,
                historical: false
            );
            return;
        }

        Job job = JobMaker.MakeJob(JobDefOf.HaulToCell, this, destination);
        job.count = 1;
        job.haulMode = HaulMode.ToCellNonStorage;
        job.ignoreDesignations = true;
        pawn.jobs.TryTakeOrderedJob(job);
    }

    private Pawn FindBestHauler(IntVec3 destination, Map map)
    {
        Pawn best = null;
        float bestDistance = float.MaxValue;

        List<Pawn> pawns = map.mapPawns.FreeColonistsSpawned;
        for (int i = 0; i < pawns.Count; i++)
        {
            Pawn pawn = pawns[i];
            if (pawn.Downed
                || pawn.Dead
                || pawn.Drafted
                || pawn.InMentalState
                || pawn.WorkTagIsDisabled(WorkTags.Hauling)
                || !pawn.health.capacities.CapableOf(PawnCapacityDefOf.Manipulation)
                || !this.Position.InAllowedArea(pawn)
                || !destination.InAllowedArea(pawn)
                || !pawn.CanReserve(this, 1, -1)
                || !pawn.CanReserve(destination, 1, -1)
                || !pawn.CanReach(this, PathEndMode.ClosestTouch, pawn.NormalMaxDanger())
                || !pawn.CanReach(destination, PathEndMode.ClosestTouch, pawn.NormalMaxDanger()))
            {
                continue;
            }

            float distance = pawn.Position.DistanceToSquared(this.Position);
            if (distance < bestDistance)
            {
                best = pawn;
                bestDistance = distance;
            }
        }

        return best;
    }
}
