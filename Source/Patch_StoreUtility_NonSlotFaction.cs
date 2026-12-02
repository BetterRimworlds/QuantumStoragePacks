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
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace BetterRimworlds.QuantumStoragePacks;

/// <summary>
/// Vanilla non-slot haul destinations require the candidate Thing's faction to
/// match the searching faction. Ordinary items have no faction, so a portable
/// pack would never be found as a cargo destination. Expose the player faction
/// on unowned portable packs only during the search, then restore null.
/// Nothing is saved with the temporary value.
/// </summary>
[HarmonyPatch]
internal static class Patch_StoreUtility_NonSlotFaction
{
    private static readonly FieldInfo FactionField = AccessTools.Field(typeof(Thing), "factionInt");

    public static MethodBase TargetMethod()
    {
        return AccessTools.Method(
                typeof(StoreUtility),
                nameof(StoreUtility.TryFindBestBetterNonSlotGroupStorageFor),
                new[]
                {
                    typeof(Thing),
                    typeof(Pawn),
                    typeof(Map),
                    typeof(StoragePriority),
                    typeof(Faction),
                    typeof(IHaulDestination).MakeByRefType(),
                    typeof(bool),
                    typeof(bool)
                }
            )
            ?? AccessTools.Method(
                typeof(StoreUtility),
                nameof(StoreUtility.TryFindBestBetterNonSlotGroupStorageFor),
                new[]
                {
                    typeof(Thing),
                    typeof(Pawn),
                    typeof(Map),
                    typeof(StoragePriority),
                    typeof(Faction),
                    typeof(IHaulDestination).MakeByRefType(),
                    typeof(bool)
                }
            )
            ?? AccessTools.Method(
                typeof(StoreUtility),
                nameof(StoreUtility.TryFindBestBetterNonSlotGroupStorageFor)
            );
    }

    internal struct SearchState
    {
        public List<Thing_QuantumStoragePack> FactionPatchedPacks;
        public Thing PreviousSearchItem;
    }

    public static void Prefix(Thing __0, Map map, Faction faction, ref SearchState __state)
    {
        __state.PreviousSearchItem = QuantumPackHaulSearchContext.SearchItem;
        QuantumPackHaulSearchContext.SearchItem = __0;
        QuantumPackHaulSearchContext.Depth++;

        if (FactionField == null || map?.haulDestinationManager == null || faction != Faction.OfPlayer)
        {
            return;
        }

        List<IHaulDestination> destinations = map.haulDestinationManager.AllHaulDestinationsListInPriorityOrder;
        for (int i = 0; i < destinations.Count; i++)
        {
            if (destinations[i] is Thing_QuantumStoragePack pack && pack.Faction == null)
            {
                FactionField.SetValue(pack, faction);
                __state.FactionPatchedPacks ??= new List<Thing_QuantumStoragePack>();
                __state.FactionPatchedPacks.Add(pack);
            }
        }
    }

    public static void Finalizer(ref SearchState __state)
    {
        QuantumPackHaulSearchContext.Depth = Math.Max(0, QuantumPackHaulSearchContext.Depth - 1);
        QuantumPackHaulSearchContext.SearchItem = __state.PreviousSearchItem;

        List<Thing_QuantumStoragePack> patched = __state.FactionPatchedPacks;
        if (patched == null || FactionField == null)
        {
            return;
        }

        for (int i = 0; i < patched.Count; i++)
        {
            Thing_QuantumStoragePack pack = patched[i];
            if (pack != null)
            {
                FactionField.SetValue(pack, null);
            }
        }

        __state.FactionPatchedPacks = null;
    }
}
