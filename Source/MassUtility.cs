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

namespace BetterRimworlds.QuantumStoragePacks;

public static class MassUtility
{
    public static float FindThingMass(Thing thing)
    {
        if (thing == null)
        {
            return 0f;
        }

        return thing.GetStatValue(StatDefOf.Mass) * thing.stackCount;
    }

    public static float CalculateTotalMass(IEnumerable<Thing> things)
    {
        float totalMass = 0f;
        if (things == null)
        {
            return 0f;
        }

        foreach (Thing thing in things)
        {
            totalMass += FindThingMass(thing);
        }

        return totalMass;
    }
}
