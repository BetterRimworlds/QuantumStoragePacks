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
using System.Text;
using RimWorld;
using Verse;

namespace BetterRimworlds.QuantumStoragePacks;

public class Building_QuantumStoragePack : Building, IHaulDestination, IStoreSettingsParent
{
    public StorageSettings settings;

    private CompQuantumStoragePack packComp;

    public CompQuantumStoragePack PackComp => this.packComp ??= this.GetComp<CompQuantumStoragePack>();

    public bool StorageTabVisible => this.PackComp?.EffectiveStoredDef == null;

    public bool HaulDestinationEnabled
    {
        get
        {
            CompQuantumStoragePack comp = this.packComp ??= this.GetComp<CompQuantumStoragePack>();
            return comp != null && comp.CanAcceptAnyNewItems;
        }
    }

    public StorageSettings GetStoreSettings()
    {
        this.settings ??= new StorageSettings(this);
        return this.settings;
    }

    public StorageSettings GetParentStoreSettings()
    {
        return this.def.building.fixedStorageSettings;
    }

    public void Notify_SettingsChanged()
    {
        QuantumStoragePackUtility.EnforcePackStoragePriority(this.settings);
        if (this.Spawned && this.Map != null)
        {
            this.PackComp?.SyncStoredHaulables(force: true);
        }
    }

    public bool Accepts(Thing t)
    {
        CompQuantumStoragePack comp = this.packComp ??= this.GetComp<CompQuantumStoragePack>();
        return comp != null && comp.CanAccept(t);
    }

    public override void PostMake()
    {
        base.PostMake();
        this.settings = new StorageSettings(this);
        if (this.def.building.defaultStorageSettings != null)
        {
            this.settings.CopyFrom(this.def.building.defaultStorageSettings);
        }

        QuantumStoragePackUtility.EnforcePackStoragePriority(this.settings);
    }

    public override void SpawnSetup(Map map, bool respawningAfterLoad)
    {
        this.settings ??= new StorageSettings(this);
        QuantumStoragePackUtility.EnforcePackStoragePriority(this.settings);
        base.SpawnSetup(map, respawningAfterLoad);
        this.PackComp?.SyncStoredHaulables(force: true);
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Deep.Look(ref this.settings, "settings", this);
        if (Scribe.mode == LoadSaveMode.PostLoadInit && this.settings == null)
        {
            this.settings = new StorageSettings(this);
            if (this.def.building.defaultStorageSettings != null)
            {
                this.settings.CopyFrom(this.def.building.defaultStorageSettings);
            }
        }

        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            QuantumStoragePackUtility.EnforcePackStoragePriority(this.settings);
        }
    }

    public override void DeSpawn(DestroyMode mode = DestroyMode.Vanish)
    {
        base.DeSpawn(mode);
    }

    public override void Destroy(DestroyMode mode = DestroyMode.Vanish)
    {
        Map prevMap = this.Spawned ? this.Map : null;
        IntVec3 prevPos = this.Spawned ? this.Position : IntVec3.Invalid;
        IThingHolder prevHolder = this.ParentHolder;
        this.PackComp?.RecoverContentsBeforeDestroy(mode, prevMap, prevPos, prevHolder);
        base.Destroy(mode);
    }

    public override string GetInspectString()
    {
        if (this.ParentHolder is not MinifiedThing)
        {
            return base.GetInspectString();
        }

        StringBuilder sb = new StringBuilder();
        QuestUtility.AppendInspectStringsFromQuestParts(sb, this);

        string packInspect = this.PackComp?.GetMinifiedInspectString();
        if (!packInspect.NullOrEmpty())
        {
            if (sb.Length > 0)
            {
                sb.Append('\n');
            }
            sb.Append(packInspect);
        }

        List<ThingComp> allComps = this.AllComps;
        for (int i = 0; i < allComps.Count; i++)
        {
            ThingComp comp = allComps[i];
            if (comp is CompQuantumStoragePack || comp is CompPower)
            {
                continue;
            }

            string extra = comp.CompInspectStringExtra()?.TrimEndNewlines();
            if (extra.NullOrEmpty())
            {
                continue;
            }

            if (sb.Length > 0)
            {
                sb.Append('\n');
            }
            sb.Append(extra);
        }

        return sb.ToString();
    }

    public override IEnumerable<Gizmo> GetGizmos()
    {
        foreach (Gizmo gizmo in base.GetGizmos())
        {
            yield return gizmo;
        }

        foreach (Gizmo gizmo in StorageSettingsClipboard.CopyPasteGizmosFor(this.GetStoreSettings()))
        {
            yield return gizmo;
        }
    }
}
