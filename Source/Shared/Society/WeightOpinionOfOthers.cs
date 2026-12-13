using RimRound.Comps;
using RimRound.Utilities;
using RimWorld;
using Verse;

namespace ToxicRimRound
{
    // What a pawn thinks about OTHER pawns because of their weight (shows up in the opinion of that pawn).
    //   Hate / Dislike : the fatter the other pawn, the worse the opinion (10 stages, see kg table below).
    //   Like / Love / Fanatical (Extreme counts as Fanatical): the fatter the other pawn, the better the opinion.
    //   Neutral and nothing else: no effect.
    // A Hate/Dislike pawn judges only people on a higher weight level than its own (10 levels, see StageKg):
    // a pawn that is itself fat does not dislike people who are lighter or on the same level.
    // Exception: a Hate/Dislike pawn does NOT dislike someone its feederism precept admires:
    //   FC_Feederism_Admired        : women admire men
    //   FC_Feederism_AdmiredMen     : men admire women
    //   FC_Feederism_AdmiredSlaves  : everyone admires slaves of the colony
    // The numbers of the opinion are in Defs/FC_Social_WeightOpinion.xml (10 stages per ThoughtDef).
    public abstract class ThoughtWorker_WeightOfOther : ThoughtWorker
    {
        // Stage N starts at this weight (kg). Must match the 10 stages of every ThoughtDef.
        static readonly float[] StageKg = { 65f, 76f, 92f, 120f, 150f, 190f, 230f, 310f, 460f, 1500f };

        // Does this worker belong to the given weight opinion?
        protected abstract bool Matches(WeightOpinion opinion);
        // Haters/dislikers can be excused by a feederism precept
        protected abstract bool CanBeExcused { get; }

        protected override ThoughtState CurrentSocialStateInternal(Pawn p, Pawn otherPawn)
        {
            if (p == null || otherPawn == null || p == otherPawn) return false;
            if (p.RaceProps == null || otherPawn.RaceProps == null) return false;
            if (!p.RaceProps.Humanlike || !otherPawn.RaceProps.Humanlike) return false;
            if (p.DevelopmentalStage != DevelopmentalStage.Adult) return false;
            if (otherPawn.DevelopmentalStage != DevelopmentalStage.Adult) return false;

            ThingComp_PawnAttitude comp = p.TryGetComp<ThingComp_PawnAttitude>();
            if (comp == null || !Matches(comp.weightOpinion)) return false;

            int stage = StageOf(otherPawn.Weight()); // RimRound: kg including the base weight
            if (stage < 0) return false;

            if (CanBeExcused)
            {
                // Haters/dislikers judge only people on a HIGHER weight level than their own.
                // A fat hater does not think badly of people who are lighter or on the same level.
                if (stage <= StageOf(p.Weight())) return false;

                if (AdmiredByIdeology(p, otherPawn)) return false;
            }

            return ThoughtState.ActiveAtStage(stage);
        }

        // Weight level 0..9 (see StageKg), -1 = under 65 kg
        static int StageOf(float kg)
        {
            int stage = -1;
            for (int i = 0; i < StageKg.Length; i++)
            {
                if (kg >= StageKg[i]) stage = i;
            }
            return stage;
        }

        static PreceptDef womenAdmire, menAdmire, slavesAdmire;
        static bool defsLoaded;

        static bool AdmiredByIdeology(Pawn p, Pawn other)
        {
            if (!ModsConfig.IdeologyActive) return false;
            Ideo ideo = p.Ideo;
            if (ideo == null) return false;

            if (!defsLoaded)
            {
                womenAdmire = DefDatabase<PreceptDef>.GetNamedSilentFail("FC_Feederism_Admired");
                menAdmire = DefDatabase<PreceptDef>.GetNamedSilentFail("FC_Feederism_AdmiredMen");
                slavesAdmire = DefDatabase<PreceptDef>.GetNamedSilentFail("FC_Feederism_AdmiredSlaves");
                defsLoaded = true;
            }

            if (womenAdmire != null && p.gender == Gender.Female && other.gender == Gender.Male && ideo.HasPrecept(womenAdmire)) return true;
            if (menAdmire != null && p.gender == Gender.Male && other.gender == Gender.Female && ideo.HasPrecept(menAdmire)) return true;
            if (slavesAdmire != null && other.IsSlaveOfColony && ideo.HasPrecept(slavesAdmire)) return true;
            return false;
        }
    }

    public class ThoughtWorker_WeightOfOther_Hate : ThoughtWorker_WeightOfOther
    {
        protected override bool Matches(WeightOpinion o) => o == WeightOpinion.Hate;
        protected override bool CanBeExcused => true;
    }

    public class ThoughtWorker_WeightOfOther_Dislike : ThoughtWorker_WeightOfOther
    {
        protected override bool Matches(WeightOpinion o) => o == WeightOpinion.Dislike;
        protected override bool CanBeExcused => true;
    }

    public class ThoughtWorker_WeightOfOther_Like : ThoughtWorker_WeightOfOther
    {
        protected override bool Matches(WeightOpinion o) => o == WeightOpinion.Like;
        protected override bool CanBeExcused => false;
    }

    public class ThoughtWorker_WeightOfOther_Love : ThoughtWorker_WeightOfOther
    {
        protected override bool Matches(WeightOpinion o) => o == WeightOpinion.Love;
        protected override bool CanBeExcused => false;
    }

    public class ThoughtWorker_WeightOfOther_Fanatical : ThoughtWorker_WeightOfOther
    {
        protected override bool Matches(WeightOpinion o) => o == WeightOpinion.Fanatical || o == WeightOpinion.Extreme;
        protected override bool CanBeExcused => false;
    }
}
