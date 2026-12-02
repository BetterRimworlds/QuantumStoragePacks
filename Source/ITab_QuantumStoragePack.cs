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

public class ITab_QuantumStoragePack : ITab_ContentsBase
{
    public override bool IsVisible
    {
        get
        {
            Thing thing = base.SelThing;
            if (thing is MinifiedThing minified)
            {
                thing = minified.InnerThing;
            }

            return QuantumStoragePackUtility.GetPackComp(thing) != null;
        }
    }

    public override IList<Thing> container
    {
        get
        {
            Thing thing = base.SelThing;
            if (thing is MinifiedThing minified)
            {
                thing = minified.InnerThing;
            }

            CompQuantumStoragePack packComp = QuantumStoragePackUtility.GetPackComp(thing);
            if (packComp?.GetDirectlyHeldThings() != null)
            {
                return packComp.GetDirectlyHeldThings();
            }

            return new List<Thing>();
        }
    }

    public ITab_QuantumStoragePack()
    {
        this.labelKey = "TabCasketContents";
        this.containedItemsKey = "ContainedItems";
        this.canRemoveThings = false;
    }
}
