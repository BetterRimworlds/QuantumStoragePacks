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
using RimWorld;
using Verse;
using Verse.AI;

namespace BetterRimworlds.QuantumStoragePacks;

public static class QuantumStoragePackUtility
{
    public const int MaxConcurrentHaulers = 16;

    // StoragePriority ends at Critical. Haul code orders destinations by the
    // enum's integer value, so one past Critical outranks every stockpile.
    public static readonly StoragePriority PackStoragePriority = (StoragePriority)((int)StoragePriority.Critical + 1);

    public static void EnforcePackStoragePriority(StorageSettings settings)
    {
        if (settings != null && settings.Priority != PackStoragePriority)
        {
            settings.Priority = PackStoragePriority;
        }
    }

    /// <summary>
    /// Items already in a stockpile stay off the haul list until their cell is
    /// checked again. Spawning a pack or changing what it accepts does not
    /// check those cells. Walk them now. Do not call
    /// ListerHaulables.Notify_SlotGroupChanged: that also strips haul
    /// designations from items the stockpile still accepts.
    /// </summary>
    public static void RecalcStoredHaulables(Map map)
    {
        if (map?.listerHaulables == null || map.haulDestinationManager == null)
        {
            return;
        }

        List<SlotGroup> groups = map.haulDestinationManager.AllGroupsListForReading;
        for (int i = 0; i < groups.Count; i++)
        {
            List<IntVec3> cells = groups[i]?.CellsList;
            if (cells == null)
            {
                continue;
            }

            for (int c = 0; c < cells.Count; c++)
            {
                map.listerHaulables.RecalcAllInCell(cells[c]);
            }
        }
    }

    public static bool IsQuantumStoragePackThing(Thing thing)
    {
        return thing is Thing_QuantumStoragePack || thing is Building_QuantumStoragePack;
    }

    public static void GetInFlightHaulCargo(
        Thing packThing,
        Pawn excludePawn,
        out ThingDef pendingDef,
        out int inFlightUnits,
        out float inFlightMass)
    {
        pendingDef = null;
        inFlightUnits = 0;
        inFlightMass = 0f;

        if (packThing == null || !packThing.Spawned || packThing.Map == null)
        {
            return;
        }

        var pawns = packThing.Map.mapPawns.AllPawnsSpawned;
        for (int i = 0; i < pawns.Count; i++)
        {
            Pawn pawn = pawns[i];
            if (pawn == null || pawn == excludePawn)
            {
                continue;
            }

            Job job = pawn.jobs?.curJob;
            if (job == null || job.def != JobDefOf.HaulToContainer || job.targetB.Thing != packThing)
            {
                continue;
            }

            Thing carried = pawn.carryTracker?.CarriedThing;
            if (carried != null && !carried.Destroyed && carried.stackCount > 0)
            {
                pendingDef ??= carried.def;
                inFlightUnits += carried.stackCount;
                inFlightMass += MassUtility.FindThingMass(carried);
            }
            else
            {
                Thing targetItem = job.targetA.Thing;
                if (targetItem != null && !targetItem.Destroyed && targetItem.stackCount > 0)
                {
                    int planned = job.count > 0 ? Math.Min(job.count, targetItem.stackCount) : targetItem.stackCount;
                    pendingDef ??= targetItem.def;
                    inFlightUnits += planned;
                    inFlightMass += planned * targetItem.GetStatValue(StatDefOf.Mass);
                }
            }

            List<LocalTargetInfo> queueA = job.targetQueueA;
            if (queueA != null && queueA.Count > 0)
            {
                List<int> countQueue = job.countQueue;
                for (int q = 0; q < queueA.Count; q++)
                {
                    Thing queuedItem = queueA[q].Thing;
                    if (queuedItem == null
                        || queuedItem.Destroyed
                        || queuedItem.stackCount <= 0
                        || queuedItem == carried
                        || queuedItem == job.targetA.Thing)
                    {
                        continue;
                    }

                    int planned = countQueue != null && q < countQueue.Count && countQueue[q] > 0
                        ? Math.Min(countQueue[q], queuedItem.stackCount)
                        : queuedItem.stackCount;
                    pendingDef ??= queuedItem.def;
                    inFlightUnits += planned;
                    inFlightMass += planned * queuedItem.GetStatValue(StatDefOf.Mass);
                }
            }
        }
    }

    public static CompQuantumStoragePack GetPackComp(Thing thing)
    {
        if (thing is MinifiedThing minified)
        {
            thing = minified.InnerThing;
        }

        if (thing is Thing_QuantumStoragePack portablePack)
        {
            return portablePack.PackComp;
        }

        if (thing is Building_QuantumStoragePack buildingPack)
        {
            return buildingPack.PackComp;
        }

        return thing?.TryGetComp<CompQuantumStoragePack>();
    }

    private static readonly Dictionary<ThingDef, bool> PackCompDefCache = new();

    private static bool DefHasPackComp(ThingDef def)
    {
        if (def == null)
        {
            return false;
        }

        if (PackCompDefCache.TryGetValue(def, out bool hasPackComp))
        {
            return hasPackComp;
        }

        bool found = false;
        List<CompProperties> comps = def.comps;
        if (comps != null)
        {
            for (int i = 0; i < comps.Count; i++)
            {
                Type compClass = comps[i]?.compClass;
                if (compClass != null && typeof(CompQuantumStoragePack).IsAssignableFrom(compClass))
                {
                    found = true;
                    break;
                }
            }
        }

        PackCompDefCache[def] = found;
        return found;
    }

    public static bool IsQuantumStoragePackOrWrapper(Thing thing)
    {
        if (thing == null)
        {
            return false;
        }

        if (thing is Thing_QuantumStoragePack || thing is Building_QuantumStoragePack)
        {
            return true;
        }

        if (thing is MinifiedThing minified)
        {
            return IsQuantumStoragePackOrWrapper(minified.InnerThing);
        }

        return DefHasPackComp(thing.def);
    }

    public static bool IsInsideQuantumStoragePack(Thing thing)
    {
        for (IThingHolder holder = thing.ParentHolder; holder != null; holder = holder.ParentHolder)
        {
            if (holder is CompQuantumStoragePack)
            {
                return true;
            }
        }

        return false;
    }

    public static void CancelDestinationJobsTargeting(Map map, Thing target)
    {
        if (map == null || target == null)
        {
            return;
        }

        var pawns = map.mapPawns.AllPawnsSpawned;
        for (int i = 0; i < pawns.Count; i++)
        {
            Pawn pawn = pawns[i];
            Job job = pawn.jobs?.curJob;
            if (job == null)
            {
                continue;
            }

            if (job.targetB.Thing == target
                || job.targetC.Thing == target
                || ContainsTarget(job.targetQueueB, target))
            {
                pawn.jobs.EndCurrentJob(JobCondition.Incompletable);
            }
        }
    }

    public static void CancelJobsTargeting(Map map, Thing target)
    {
        if (map == null || target == null)
        {
            return;
        }

        map.reservationManager.ReleaseAllForTarget(target);

        var pawns = map.mapPawns.AllPawnsSpawned;
        for (int i = 0; i < pawns.Count; i++)
        {
            Pawn pawn = pawns[i];
            Job job = pawn.jobs?.curJob;
            if (job == null)
            {
                continue;
            }

            if (job.targetA.Thing == target
                || job.targetB.Thing == target
                || job.targetC.Thing == target
                || ContainsTarget(job.targetQueueA, target)
                || ContainsTarget(job.targetQueueB, target))
            {
                pawn.jobs.EndCurrentJob(JobCondition.InterruptForced);
            }
        }
    }

    private static bool ContainsTarget(List<LocalTargetInfo> targets, Thing target)
    {
        if (targets == null)
        {
            return false;
        }

        for (int i = 0; i < targets.Count; i++)
        {
            if (targets[i].Thing == target)
            {
                return true;
            }
        }

        return false;
    }
}
