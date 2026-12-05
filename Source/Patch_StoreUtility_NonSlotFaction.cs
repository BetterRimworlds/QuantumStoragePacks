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
using System.Runtime.CompilerServices;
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
    private static readonly AccessTools.FieldRef<Thing, Faction> FactionFieldRef =
        AccessTools.FieldRefAccess<Thing, Faction>("factionInt");

    private static readonly ConditionalWeakTable<Map, List<Thing_QuantumStoragePack>> SpawnedPacksByMap = new();

    [ThreadStatic]
    private static List<Thing_QuantumStoragePack> PatchedPackStack;

    internal static void RegisterPack(Map map, Thing_QuantumStoragePack pack)
    {
        if (map == null || pack == null)
        {
            return;
        }

        List<Thing_QuantumStoragePack> list = SpawnedPacksByMap.GetOrCreateValue(map);
        if (!list.Contains(pack))
        {
            list.Add(pack);
        }
    }

    internal static void UnregisterPack(Map map, Thing_QuantumStoragePack pack)
    {
        if (map == null || pack == null)
        {
            return;
        }

        if (SpawnedPacksByMap.TryGetValue(map, out List<Thing_QuantumStoragePack> list))
        {
            list.Remove(pack);
        }
    }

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
        public int PatchedStartIndex;
        public int PatchedCount;
        public Thing PreviousSearchItem;
    }

    public static void Prefix(Thing __0, Map map, Faction faction, ref SearchState __state)
    {
        __state.PreviousSearchItem = QuantumPackHaulSearchContext.SearchItem;
        QuantumPackHaulSearchContext.SearchItem = __0;
        QuantumPackHaulSearchContext.Depth++;

        if (FactionFieldRef == null
            || map == null
            || faction != Faction.OfPlayer
            || !SpawnedPacksByMap.TryGetValue(map, out List<Thing_QuantumStoragePack> packs)
            || packs.Count == 0)
        {
            return;
        }

        List<Thing_QuantumStoragePack> stack = PatchedPackStack ??= new List<Thing_QuantumStoragePack>(8);
        int startIndex = stack.Count;

        for (int i = 0; i < packs.Count; i++)
        {
            Thing_QuantumStoragePack pack = packs[i];
            if (pack != null && pack.Spawned && pack.Faction == null)
            {
                FactionFieldRef(pack) = faction;
                stack.Add(pack);
            }
        }

        __state.PatchedStartIndex = startIndex;
        __state.PatchedCount = stack.Count - startIndex;
    }

    public static void Finalizer(ref SearchState __state)
    {
        QuantumPackHaulSearchContext.Depth = Math.Max(0, QuantumPackHaulSearchContext.Depth - 1);
        QuantumPackHaulSearchContext.SearchItem = __state.PreviousSearchItem;

        int count = __state.PatchedCount;
        if (count <= 0 || FactionFieldRef == null)
        {
            return;
        }

        List<Thing_QuantumStoragePack> stack = PatchedPackStack;
        if (stack == null)
        {
            return;
        }

        int startIndex = __state.PatchedStartIndex;
        int endIndex = Math.Min(stack.Count, startIndex + count);
        for (int i = endIndex - 1; i >= startIndex; i--)
        {
            Thing_QuantumStoragePack pack = stack[i];
            if (pack != null)
            {
                FactionFieldRef(pack) = null;
            }
        }

        if (startIndex < stack.Count)
        {
            stack.RemoveRange(startIndex, Math.Min(count, stack.Count - startIndex));
        }

        __state.PatchedCount = 0;
    }
}
