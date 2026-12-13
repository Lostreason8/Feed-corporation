using System.Collections.Generic;
using RimRound.Utilities;
using RimWorld;
using Verse;

namespace ToxicRimRound
{
    // Feederism precept: the mood effect is the SUM of points of all adult colonists and slaves of the opposite
    // sex on the map (see the ThoughtDefs):
    //   a person of 70 kg or more   -> +1
    //   160 kg or more              -> +2
    //   240 kg or more              -> +3
    //   1500 kg or more             -> +6
    // If nobody has 70 kg or more, the effect is -5 (stage 0). Thought stage N gives +N (up to MaxStage).
    //   ThoughtWorker_Precept_Feederism      : women admire well-fed men
    //   ThoughtWorker_Precept_FeederismMen   : men admire well-fed women
    //   ThoughtWorker_Precept_FeederismSlaves: everyone admires well-fed slaves (any sex)
    public abstract class ThoughtWorker_Precept_FeederismBase : ThoughtWorker_Precept
    {
        const float PlumpKg = 70f;
        const float FatKg = 160f;
        const float HugeKg = 240f;
        const float WhaleKg = 1500f;
        const int MaxStage = 60; // must match the number of stages in the ThoughtDef (stage 0 + 60)

        // Who gets the thought, and whose weight counts
        protected abstract bool IsOwner(Pawn p);
        protected abstract bool IsAdmired(Pawn other);

        protected override ThoughtState ShouldHaveThought(Pawn p)
        {
            if (p == null || p.Map == null || !IsOwner(p)) return false;
            if (p.RaceProps == null || !p.RaceProps.Humanlike) return false;

            // Free colonists and slaves of the colony (prisoners and guests do not count)
            int total = Points(p, p.Map.mapPawns.FreeColonistsSpawned) + Points(p, p.Map.mapPawns.SlavesOfColonySpawned);

            int stage = total > MaxStage ? MaxStage : total; // 0 = nobody well-fed (-5)
            return ThoughtState.ActiveAtStage(stage);
        }

        int Points(Pawn self, IReadOnlyList<Pawn> pawns)
        {
            int total = 0;
            foreach (Pawn other in pawns)
            {
                if (other == self || other.Dead || !IsAdmired(other)) continue;
                if (other.DevelopmentalStage != DevelopmentalStage.Adult) continue;

                float kg = other.Weight(); // RimRound: weight in kg including the base weight (0 if no weight hediff)
                if (kg >= WhaleKg) total += 6;
                else if (kg >= HugeKg) total += 3;
                else if (kg >= FatKg) total += 2;
                else if (kg >= PlumpKg) total += 1;
            }
            return total;
        }
    }

    public class ThoughtWorker_Precept_Feederism : ThoughtWorker_Precept_FeederismBase
    {
        protected override bool IsOwner(Pawn p) => p.gender == Gender.Female;
        protected override bool IsAdmired(Pawn other) => other.gender == Gender.Male;
    }

    public class ThoughtWorker_Precept_FeederismMen : ThoughtWorker_Precept_FeederismBase
    {
        protected override bool IsOwner(Pawn p) => p.gender == Gender.Male;
        protected override bool IsAdmired(Pawn other) => other.gender == Gender.Female;
    }

    // Everyone (any sex) admires well-fed slaves of the colony (any sex).
    // Slaves themselves do not get the mood: they are the ones being admired and fed, not the admirers.
    public class ThoughtWorker_Precept_FeederismSlaves : ThoughtWorker_Precept_FeederismBase
    {
        protected override bool IsOwner(Pawn p) => !p.IsSlave;
        protected override bool IsAdmired(Pawn other) => other.IsSlaveOfColony;
    }
}
