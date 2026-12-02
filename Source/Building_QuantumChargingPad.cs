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

using System.Text;
using RimWorld;
using Verse;
using Verse.AI;

namespace BetterRimworlds.QuantumStoragePacks;

public class CompProperties_QuantumChargingPad : CompProperties
{
    public CompProperties_QuantumChargingPad()
    {
        this.compClass = typeof(CompQuantumChargingPad);
    }
}

public class CompQuantumChargingPad : ThingComp
{
    private CompPowerTrader powerComp;

    public CompPowerTrader PowerComp => this.powerComp ??= this.parent.GetComp<CompPowerTrader>();

    private static bool IsElectricityDisabled(Map map)
    {
        if (map?.gameConditionManager == null)
        {
            return false;
        }

#if RIMWORLD12 || RIMWORLD13 || RIMWORLD14
        return map.gameConditionManager.ElectricityDisabled;
#else
        return map.gameConditionManager.ElectricityDisabled(map);
#endif
    }

    public bool HasLivePower =>
        this.parent != null
        && this.parent.Spawned
        && this.PowerComp != null
        && this.PowerComp.PowerOn
        && this.PowerComp.PowerNet != null
        && this.PowerComp.PowerNet.HasActivePowerSource
        && !IsElectricityDisabled(this.parent.Map);

    public Thing_QuantumStoragePack PackOnPad
    {
        get
        {
            if (!this.parent.Spawned || this.parent.Map == null)
            {
                return null;
            }

            return this.parent.Position.GetFirstThing<Thing_QuantumStoragePack>(this.parent.Map);
        }
    }

    public override void PostSpawnSetup(bool respawningAfterLoad)
    {
        base.PostSpawnSetup(respawningAfterLoad);
        this.SyncPowerDraw(this.PackOnPad?.PackComp);
    }

    public void SyncPowerDraw(CompQuantumStoragePack pack)
    {
        CompPowerTrader power = this.PowerComp;
        if (power == null)
        {
            return;
        }

        bool needsCharge = pack != null && pack.NeedsCharge;
        power.PowerOutput = needsCharge ? -pack.Props.chargeWatts : 0f;
    }

    public override void CompTickRare()
    {
        base.CompTickRare();

        Thing_QuantumStoragePack pack = this.PackOnPad;
        if (pack?.PackComp == null)
        {
            this.SyncPowerDraw(null);
            return;
        }

        if (this.HasLivePower)
        {
            pack.PackComp.ReceiveGridChargeFromPad(GenTicks.TickRareInterval);
            this.SyncPowerDraw(pack.PackComp);
        }
        else
        {
            pack.PackComp.Notify_ElapsedTime();
        }

        if (pack.PackComp.IsCharged)
        {
            this.DropChargedPack(pack);
        }
    }

    private void DropChargedPack(Thing_QuantumStoragePack pack)
    {
        Map map = this.parent.Map;
        IntVec3 padCell = this.parent.Position;
        foreach (IntVec3 cell in GenRadial.RadialCellsAround(padCell, 12f, useCenter: false))
        {
            if (!cell.InBounds(map)
                || !cell.Standable(map)
                || cell.Fogged(map)
                || cell.GetEdifice(map) != null
                || GenPlace.HaulPlaceBlockerIn(pack, cell, map, checkBlueprintsAndFrames: true) != null
                || !map.reachability.CanReach(padCell, cell, PathEndMode.OnCell, TraverseMode.PassDoors, Danger.Deadly))
            {
                continue;
            }

            // Keep the same spawned pack and its cargo, settings and reservations.
            pack.Position = cell;
            map.listerHaulables.RecalcAllInCell(cell);
            pack.PackComp.Notify_ElapsedTime();
            return;
        }
    }
}

public class Building_QuantumChargingPad : Building
{
    public override void DeSpawn(DestroyMode mode = DestroyMode.Vanish)
    {
        Thing_QuantumStoragePack pack = this.GetComp<CompQuantumChargingPad>()?.PackOnPad;
        base.DeSpawn(mode);
        pack?.PackComp?.Notify_ElapsedTime();
    }

    public override string GetInspectString()
    {
        StringBuilder sb = new StringBuilder(base.GetInspectString());
        CompQuantumChargingPad padComp = this.GetComp<CompQuantumChargingPad>();
        Thing_QuantumStoragePack pack = padComp?.PackOnPad;

        if (pack == null)
        {
            if (sb.Length > 0)
            {
                sb.Append('\n');
            }
            sb.Append("BRW_QSP_PadEmpty".Translate());
            return sb.ToString();
        }

        CompQuantumStoragePack packComp = pack.PackComp;
        if (packComp == null)
        {
            return sb.ToString();
        }

        packComp.GetProjectedCharge(out float projectedCharge, out bool projectedCharged);

        string statusKey;
        if (projectedCharged)
        {
            statusKey = "BRW_QSP_PadFull";
        }
        else if (padComp.HasLivePower)
        {
            statusKey = "BRW_QSP_PadCharging";
        }
        else
        {
            statusKey = "BRW_QSP_PadUnpowered";
        }

        if (sb.Length > 0)
        {
            sb.Append('\n');
        }
        sb.Append("BRW_QSP_PadPackCharge".Translate(
            projectedCharge.ToString("F0"),
            packComp.ChargeCapacity.ToString("F0"),
            statusKey.Translate()
        ));

        return sb.ToString();
    }
}
