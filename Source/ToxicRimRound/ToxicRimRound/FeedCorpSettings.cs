using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace ToxicRimRound
{
    // ---------- Settings data (saved to the settings file automatically) ----------
    public class FeedCorpSettings : ModSettings
    {
        // true  = toxins only fatten pawns and do NOT harm them (mod behaviour)
        // false = vanilla: toxins harm the body and give no weight gain
        public bool toxinsFatten = true;

        // true = bullets of mechanoids and mechanoid turrets are fattening bullets (no damage, add weight)
        public bool mechFatteningBullets = true;

        // true = the mechanoid mortar fires RimRound's fat gas shells; false = vanilla shells
        public bool mechMortarFatGas = true;

        // true = siege raiders receive and use RimRound fat gas shells; false = vanilla shells
        public bool siegeFatGasShells = true;

        // true  = weight from fattening weapons / fat gas is temporary (RimRound default)
        // false = that weight stays permanently
        public bool temporaryWeight = true;

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref toxinsFatten, "toxinsFatten", true);
            Scribe_Values.Look(ref mechFatteningBullets, "mechFatteningBullets", true);
            Scribe_Values.Look(ref mechMortarFatGas, "mechMortarFatGas", true);
            Scribe_Values.Look(ref siegeFatGasShells, "siegeFatGasShells", true);
            Scribe_Values.Look(ref temporaryWeight, "temporaryWeight", true);
        }
    }

    // ---------- Settings window: Options -> Mod settings -> Feed corporation ----------
    public class FeedCorpMod : Mod
    {
        public static FeedCorpSettings Settings;

        public FeedCorpMod(ModContentPack content) : base(content)
        {
            Settings = GetSettings<FeedCorpSettings>();
        }

        public override string SettingsCategory()
        {
            return "Feed corporation";
        }

        public override void DoSettingsWindowContents(Rect inRect)
        {
            Listing_Standard list = new Listing_Standard();
            list.Begin(inRect);

            list.CheckboxLabeled(
                "Toxins make pawns fat",
                ref Settings.toxinsFatten,
                "ON: toxic buildup makes pawns gain weight and does not harm them.\n" +
                "OFF: vanilla behaviour - toxic buildup damages the body and gives no weight gain.");

            list.Gap(6f);
            Text.Font = GameFont.Tiny;
            list.Label(Settings.toxinsFatten
                ? "Now: toxins only fatten pawns."
                : "Now: vanilla toxins (harmful, no weight gain).");
            Text.Font = GameFont.Small;

            list.GapLine();
            list.CheckboxLabeled(
                "Mechanoid fattening bullets",
                ref Settings.mechFatteningBullets,
                "ON: bullets fired by mechanoids and mechanoid turrets deal no damage and make the hit pawn gain weight.\n" +
                "Flamethrowers, lasers, explosives and other special weapons are not affected.\n" +
                "OFF: vanilla bullets.");

            list.GapLine();
            list.CheckboxLabeled(
                "Mechanoid mortar fires fat gas shells",
                ref Settings.mechMortarFatGas,
                "ON: the mortar of the mechanoids fires RimRound fat gas shells.\n" +
                "OFF: vanilla shells.");

            list.GapLine();
            list.CheckboxLabeled(
                "Siege raiders use fat gas shells",
                ref Settings.siegeFatGasShells,
                "ON: raiders that besiege your base with mortars receive and fire RimRound fat gas shells.\n" +
                "OFF: vanilla shells.");

            list.GapLine();

            list.CheckboxLabeled(
                "Temporary weight from fattening weapons",
                ref Settings.temporaryWeight,
                "ON: weight from mech shots, mech turrets, fattening guns and fat gas wears off after a while.\n" +
                "OFF: this weight stays permanently.");

            // Add new settings here: one more CheckboxLabeled or Slider.
            list.End();
        }

        // Called when the settings window is closed: apply immediately, no restart needed
        public override void WriteSettings()
        {
            base.WriteSettings();
            ToxinMode.Apply(Settings.toxinsFatten, true);
        }
    }

    // ---------- Toxin mode switch: harmless <-> vanilla ----------
    [StaticConstructorOnStartup]
    public static class ToxinMode
    {
        class StageBackup
        {
            public string label;
            public List<PawnCapacityModifier> capMods;
            public float painOffset;
            public float vomitMtbDays;
            public List<StatModifier> statOffsets;
            public bool lifeThreatening;
        }

        static HediffDef def;
        static string vanillaDescription;
        static float vanillaLethalSeverity;
        static List<StageBackup> vanilla = new List<StageBackup>();

        // Texts shown while the "toxins make pawns fat" mode is ON
        const string FatDescription =
            "Toxins accumulated in anticipation. They don't harm health, but they cause the body to rapidly gain weight. " +
            "The greater the accumulation, the faster the weight gain.";

        static readonly string[] FatLabels =
        {
            "easy weight gain",
            "noticeable weight gain",
            "fast weight gain",
            "strong weight gain",
            "rapid weight gain"
        };

        static ToxinMode()
        {
            try
            {
                def = DefDatabase<HediffDef>.GetNamedSilentFail("ToxicBuildup");
                if (def == null || def.stages == null)
                    return;

                // Remember the vanilla values ONCE, before any change
                vanillaDescription = def.description;
                vanillaLethalSeverity = def.lethalSeverity;
                foreach (HediffStage s in def.stages)
                {
                    vanilla.Add(new StageBackup
                    {
                        label = s.label,
                        capMods = s.capMods,
                        painOffset = s.painOffset,
                        vomitMtbDays = s.vomitMtbDays,
                        statOffsets = s.statOffsets,
                        lifeThreatening = s.lifeThreatening
                    });
                }

                // Self-check: if no stage has any harmful data, the vanilla values were already removed
                // by XML patches (ToxicBuildup_NoHarm.xml / ToxicBuildup_Text.xml) - those must be deleted.
                bool anyHarm = vanillaLethalSeverity > 0f;
                foreach (StageBackup b in vanilla)
                {
                    if ((b.capMods != null && b.capMods.Count > 0) || b.painOffset != 0f
                        || b.vomitMtbDays > 0f || (b.statOffsets != null && b.statOffsets.Count > 0))
                        anyHarm = true;
                }
                if (!anyHarm)
                    Log.Warning("[Feed corporation] ToxicBuildup has no vanilla harm data. " +
                        "Delete the patches ToxicBuildup_NoHarm.xml and ToxicBuildup_Text.xml from the mod's Patches folder, " +
                        "otherwise the 'toxins make pawns fat' setting cannot restore vanilla toxins.");

                EnsureWeightGainComp();

                Apply(FeedCorpMod.Settings != null ? FeedCorpMod.Settings.toxinsFatten : true, false);
            }
            catch (Exception e)
            {
                Log.Error("[Feed corporation] Toxin settings init failed: " + e);
            }
        }

        // The weight gain component is normally added by Patches/ToxicBuildup_WeightGain.xml.
        // If that patch is missing or broken, add the component here so weight gain still works.
        static void EnsureWeightGainComp()
        {
            if (def.comps == null)
                def.comps = new List<HediffCompProperties>();

            foreach (HediffCompProperties c in def.comps)
            {
                if (c is HediffCompProperties_ToxicWeightGain)
                {
                    Log.Message("[Feed corporation] Toxic weight gain component found in XML.");
                    return;
                }
            }

            HediffCompProperties_ToxicWeightGain added = new HediffCompProperties_ToxicWeightGain();
            added.severityPerDay = 0.02f;   // RimRound_Weight severity per day at 100% buildup
            added.tickInterval = 250;
            added.maxWeightSeverity = 0f;   // 0 = no limit
            def.comps.Add(added);
            Log.Message("[Feed corporation] Toxic weight gain component was missing in XML - added by code.");
        }

        // true = harmless toxins that fatten; false = vanilla toxins
        public static void Apply(bool fat, bool refreshPawns)
        {
            if (def == null || def.stages == null || vanilla.Count != def.stages.Count)
                return;

            try
            {
                for (int i = 0; i < def.stages.Count; i++)
                {
                    HediffStage s = def.stages[i];
                    StageBackup v = vanilla[i];
                    if (fat)
                    {
                        s.capMods = new List<PawnCapacityModifier>();
                        s.painOffset = 0f;
                        s.vomitMtbDays = -1f;
                        s.statOffsets = null;
                        s.lifeThreatening = false;
                        if (i < FatLabels.Length)
                            s.label = FatLabels[i];
                    }
                    else
                    {
                        s.capMods = v.capMods;
                        s.painOffset = v.painOffset;
                        s.vomitMtbDays = v.vomitMtbDays;
                        s.statOffsets = v.statOffsets;
                        s.lifeThreatening = v.lifeThreatening;
                        s.label = v.label;
                    }
                }

                def.lethalSeverity = fat ? -1f : vanillaLethalSeverity;
                def.description = fat ? FatDescription : vanillaDescription;

                Report(fat);

                if (refreshPawns)
                    RefreshPawns();
            }
            catch (Exception e)
            {
                Log.Error("[Feed corporation] Toxin settings apply failed: " + e);
            }
        }

        // Debug report in the log: what the game currently has in ToxicBuildup
        static void Report(bool fat)
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            sb.AppendLine("[Feed corporation] ToxicBuildup report. Fat mode = " + fat);
            sb.AppendLine("  description: " + (def.description ?? "null"));
            sb.AppendLine("  lethalSeverity: " + def.lethalSeverity);
            for (int i = 0; i < def.stages.Count; i++)
            {
                HediffStage s = def.stages[i];
                sb.AppendLine("  stage " + i + ": label='" + s.label + "' minSeverity=" + s.minSeverity
                    + " capMods=" + (s.capMods == null ? 0 : s.capMods.Count)
                    + " pain=" + s.painOffset + " vomit=" + s.vomitMtbDays
                    + " statOffsets=" + (s.statOffsets == null ? 0 : s.statOffsets.Count)
                    + " lifeThreatening=" + s.lifeThreatening);
            }
            sb.AppendLine("  VANILLA BACKUP (taken at startup):");
            sb.AppendLine("  description: " + (vanillaDescription ?? "null") + "; lethalSeverity: " + vanillaLethalSeverity);
            for (int i = 0; i < vanilla.Count; i++)
            {
                StageBackup b = vanilla[i];
                sb.AppendLine("  backup " + i + ": label='" + b.label
                    + "' capMods=" + (b.capMods == null ? 0 : b.capMods.Count)
                    + " pain=" + b.painOffset + " vomit=" + b.vomitMtbDays
                    + " statOffsets=" + (b.statOffsets == null ? 0 : b.statOffsets.Count)
                    + " lifeThreatening=" + b.lifeThreatening);
            }
            Log.Message(sb.ToString());
        }

        // Pawns with toxic buildup recalculate their stats right away
        static void RefreshPawns()
        {
            if (Current.ProgramState != ProgramState.Playing || Find.Maps == null)
                return;
            foreach (Map map in Find.Maps)
            {
                foreach (Pawn p in map.mapPawns.AllPawns)
                {
                    try
                    {
                        if (p.health == null || p.health.hediffSet == null)
                            continue;
                        if (p.health.hediffSet.GetFirstHediffOfDef(def) == null)
                            continue;
                        p.health.hediffSet.DirtyCache();
                        p.health.capacities.Notify_CapacityLevelsDirty();
                    }
                    catch { }
                }
            }
        }

        public static bool FatMode
        {
            get { return FeedCorpMod.Settings == null || FeedCorpMod.Settings.toxinsFatten; }
        }
    }
}
