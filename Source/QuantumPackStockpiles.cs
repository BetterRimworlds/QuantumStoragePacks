using RimWorld;
using UnityEngine;
using Verse;

namespace BetterRimworlds.QuantumStoragePacks;

[DefOf]
internal static class QuantumPackStockpileDefOf
{
    public static SpecialThingFilterDef BRW_AllowFullQuantumPacks = null;
    public static SpecialThingFilterDef BRW_AllowQuantumPacksWithRoom = null;

    static QuantumPackStockpileDefOf()
    {
        DefOfHelper.EnsureInitializedInCtor(typeof(QuantumPackStockpileDefOf));
    }
}

public abstract class QuantumPackCargoFilter : SpecialThingFilterWorker
{
    protected abstract bool MatchesFullPack { get; }

    public override bool CanEverMatch(ThingDef def)
    {
        return def == QuantumChargingDefOf.QuantumStoragePackItem;
    }

    public override bool Matches(Thing t)
    {
        return t is Thing_QuantumStoragePack pack && pack.PackComp.IsCargoFull == this.MatchesFullPack;
    }
}

public class QuantumPackFullCargoFilter : QuantumPackCargoFilter
{
    protected override bool MatchesFullPack => true;
}

public class QuantumPackCargoWithRoomFilter : QuantumPackCargoFilter
{
    protected override bool MatchesFullPack => false;
}

public abstract class Designator_QuantumPackStockpile : Designator_ZoneAddStockpile
{
    protected abstract bool FullPacks { get; }

    protected Designator_QuantumPackStockpile(string labelKey, string descriptionKey)
    {
        this.preset = StorageSettingsPreset.DefaultStockpile;
        this.defaultLabel = labelKey.Translate();
        this.defaultDesc = descriptionKey.Translate();
        this.icon = ContentFinder<Texture2D>.Get("UI/Designators/ZoneCreate_Stockpile");
        this.hotKey = null;
    }

    protected override string NewZoneLabel => this.defaultLabel;

    protected override Zone MakeNewZone()
    {
        var zone = new Zone_Stockpile(this.preset, this.Map.zoneManager);
        zone.label = this.Map.zoneManager.NewZoneName(this.NewZoneLabel);

        StorageSettings settings = zone.GetStoreSettings();
        settings.Priority = StoragePriority.Important;
        settings.filter.SetDisallowAll();
        settings.filter.SetAllow(QuantumChargingDefOf.QuantumStoragePackItem, true);
        settings.filter.SetAllow(QuantumPackStockpileDefOf.BRW_AllowFullQuantumPacks, this.FullPacks);
        settings.filter.SetAllow(QuantumPackStockpileDefOf.BRW_AllowQuantumPacksWithRoom, !this.FullPacks);
        return zone;
    }

    public override void SelectedUpdate()
    {
        base.SelectedUpdate();
        if (Find.Selector.SelectedZone is Zone_Stockpile selected && !this.MatchesPreset(selected))
        {
            Find.Selector.Deselect(selected);
        }
    }

    public override AcceptanceReport CanDesignateCell(IntVec3 c)
    {
        AcceptanceReport report = base.CanDesignateCell(c);
        if (report.Accepted && this.Map.zoneManager.ZoneAt(c) is Zone_Stockpile zone && !this.MatchesPreset(zone))
        {
            return false;
        }

        return report;
    }

    private bool MatchesPreset(Zone_Stockpile zone)
    {
        ThingFilter filter = zone.GetStoreSettings().filter;
        return filter.AllowedDefCount == 1
            && filter.Allows(QuantumChargingDefOf.QuantumStoragePackItem)
            && filter.Allows(QuantumPackStockpileDefOf.BRW_AllowFullQuantumPacks) == this.FullPacks
            && filter.Allows(QuantumPackStockpileDefOf.BRW_AllowQuantumPacksWithRoom) != this.FullPacks;
    }
}

public class Designator_FullQuantumPackStockpile : Designator_QuantumPackStockpile
{
    public Designator_FullQuantumPackStockpile()
        : base("BRW_QSP_FullPackStockpile", "BRW_QSP_FullPackStockpileDesc")
    {
    }

    protected override bool FullPacks => true;
}

public class Designator_QuantumPackStockpileWithRoom : Designator_QuantumPackStockpile
{
    public Designator_QuantumPackStockpileWithRoom()
        : base("BRW_QSP_PacksWithRoomStockpile", "BRW_QSP_PacksWithRoomStockpileDesc")
    {
    }

    protected override bool FullPacks => false;
}
