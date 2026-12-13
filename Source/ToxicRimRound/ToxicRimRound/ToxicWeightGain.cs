using RimWorld;
using Verse;

namespace ToxicRimRound
{
    public class HediffCompProperties_ToxicWeightGain : HediffCompProperties
    {
        // RimRound_Weight severity added per day when toxic buildup is at 100%.
        public float severityPerDay = 0.02f;
        public int tickInterval = 250;
        // 0 = no limit.
        public float maxWeightSeverity = 0f;

        public HediffCompProperties_ToxicWeightGain()
        {
            compClass = typeof(HediffComp_ToxicWeightGain);
        }
    }

    public class HediffComp_ToxicWeightGain : HediffComp
    {
        private static HediffDef weightDef;
        private static bool weightDefSearched;

        public HediffCompProperties_ToxicWeightGain Props => (HediffCompProperties_ToxicWeightGain)props;

        private static HediffDef WeightDef
        {
            get
            {
                if (!weightDefSearched)
                {
                    weightDefSearched = true;
                    weightDef = DefDatabase<HediffDef>.GetNamedSilentFail("RimRound_Weight");
                }
                return weightDef;
            }
        }

        public override void CompPostTick(ref float severityAdjustment)
        {
            // Mod setting: when off (vanilla mode) toxins give no weight gain
            if (!ToxinMode.FatMode)
                return;

            Pawn pawn = Pawn;
            int interval = Props.tickInterval > 0 ? Props.tickInterval : 250;
            if (pawn == null || pawn.Dead || !pawn.IsHashIntervalTick(interval))
                return;

            HediffDef def = WeightDef;
            if (def == null)
                return;

            Hediff weight = pawn.health?.hediffSet?.GetFirstHediffOfDef(def);
            if (weight == null)
                return;

            if (Props.maxWeightSeverity > 0f && weight.Severity >= Props.maxWeightSeverity)
                return;

            float gain = Props.severityPerDay * parent.Severity * interval / 60000f;
            if (gain <= 0f)
                return;

            try
            {
                weight.Severity += gain;
            }
            catch (System.Exception e)
            {
                Log.ErrorOnce("[Toxic RimRound] Failed to add weight: " + e, 91827364);
            }
        }
    }
}
