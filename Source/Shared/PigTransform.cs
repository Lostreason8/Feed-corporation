using System;
using System.Collections.Generic;
using RimRound.Comps;
using RimWorld;
using Verse;

namespace ToxicRimRound
{
    // Settings of the component (taken from the hediff XML)
    public class HediffCompProperties_PigTransform : HediffCompProperties
    {
        public float totalKilos = 200f;   // total weight to gain
        public float kilosPerStep = 4f;   // kilos per step
        public int tickInterval = 600;    // ticks between steps
        // Each entry: one or more names split by '|' (defName or label); the first match is used
        public List<string> genes = new List<string>();

        public HediffCompProperties_PigTransform()
        {
            compClass = typeof(HediffComp_PigTransform);
        }
    }

    public class HediffComp_PigTransform : HediffComp
    {
        float gained;
        bool genesGiven;

        HediffCompProperties_PigTransform Props
        {
            get { return (HediffCompProperties_PigTransform)props; }
        }

        public override void CompExposeData()
        {
            base.CompExposeData();
            Scribe_Values.Look(ref gained, "fcPigGained", 0f);
            Scribe_Values.Look(ref genesGiven, "fcPigGenes", false);
        }

        public override void CompPostTick(ref float severityAdjustment)
        {
            base.CompPostTick(ref severityAdjustment);
            Pawn pawn = Pawn;
            if (pawn == null || pawn.Dead || !pawn.Spawned) return;

            if (!genesGiven)
            {
                genesGiven = true;
                GiveGenes(pawn);
            }

            if (!pawn.IsHashIntervalTick(Props.tickInterval)) return;

            FullnessAndDietStats_ThingComp comp = pawn.GetComp<FullnessAndDietStats_ThingComp>();
            if (comp == null) { pawn.health.RemoveHediff(parent); return; }

            float step = Math.Min(Props.kilosPerStep, Props.totalKilos - gained);
            if (step > 0f)
            {
                // duration = 0 -> weight stays forever
                comp.activeWeightGainRequests.Enqueue(
                    new WeightGainRequest(step, Find.TickManager.TicksGame, 0, false, false));
                gained += step;
            }
            if (gained >= Props.totalKilos - 0.01f)
                pawn.health.RemoveHediff(parent);
        }

        static string Norm(string s)
        {
            if (s == null) return "";
            return s.Replace(" ", "").Replace("_", "").Replace("-", "").ToLowerInvariant();
        }

        static GeneDef FindGene(string entry)
        {
            foreach (string raw in entry.Split('|'))
            {
                string key = Norm(raw.Trim());
                if (key.Length == 0) continue;
                GeneDef exact = DefDatabase<GeneDef>.GetNamedSilentFail(raw.Trim());
                if (exact != null) return exact;
                foreach (GeneDef g in DefDatabase<GeneDef>.AllDefsListForReading)
                    if (Norm(g.defName) == key || Norm(g.label) == key) return g;
            }
            return null;
        }

        void GiveGenes(Pawn pawn)
        {
            if (pawn.genes == null) return;
            bool changed = false;
            foreach (string entry in Props.genes)
            {
                GeneDef def = FindGene(entry);
                if (def == null)
                {
                    Log.Warning("[Feed corporation] Pig pill: gene not found: " + entry);
                    continue;
                }
                if (pawn.genes.GetGene(def) == null)
                {
                    pawn.genes.AddGene(def, true);
                    changed = true;
                }
            }
            if (changed) pawn.Drawer.renderer.SetAllGraphicsDirty();
        }
    }
}
