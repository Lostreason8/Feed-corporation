using RimRound.Comps;
using RimWorld;
using Verse;

namespace ToxicRimRound
{
    // Настройки компонента (берутся из XML хедиффа)
    public class HediffCompProperties_BlueberryInflation : HediffCompProperties
    {
        public float totalKilos = 1500f;    // сколько всего набрать
        public float kilosPerStep = 40f;    // сколько кг за один шаг
        public int tickInterval = 1000;     // как часто шаг (в тиках)
        public string geneDefName = "FC_BlueberrySkin";

        public HediffCompProperties_BlueberryInflation()
        {
            compClass = typeof(HediffComp_BlueberryInflation);
        }
    }

    public class HediffComp_BlueberryInflation : HediffComp
    {
        float gained;
        bool geneGiven;

        HediffCompProperties_BlueberryInflation Props
        {
            get { return (HediffCompProperties_BlueberryInflation)props; }
        }

        public override void CompExposeData()
        {
            base.CompExposeData();
            Scribe_Values.Look(ref gained, "fcBlueberryGained", 0f);
            Scribe_Values.Look(ref geneGiven, "fcBlueberryGene", false);
        }

        public override void CompPostTick(ref float severityAdjustment)
        {
            base.CompPostTick(ref severityAdjustment);
            Pawn pawn = Pawn;
            if (pawn == null || pawn.Dead || !pawn.Spawned) return;

            // Фиолетовая кожа — сразу после первой ягоды
            if (!geneGiven)
            {
                geneGiven = true;
                GiveGene(pawn);
            }

            if (!pawn.IsHashIntervalTick(Props.tickInterval)) return;

            FullnessAndDietStats_ThingComp comp = pawn.GetComp<FullnessAndDietStats_ThingComp>();
            if (comp == null) { pawn.health.RemoveHediff(parent); return; }

            float step = System.Math.Min(Props.kilosPerStep, Props.totalKilos - gained);
            if (step > 0f)
            {
                // duration = 0 -> вес остаётся навсегда
                comp.activeWeightGainRequests.Enqueue(
                    new WeightGainRequest(step, Find.TickManager.TicksGame, 0, false, false));
                gained += step;
            }
            if (gained >= Props.totalKilos - 0.01f)
                pawn.health.RemoveHediff(parent);
        }

        void GiveGene(Pawn pawn)
        {
            if (pawn.genes == null) return;
            GeneDef def = DefDatabase<GeneDef>.GetNamedSilentFail(Props.geneDefName);
            if (def == null) { Log.Error("[Feed corporation] Gene not found " + Props.geneDefName); return; }
            if (pawn.genes.GetGene(def) == null)
            {
                pawn.genes.AddGene(def, true);
                pawn.Drawer.renderer.SetAllGraphicsDirty();
            }
        }
    }
}