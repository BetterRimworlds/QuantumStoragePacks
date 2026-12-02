using RimWorld;
using Verse;
using Verse.AI;

namespace BetterRimworlds.QuantumStoragePacks;

[DefOf]
internal static class QuantumChargingDefOf
{
    public static ThingDef QuantumStorageChargingPad = null;
    public static ThingDef QuantumStoragePackItem = null;
    public static JobDef BRW_ChargeQuantumPack = null;

    static QuantumChargingDefOf()
    {
        DefOfHelper.EnsureInitializedInCtor(typeof(QuantumChargingDefOf));
    }
}

public class WorkGiver_ChargeQuantumPack : WorkGiver_Scanner
{
    public override ThingRequest PotentialWorkThingRequest =>
        ThingRequest.ForDef(QuantumChargingDefOf.QuantumStoragePackItem);

    public override PathEndMode PathEndMode => PathEndMode.ClosestTouch;

    public override bool HasJobOnThing(Pawn pawn, Thing t, bool forced = false)
    {
        return this.FindPad(pawn, t, forced) != null;
    }

    public override Job JobOnThing(Pawn pawn, Thing t, bool forced = false)
    {
        Building_QuantumChargingPad pad = this.FindPad(pawn, t, forced);
        if (pad == null)
        {
            return null;
        }

        Job job = JobMaker.MakeJob(QuantumChargingDefOf.BRW_ChargeQuantumPack, t, pad, pad.Position);
        job.count = 1;
        return job;
    }

    private Building_QuantumChargingPad FindPad(Pawn pawn, Thing thing, bool forced)
    {
        if (thing is not Thing_QuantumStoragePack pack
            || !pack.Spawned
            || pack.PackComp is not { ShouldAutoCharge: true, ChargingPad: null }
            || pack.IsForbidden(pawn)
            || pawn.carryTracker.MaxStackSpaceEver(pack.def) < 1
            || !HaulAIUtility.PawnCanAutomaticallyHaulFast(pawn, pack, forced))
        {
            return null;
        }

        return FindNearestAvailablePad(pawn, pack, pawn.NormalMaxDanger());
    }

    internal static Building_QuantumChargingPad FindNearestAvailablePad(
        Pawn pawn,
        Thing_QuantumStoragePack pack,
        Danger maxDanger)
    {
        if (pawn == null || pack == null || !pack.Spawned || pawn.Map == null)
        {
            return null;
        }

        Building_QuantumChargingPad nearest = null;
        float nearestDistance = float.MaxValue;
        foreach (Building building in pawn.Map.listerBuildings.AllBuildingsColonistOfDef(
                     QuantumChargingDefOf.QuantumStorageChargingPad))
        {
            if (building is not Building_QuantumChargingPad pad)
            {
                continue;
            }

            float distance = pack.Position.DistanceToSquared(pad.Position);
            if (distance < nearestDistance
                && JobDriver_ChargeQuantumPack.CanDeliverTo(pawn, pack, pad, pad.Position)
                && pawn.CanReserve(pad.Position)
                && pawn.CanReach(pad, PathEndMode.Touch, maxDanger))
            {
                nearest = pad;
                nearestDistance = distance;
            }
        }

        return nearest;
    }
}
