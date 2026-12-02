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
using System.Reflection;
using HarmonyLib;
using Verse;
using Verse.AI;

namespace BetterRimworlds.QuantumStoragePacks;

internal static class QuantumPackHaulSearchContext
{
    [ThreadStatic]
    public static int Depth;

    [ThreadStatic]
    public static Thing SearchItem;
}

/// <summary>
/// Allows multiple haulers to reserve a Quantum Storage Pack concurrently
/// during non-slot storage searches while respecting in-flight cargo limits
/// and single-item-type locking. Exclusive (maxPawns = 1) jobs such as moving
/// or charging a pack still conflict cleanly with loading jobs.
/// </summary>
[HarmonyPatch]
internal static class Patch_ReservationManager_CanReserve
{
    public static MethodBase TargetMethod()
    {
        return AccessTools.Method(
                typeof(ReservationManager),
                nameof(ReservationManager.CanReserve),
                new[]
                {
                    typeof(Pawn),
                    typeof(LocalTargetInfo),
                    typeof(int),
                    typeof(int),
                    typeof(ReservationLayerDef),
                    typeof(bool)
                }
            )
            ?? AccessTools.Method(typeof(ReservationManager), nameof(ReservationManager.CanReserve));
    }

    public static bool Prefix(
        Pawn claimant,
        LocalTargetInfo target,
        ref int maxPawns,
        ref int stackCount,
        ReservationLayerDef layer,
        bool ignoreOtherReservations,
        ref bool __result)
    {
        if (QuantumPackHaulSearchContext.Depth <= 0
            || maxPawns != 1
            || stackCount != -1
            || layer != null
            || ignoreOtherReservations
            || !target.HasThing)
        {
            return true;
        }

        Thing thing = target.Thing;
        if (!QuantumStoragePackUtility.IsQuantumStoragePackThing(thing))
        {
            return true;
        }

        CompQuantumStoragePack packComp = QuantumStoragePackUtility.GetPackComp(thing);
        if (packComp == null)
        {
            return true;
        }

        Thing searchItem = QuantumPackHaulSearchContext.SearchItem;
        if (searchItem != null && packComp.GetMaxAcceptableCountForHaulJob(searchItem, claimant) <= 0)
        {
            __result = false;
            return false;
        }

        maxPawns = QuantumStoragePackUtility.MaxConcurrentHaulers;
        stackCount = 0;
        return true;
    }
}

/// <summary>
/// Clamps HaulToContainer job counts to the pack's remaining capacity after
/// subtracting cargo already in flight from other haulers.
/// </summary>
[HarmonyPatch]
internal static class Patch_HaulAIUtility_HaulToContainerJob
{
    public static MethodBase TargetMethod()
    {
        return AccessTools.Method(
                typeof(HaulAIUtility),
                nameof(HaulAIUtility.HaulToContainerJob),
                new[] { typeof(Pawn), typeof(Thing), typeof(Thing) }
            )
            ?? AccessTools.Method(typeof(HaulAIUtility), nameof(HaulAIUtility.HaulToContainerJob));
    }

    public static void Postfix(Pawn p, Thing t, Thing container, ref Job __result)
    {
        if (__result == null || t == null || !QuantumStoragePackUtility.IsQuantumStoragePackThing(container))
        {
            return;
        }

        CompQuantumStoragePack packComp = QuantumStoragePackUtility.GetPackComp(container);
        if (packComp == null)
        {
            return;
        }

        int available = packComp.GetMaxAcceptableCountForHaulJob(t, p);
        if (available <= 0)
        {
            __result = null;
            return;
        }

        if (__result.count <= 0 || __result.count > available)
        {
            __result.count = available;
        }
    }
}

/// <summary>
/// Reserves Quantum Storage Packs with a shared maxPawns cap on HaulToContainer
/// jobs so multiple haulers can load the same pack in parallel.
/// </summary>
[HarmonyPatch]
internal static class Patch_JobDriver_HaulToContainer_Reservations
{
    public static MethodBase TargetMethod()
    {
        return AccessTools.Method(
                typeof(JobDriver_HaulToContainer),
                nameof(JobDriver_HaulToContainer.TryMakePreToilReservations),
                new[] { typeof(bool) }
            )
            ?? AccessTools.Method(
                typeof(JobDriver_HaulToContainer),
                nameof(JobDriver_HaulToContainer.TryMakePreToilReservations)
            );
    }

    public static bool Prefix(JobDriver_HaulToContainer __instance, bool errorOnFailed, ref bool __result)
    {
        Job job = __instance?.job;
        Thing container = job?.targetB.Thing;
        if (!QuantumStoragePackUtility.IsQuantumStoragePackThing(container))
        {
            return true;
        }

        Pawn pawn = __instance.pawn;
        if (!pawn.Reserve(job.GetTarget(TargetIndex.A), job, 1, -1, null, errorOnFailed))
        {
            __result = false;
            return false;
        }

        if (!pawn.Reserve(
                job.GetTarget(TargetIndex.B),
                job,
                QuantumStoragePackUtility.MaxConcurrentHaulers,
                0,
                null,
                errorOnFailed))
        {
            __result = false;
            return false;
        }

        pawn.ReserveAsManyAsPossible(job.GetTargetQueue(TargetIndex.A), job, 1, -1, null);
        pawn.ReserveAsManyAsPossible(
            job.GetTargetQueue(TargetIndex.B),
            job,
            QuantumStoragePackUtility.MaxConcurrentHaulers,
            0,
            null
        );

        __result = true;
        return false;
    }
}
