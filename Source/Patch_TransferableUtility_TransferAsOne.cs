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

[HarmonyPatch]
internal static class Patch_TransferableUtility_TransferAsOne
{
    public static MethodBase TargetMethod()
    {
        return AccessTools.Method(
            typeof(TransferableUtility),
            nameof(TransferableUtility.TransferAsOne),
            new[] { typeof(Thing), typeof(Thing), typeof(TransferAsOneMode) }
        );
    }

    public static void Postfix(Thing a, Thing b, ref bool __result)
    {
        if (!__result || a == null || b == null)
        {
            return;
        }

        Thing innerA = a.GetInnerIfMinified();
        Thing innerB = b.GetInnerIfMinified();

        Building_QuantumStoragePack packA = innerA as Building_QuantumStoragePack;
        Building_QuantumStoragePack packB = innerB as Building_QuantumStoragePack;
        if (packA == null && packB == null)
        {
            return;
        }

        if (packA == null || packB == null)
        {
            __result = false;
            return;
        }

        CompQuantumStoragePack compA = packA.PackComp;
        CompQuantumStoragePack compB = packB.PackComp;
        if (compA != null
            && compB != null
            && (compA.EffectiveStoredDef != compB.EffectiveStoredDef
                || compA.StoredUnitCount != compB.StoredUnitCount))
        {
            __result = false;
        }
    }
}
