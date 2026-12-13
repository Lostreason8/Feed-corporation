using System.Collections.Generic;
using RimRound.Comps;
using RimRound.Utilities;
using RimWorld;
using Verse;

namespace ToxicRimRound
{
    // Gloating: +2..+6 mood while an enemy of the pawn, living in the colony, is fatter than the pawn by at least one level.
    //   Who gloats : pawns whose weight opinion is Hate, Dislike, Neutral-, Neutral or Neutral+
    //                (lovers of weight - Like/Love/Fanatical - never gloat).
    //   Enemy      : a pawn with the Rival relation, or an opinion of -20 or lower.
    //   Levels     : 0 = under 120 kg, 1 = 120 kg, 2 = 230 kg, 3 = 460 kg, 4 = 1500 kg.
    //   The pawn gloats only if the enemy's level is HIGHER than its own (and at least 1).
    //   Two pawns of the same level do not gloat at each other.
    //   The text (thought stage) depends on the level of the fattest such enemy. The mood depends on that level: +2 / +3 / +4 / +6 (see the XML, no stacking).
    public class ThoughtWorker_WeightGloat : ThoughtWorker
    {
        static readonly float[] LevelKg = { 120f, 230f, 460f, 1500f };
        const float EnemyOpinion = -20f;

        // "Rival" is looked up by name (it is not a field of PawnRelationDefOf in every game version)
        static PawnRelationDef rivalDef;
        static bool rivalLoaded;
        static PawnRelationDef RivalDef
        {
            get
            {
                if (!rivalLoaded)
                {
                    rivalDef = DefDatabase<PawnRelationDef>.GetNamedSilentFail("Rival");
                    rivalLoaded = true;
                }
                return rivalDef;
            }
        }

        public static int Level(float kg)
        {
            int level = 0;
            for (int i = 0; i < LevelKg.Length; i++)
            {
                if (kg >= LevelKg[i]) level = i + 1;
            }
            return level;
        }

        protected override ThoughtState CurrentStateInternal(Pawn p)
        {
            if (p == null || p.Map == null || p.relations == null) return false;
            if (p.RaceProps == null || !p.RaceProps.Humanlike) return false;
            if (p.DevelopmentalStage != DevelopmentalStage.Adult) return false;

            ThingComp_PawnAttitude comp = p.TryGetComp<ThingComp_PawnAttitude>();
            if (comp == null) return false;
            switch (comp.weightOpinion)
            {
                case WeightOpinion.Hate:
                case WeightOpinion.Dislike:
                case WeightOpinion.NeutralMinus:
                case WeightOpinion.Neutral:
                case WeightOpinion.NeutralPlus:
                    break;
                default:
                    return false;
            }

            int myLevel = Level(p.Weight());
            int best = 0;
            Check(p, p.Map.mapPawns.FreeColonistsSpawned, myLevel, ref best);
            Check(p, p.Map.mapPawns.SlavesOfColonySpawned, myLevel, ref best);

            if (best <= 0) return false;
            return ThoughtState.ActiveAtStage(best - 1); // 4 stages: levels 1..4
        }

        static void Check(Pawn p, IReadOnlyList<Pawn> pawns, int myLevel, ref int best)
        {
            foreach (Pawn other in pawns)
            {
                if (other == p || other.Dead) continue;
                if (other.DevelopmentalStage != DevelopmentalStage.Adult) continue;

                int level = Level(other.Weight());
                if (level <= myLevel || level <= best) continue;

                if (IsEnemy(p, other)) best = level;
            }
        }

        // Rival relation or an opinion of -20 or lower
        public static bool IsEnemy(Pawn p, Pawn other)
        {
            if (p == null || other == null || p.relations == null) return false;
            if (RivalDef != null && p.relations.DirectRelationExists(RivalDef, other)) return true;
            return p.relations.OpinionOf(other) <= EnemyOpinion;
        }
    }
}
