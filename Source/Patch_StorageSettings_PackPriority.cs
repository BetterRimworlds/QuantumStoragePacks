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
using RimWorld;
using Verse;

namespace BetterRimworlds.QuantumStoragePacks;

/// <summary>
/// Keeps pack storage above Critical, and keeps that unnamed priority from
/// sticking to a normal stockpile when settings are copied off a pack.
/// </summary>
[HarmonyPatch]
internal static class Patch_StorageSettings_PackPriority
{
    public static MethodBase TargetMethod()
    {
        return AccessTools.PropertySetter(typeof(StorageSettings), nameof(StorageSettings.Priority));
    }

    public static void Postfix(StorageSettings __instance)
    {
        if (__instance == null)
        {
            return;
        }

        StoragePriority priority = __instance.Priority;
        bool pack = __instance.owner is Thing thing && QuantumStoragePackUtility.IsQuantumStoragePackThing(thing);
        if (pack)
        {
            if (priority != QuantumStoragePackUtility.PackStoragePriority)
            {
                __instance.Priority = QuantumStoragePackUtility.PackStoragePriority;
            }

            return;
        }

        if (priority == QuantumStoragePackUtility.PackStoragePriority)
        {
            __instance.Priority = StoragePriority.Critical;
        }
    }
}
