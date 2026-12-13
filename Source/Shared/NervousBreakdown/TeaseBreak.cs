using System.Collections.Generic;
using RimRound.Utilities;
using RimWorld;
using Verse;
using Verse.AI;

namespace ToxicRimRound
{
    // Minor mental break "weight rage" (about 4 hours): the pawn walks around and mocks everybody who weighs 65 kg or more.
    // Only pawns that hate or dislike weight (Hate/Dislike) can get it, and only if there is somebody to tease.
    // Each job is the same two-teases job as the right-click order (FC_TeaseFatJob), so the effects are the same.
    public static class WeightRageUtility
    {
        const float MaxDistance = 60f;

        public static Pawn FindTarget(Pawn pawn)
        {
            if (pawn == null || pawn.Map == null) return null;

            List<Pawn> candidates = new List<Pawn>();
            foreach (Pawn other in pawn.Map.mapPawns.AllPawnsSpawned)
            {
                if (other == pawn || other.Dead) continue;
                if (other.RaceProps == null || !other.RaceProps.Humanlike) continue;
                if (other.Faction != Faction.OfPlayer && !other.IsPrisonerOfColony) continue;
                if (!pawn.Position.InHorDistOf(other.Position, MaxDistance)) continue;
                if (other.Weight() < WeightTeaseUtility.MinTeasedKg) continue;
                if (!pawn.CanReach(other, PathEndMode.Touch, Danger.Deadly)) continue;
                candidates.Add(other);
            }
            return candidates.Count == 0 ? null : candidates.RandomElement();
        }
    }

    public class MentalStateWorker_WeightRage : MentalStateWorker
    {
        public override bool StateCanOccur(Pawn pawn)
        {
            if (!base.StateCanOccur(pawn)) return false;
            if (pawn.RaceProps == null || !pawn.RaceProps.Humanlike) return false;
            if (pawn.DevelopmentalStage != DevelopmentalStage.Adult) return false;
            if (WeightTeaseUtility.GetKind(pawn) != WeightTeaseUtility.Kind.Hater) return false;
            return WeightRageUtility.FindTarget(pawn) != null;
        }
    }

    // Think node used while in the state: go and tease somebody (most of the time), otherwise wander
    public class JobGiver_WeightRageTease : ThinkNode_JobGiver
    {
        protected override Job TryGiveJob(Pawn pawn)
        {
            if (!Rand.Chance(0.7f)) return null;
            Pawn target = WeightRageUtility.FindTarget(pawn);
            if (target == null) return null;
            return JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed("FC_TeaseFatJob"), target);
        }
    }
}
