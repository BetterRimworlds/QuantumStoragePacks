/*
 * This file is part of QuantumStoragePacks, a Better Rimworlds Project.
 *
 * Copyright © 2026 Theodore R. Smith
 * Author: Theodore R. Smith <hopeseekr@gmail.com>
 *
 * This file is licensed under the MIT License.
 */

using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Verse;

namespace BetterRimworlds.QuantumStoragePacks;

/// <summary>
/// Keeps ordinary items off charging pads while preserving the vanilla
/// placement rules for quantum storage packs and every other thing category.
/// </summary>
[HarmonyPatch]
internal static class Patch_GenPlace_QuantumChargingPad
{
    public static IEnumerable<MethodBase> TargetMethods()
    {
        foreach (MethodInfo method in AccessTools.GetDeclaredMethods(typeof(GenPlace)))
        {
            if (method.Name == nameof(GenPlace.TryPlaceThing)
                && method.ReturnType == typeof(bool)
                // The overload without the out result delegates to this one.
                // Patch only the common implementation to avoid wrapping
                // the placement validator twice.
                && Array.Exists(
                    method.GetParameters(),
                    parameter => parameter.ParameterType == typeof(Thing).MakeByRefType()))
            {
                yield return method;
            }
        }
    }

    public static bool Prefix(
        Thing thing,
        IntVec3 center,
        Map map,
        ref ThingPlaceMode mode,
        ref Predicate<IntVec3> __6)
    {
        // Direct placement on a pad is converted to a searched placement so
        // callers can use nearby floor instead of failing immediately.
        if (mode == ThingPlaceMode.Direct)
        {
            if (IsBlocked(thing, center, map))
            {
                mode = ThingPlaceMode.Near;
            }
            else
            {
                return true;
            }
        }

        if (thing?.def?.category != ThingCategory.Item
            || QuantumStoragePackUtility.IsQuantumStoragePackThing(thing)
            || map == null)
        {
            return true;
        }

        // The predicate is positional argument 6 in every supported
        // TryPlaceThing overload (after thing, center, map, mode, result,
        // and placedAction). Typed refs are required for Harmony on RimWorld
        // 1.2; its legacy argument array does not reliably write back.
        Predicate<IntVec3> originalValidator = __6;
        __6 = new Predicate<IntVec3>(cell => !IsBlocked(thing, cell, map)
            && (originalValidator == null || originalValidator(cell)));

        return true;
    }

    private static bool IsBlocked(Thing thing, IntVec3 cell, Map map)
    {
        return thing?.def?.category == ThingCategory.Item
            && !QuantumStoragePackUtility.IsQuantumStoragePackThing(thing)
            && map != null
            && cell.InBounds(map)
            && cell.GetFirstThing<Building_QuantumChargingPad>(map) != null;
    }
}

/// <summary>
/// Makes haul destination checks agree with GenPlace's pad exclusion, so a
/// hauler does not repeatedly select a pad that cannot accept ordinary items.
/// </summary>
[HarmonyPatch(typeof(GenPlace), nameof(GenPlace.HaulPlaceBlockerIn))]
internal static class Patch_GenPlace_HaulPlaceBlocker_QuantumChargingPad
{
    public static void Postfix(
        Thing haulThing,
        IntVec3 c,
        Map map,
        ref Thing __result)
    {
        if (__result == null
            && haulThing?.def?.category == ThingCategory.Item
            && !QuantumStoragePackUtility.IsQuantumStoragePackThing(haulThing)
            && map != null
            && c.InBounds(map))
        {
            __result = c.GetFirstThing<Building_QuantumChargingPad>(map);
        }
    }
}
