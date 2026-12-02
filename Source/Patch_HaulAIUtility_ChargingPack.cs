using System.Reflection;
using HarmonyLib;
using Verse;
using Verse.AI;

namespace BetterRimworlds.QuantumStoragePacks;

[HarmonyPatch]
internal static class Patch_HaulAIUtility_ChargingPack
{
    public static MethodBase TargetMethod()
    {
        return AccessTools.Method(typeof(HaulAIUtility), "PawnCanAutomaticallyHaulFast_NewTemp")
            ?? AccessTools.Method(typeof(HaulAIUtility), nameof(HaulAIUtility.PawnCanAutomaticallyHaulFast));
    }

    public static bool Prefix(Thing t, bool forced, ref bool __result)
    {
        // Ordinary storage hauling would otherwise pull the pack off the pad.
        if (!forced && t is Thing_QuantumStoragePack pack
            && pack.PackComp is { NeedsCharge: true, ChargingPad: not null })
        {
            __result = false;
            return false;
        }

        return true;
    }
}
