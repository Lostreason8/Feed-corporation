using RimRound.Utilities;
using RimWorld;
using Verse;

namespace ToxicRimRound
{
    // Mood from the share of slender (or plump) people in the colony. The people counted are the adult free
    // colonists and slaves of the colony on the map of the pawn that gets the thought.
    //   Slender ideoligion ("weight: hated" of the Slender form meme): slender = 60 kg or less
    //   Chubby ideoligion  ("weight: loved" of the Chubby form meme):  plump   = 65 kg or more
    // Thought stages (see FC_Precept_WeightColony.xml):
    //   0 = nobody (-24)   1 = under 50% but somebody (-14)   2 = 50% to 79% (-6)
    //   3 = 80% to 99% (+6)   4 = everybody (+12)
    public abstract class ThoughtWorker_Precept_WeightColonyBase : ThoughtWorker_Precept
    {
        // Does a person with this weight (kg) count?
        protected abstract bool Counts(float kg);

        protected override ThoughtState ShouldHaveThought(Pawn p)
        {
            if (p == null || p.Map == null || p.RaceProps == null || !p.RaceProps.Humanlike) return false;

            int total = 0, counted = 0;
            Count(p.Map.mapPawns.FreeColonistsSpawned, ref total, ref counted);
            Count(p.Map.mapPawns.SlavesOfColonySpawned, ref total, ref counted);
            if (total == 0) return false;

            int percent = counted * 100 / total;
            int stage;
            if (counted == 0) stage = 0;
            else if (counted == total) stage = 4;
            else if (percent >= 80) stage = 3;
            else if (percent >= 50) stage = 2;
            else stage = 1;
            return ThoughtState.ActiveAtStage(stage);
        }

        void Count(System.Collections.Generic.IReadOnlyList<Pawn> pawns, ref int total, ref int counted)
        {
            foreach (Pawn other in pawns)
            {
                if (other.Dead || other.DevelopmentalStage != DevelopmentalStage.Adult) continue;
                float kg = other.Weight(); // RimRound: kg including the base weight, 0 = no weight component
                if (kg <= 0f) continue;
                total++;
                if (Counts(kg)) counted++;
            }
        }
    }

    public class ThoughtWorker_Precept_SlenderColony : ThoughtWorker_Precept_WeightColonyBase
    {
        const float SlenderMaxKg = 60f;
        protected override bool Counts(float kg) => kg <= SlenderMaxKg;
    }

    public class ThoughtWorker_Precept_ChubbyColony : ThoughtWorker_Precept_WeightColonyBase
    {
        const float PlumpMinKg = 65f;
        protected override bool Counts(float kg) => kg >= PlumpMinKg;
    }
}
