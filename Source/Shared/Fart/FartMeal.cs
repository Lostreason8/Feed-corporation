using RimWorld;
using Verse;
using Verse.Sound;

namespace ToxicRimRound
{
    // The effect of the gassy meal (hediff FC_FartMeal, 2 days): the pawn farts without stopping, the looped
    // fart sound and the stomach gurgling play all the time, and the pawn is in a bad mood (-4, see the thought below).
    public class HediffCompProperties_FartMeal : HediffCompProperties
    {
        // Ticks between two gas clouds
        public int cloudInterval = 120;
        // Pause between two fart sounds while the effect lasts (random between these, in ticks, 60 = 1 second)
        public int soundMinTicks = 90;
        public int soundMaxTicks = 200;
        public HediffCompProperties_FartMeal() { compClass = typeof(HediffComp_FartMeal); }
    }

    // Eating the gassy meal: adds 2 days (addTicks) to the effect; eating more meals adds more days.
    public class IngestionOutcomeDoer_FartMeal : IngestionOutcomeDoer
    {
        public int addTicks = 120000;

        protected override void DoIngestionOutcomeSpecial(Pawn pawn, Thing ingested, int ingestedCount)
        {
            if (pawn == null || pawn.health == null) return;
            HediffDef def = DefDatabase<HediffDef>.GetNamedSilentFail("FC_FartMeal");
            if (def == null) return;

            int total = addTicks * (ingestedCount < 1 ? 1 : ingestedCount);
            Hediff hediff = pawn.health.hediffSet.GetFirstHediffOfDef(def);
            if (hediff == null)
            {
                hediff = pawn.health.AddHediff(def);
                HediffComp_Disappears fresh = hediff?.TryGetComp<HediffComp_Disappears>();
                if (fresh != null) fresh.ticksToDisappear = total;
            }
            else
            {
                HediffComp_Disappears timer = hediff.TryGetComp<HediffComp_Disappears>();
                if (timer != null) timer.ticksToDisappear += total; // days add up
            }
        }
    }

    public class HediffComp_FartMeal : HediffComp
    {
        int nextSoundTick;
        Sustainer gurgle;
        string soundTier;

        HediffCompProperties_FartMeal Props => (HediffCompProperties_FartMeal)props;

        public override void CompPostTick(ref float severityAdjustment)
        {
            Pawn pawn = Pawn;
            if (pawn == null || !pawn.Spawned || pawn.Map == null || !FartUtility.Enabled)
            {
                EndSounds();
                return;
            }

            // Keep the "farting" hediff (penalties, blush) running all the time
            if (pawn.IsHashIntervalTick(60))
            {
                FartUtility.AddOrRefresh(pawn, "FC_Farting", 120);
                FartUtility.AddOrRefresh(pawn, "FC_Blush", FartUtility.BlushTicks);
            }

            // Gas cloud without the one-shot sound (the loop is playing)
            if (pawn.IsHashIntervalTick(Props.cloudInterval))
                FartUtility.DoFart(pawn, false);

            // Sounds (their own set for 1436 kg and more; restarted when the tier changes)
            string tier = FartUtility.SoundTier(pawn);
            if (tier != soundTier)
            {
                EndSounds();
                soundTier = tier;
            }
            // Random fart sound (one of 3 of the set) again and again
            if (Find.TickManager.TicksGame >= nextSoundTick)
            {
                SoundDef def = DefDatabase<SoundDef>.GetNamedSilentFail("FC_Fart_" + soundTier);
                if (def != null) def.PlayOneShot(SoundInfo.InMap(new TargetInfo(pawn.Position, pawn.Map)));
                nextSoundTick = Find.TickManager.TicksGame + Rand.RangeInclusive(Props.soundMinTicks, Props.soundMaxTicks);
            }
            if (gurgle == null || gurgle.Ended)
            {
                SoundDef def = DefDatabase<SoundDef>.GetNamedSilentFail("FC_StomachGurgle_" + soundTier);
                if (def != null) gurgle = def.TrySpawnSustainer(SoundInfo.InMap(pawn, MaintenanceType.PerTick));
            }
            gurgle?.Maintain();
        }

        void EndSounds()
        {
            if (gurgle != null && !gurgle.Ended) gurgle.End();
            gurgle = null;
        }

        public override void CompPostPostRemoved()
        {
            EndSounds();
        }
    }

    // -4 mood while the effect lasts
    public class ThoughtWorker_FartMeal : ThoughtWorker
    {
        protected override ThoughtState CurrentStateInternal(Pawn p)
        {
            HediffDef def = DefDatabase<HediffDef>.GetNamedSilentFail("FC_FartMeal");
            return def != null && p.health != null && p.health.hediffSet.HasHediff(def);
        }
    }
}
