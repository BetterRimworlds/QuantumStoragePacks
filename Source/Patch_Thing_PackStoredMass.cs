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

using System.Reflection;
using HarmonyLib;
using Verse;

namespace BetterRimworlds.QuantumStoragePacks;

/// <summary>
/// A stack merge changes mass without adding or removing a Thing.
/// NotifyAddedAndMergedWith is not virtual.
/// </summary>
[HarmonyPatch]
internal static class Patch_Thing_TryAbsorbStack_PackStoredMass
{
    public static MethodBase TargetMethod()
    {
        return AccessTools.Method(typeof(Thing), nameof(Thing.TryAbsorbStack));
    }

    public static void Postfix(Thing __instance, Thing __0)
    {
        Invalidate(__instance);
        Invalidate(__0);
    }

    internal static void Invalidate(Thing thing)
    {
        if (thing?.holdingOwner?.Owner is CompQuantumStoragePack pack)
        {
            pack.Notify_StoredMassChanged();
        }
    }
}

/// <summary>
/// A partial split lowers stack count and leaves the Thing in the pack.
/// A full split goes through Remove.
/// </summary>
[HarmonyPatch]
internal static class Patch_Thing_SplitOff_PackStoredMass
{
    public static MethodBase TargetMethod()
    {
        return AccessTools.Method(typeof(Thing), nameof(Thing.SplitOff));
    }

    public static void Postfix(Thing __instance)
    {
        Patch_Thing_TryAbsorbStack_PackStoredMass.Invalidate(__instance);
    }
}

/// <summary>
/// NotifyRemoved is not virtual on RimWorld 1.2–1.4. Remove is virtual on
/// every supported version and runs for a full stack leaving the pack.
/// </summary>
[HarmonyPatch]
internal static class Patch_ThingOwner_Remove_PackStoredMass
{
    public static MethodBase TargetMethod()
    {
        return AccessTools.Method(typeof(ThingOwner<Thing>), nameof(ThingOwner<Thing>.Remove), new[] { typeof(Thing) });
    }

    public static void Postfix(ThingOwner __instance, bool __result)
    {
        if (__result && __instance?.Owner is CompQuantumStoragePack pack)
        {
            pack.Notify_StoredMassChanged();
        }
    }
}
