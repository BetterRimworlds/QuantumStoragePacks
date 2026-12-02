using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;

namespace BetterRimworlds.QuantumStoragePacks;

public class JobDriver_ChargeQuantumPack : JobDriver
{
    private Thing_QuantumStoragePack Pack => this.job.targetA.Thing as Thing_QuantumStoragePack;
    private Building_QuantumChargingPad Pad => this.job.targetB.Thing as Building_QuantumChargingPad;
    private IntVec3 PadCell => this.job.targetC.Cell;

    internal static bool CanDeliverTo(Pawn pawn, Thing pack, Building_QuantumChargingPad pad, IntVec3 cell)
    {
        return pad != null
            && pad.Spawned
            && pad.Map == pawn.Map
            && pad.Position == cell
            && pad.Faction == pawn.Faction
            && !pad.IsForbidden(pawn)
            && !cell.IsForbidden(pawn)
            && !pad.IsBurning()
            && pad.GetComp<CompQuantumChargingPad>().HasLivePower
            && GenPlace.HaulPlaceBlockerIn(pack, cell, pad.Map, checkBlueprintsAndFrames: true) == null;
    }

    public override bool TryMakePreToilReservations(bool errorOnFailed)
    {
        return this.pawn.Reserve(this.job.targetC, this.job, 1, -1, null, errorOnFailed)
            && this.pawn.Reserve(this.job.targetA, this.job, 1, -1, null, errorOnFailed);
    }

    protected override IEnumerable<Toil> MakeNewToils()
    {
        this.AddFailCondition(() =>
            this.Pack?.PackComp is not { NeedsCharge: true, ChargingPad: null }
            || !CanDeliverTo(this.pawn, this.Pack, this.Pad, this.PadCell));

        yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.ClosestTouch)
            .FailOnDespawnedNullOrForbidden(TargetIndex.A);
        yield return Toils_Haul.StartCarryThing(TargetIndex.A);
        yield return Toils_Goto.GotoThing(TargetIndex.B, PathEndMode.Touch);

        Toil drop = new Toil();
        drop.initAction = () =>
        {
            if (this.pawn.carryTracker.CarriedThing != this.Pack
                || !CanDeliverTo(this.pawn, this.Pack, this.Pad, this.PadCell)
                || !this.pawn.carryTracker.TryDropCarriedThing(this.PadCell, ThingPlaceMode.Direct, out _))
            {
                this.EndJobWith(JobCondition.Incompletable);
            }
        };
        drop.defaultCompleteMode = ToilCompleteMode.Instant;
        yield return drop;
    }
}
