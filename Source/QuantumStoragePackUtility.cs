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
using Verse;
using Verse.AI;

namespace BetterRimworlds.QuantumStoragePacks;

public static class QuantumStoragePackUtility
{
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

        if (thing is MinifiedThing minified && IsQuantumStoragePackOrWrapper(minified.InnerThing))
        {
            return true;
        }

        if (thing is ThingWithComps withComps && withComps.GetComp<CompQuantumStoragePack>() != null)
        {
            return true;
        }

        if (thing.def?.comps != null)
        {
            for (int i = 0; i < thing.def.comps.Count; i++)
            {
                if (thing.def.comps[i].compClass == typeof(CompQuantumStoragePack))
                {
                    return true;
                }
            }
        }

        return false;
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
