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

internal static class QuantumChargingPadPlacementUtility
{
    internal static bool HasChargingPad(IntVec3 c, Rot4 rot, Map map, Thing thing)
    {
        if (map == null || thing?.def == null || thing.def.category != ThingCategory.Item)
        {
            return false;
        }

        if (thing.def.Size == IntVec2.One)
        {
            return c.InBounds(map) && c.GetEdifice(map) is Building_QuantumChargingPad;
        }

        foreach (IntVec3 cell in GenAdj.OccupiedRect(c, rot, thing.def.Size))
        {
            if (cell.InBounds(map) && cell.GetEdifice(map) is Building_QuantumChargingPad)
            {
                return true;
            }
        }

        return false;
    }
}

/// <summary>
/// Treats cells occupied by a Building_QuantumChargingPad as unusable during
/// near/radius item placement so dropped or unloaded items do not land on pads,
/// while leaving direct charging delivery intact.
/// </summary>
[HarmonyPatch]
internal static class Patch_GenPlace_PlaceSpotQuality_QuantumChargingPad
{
    private static readonly Predicate<IntVec3> RejectCell = _ => false;

    public static MethodBase TargetMethod()
    {
        return AccessTools.Method(typeof(GenPlace), "PlaceSpotQualityAt");
    }

    public static bool Prefix(
        IntVec3 c,
        Rot4 rot,
        Map map,
        Thing thing,
        ref Predicate<IntVec3> extraValidator)
    {
        if (QuantumChargingPadPlacementUtility.HasChargingPad(c, rot, map, thing))
        {
            // Force PlaceSpotQualityAt to return Unusable without touching its private enum return type.
            extraValidator = RejectCell;
        }

        return true;
    }
}

/// <summary>
/// Converts direct placement of ordinary items onto a charging pad into a near
/// placement so callers use nearby floor instead of placing on the pad.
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
        ref ThingPlaceMode mode)
    {
        if (mode == ThingPlaceMode.Direct
            && !QuantumStoragePackUtility.IsQuantumStoragePackThing(thing)
            && QuantumChargingPadPlacementUtility.HasChargingPad(
                center,
                thing?.def?.defaultPlacingRot ?? Rot4.North,
                map,
                thing))
        {
            mode = ThingPlaceMode.Near;
        }

        return true;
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
            __result = c.GetEdifice(map) as Building_QuantumChargingPad;
        }
    }
}
