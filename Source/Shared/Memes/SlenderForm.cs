using System.Collections.Generic;
using RimRound.Comps;
using RimRound.Utilities;
using RimWorld;
using Verse;

namespace ToxicRimRound
{
    // Some precepts affect only women or only men (or give each sex a different rule), see the rules table.
    // The "Weight Opinion" issue of the ideoligion decides the RimRound weight opinion of its followers.
    //   Hate precept: Hate (70%) or Dislike (30%), no other opinions.
    //   Love precept: Like (47.5%), Love (47.5%) or Fanatical (5%, about 1 in 20), no other opinions.
    // A pawn whose opinion is already inside the allowed set keeps it; any other opinion is re-rolled.
    // The SwellGlow weight opinion gene of the pawn is replaced to match the opinion (if SwellGlow is active).
    // Checked every 250 ticks for all humanlike pawns, so it also works for newcomers,
    // converted pawns and loaded saves. Ideoligions without this issue are not affected.
    public class GameComponent_WeightOpinionPrecept : GameComponent
    {
        const string IssueDefName = "FC_WeightOpinion";
        enum Rule { None, Hate, Love }

        // precept defName -> rule for (women, men). Rule.None = this sex is not affected by the precept.
        static readonly Dictionary<string, KeyValuePair<Rule, Rule>> rules = new Dictionary<string, KeyValuePair<Rule, Rule>>
        {
            { "FC_WeightOpinion_Hate",             new KeyValuePair<Rule, Rule>(Rule.Hate, Rule.Hate) },
            { "FC_WeightOpinion_HateSlaveFeedee",  new KeyValuePair<Rule, Rule>(Rule.Hate, Rule.Hate) },
            { "FC_WeightOpinion_Love",             new KeyValuePair<Rule, Rule>(Rule.Love, Rule.Love) },
            { "FC_WeightOpinion_HateWomen",        new KeyValuePair<Rule, Rule>(Rule.Hate, Rule.None) },
            { "FC_WeightOpinion_HateMen",          new KeyValuePair<Rule, Rule>(Rule.None, Rule.Hate) },
            { "FC_WeightOpinion_LoveWomen",        new KeyValuePair<Rule, Rule>(Rule.Love, Rule.None) },
            { "FC_WeightOpinion_LoveMen",          new KeyValuePair<Rule, Rule>(Rule.None, Rule.Love) },
            { "FC_WeightOpinion_MenLoveWomenHate", new KeyValuePair<Rule, Rule>(Rule.Hate, Rule.Love) },
            { "FC_WeightOpinion_WomenLoveMenHate", new KeyValuePair<Rule, Rule>(Rule.Love, Rule.Hate) },
        };
        const string OpinionGeneTag = "WeightOpinionGene"; // exclusion tag of the SwellGlow weight opinion genes
        const int CheckInterval = 250;

        const float HateChance = 0.70f;        // otherwise Dislike
        const float FanaticalChance = 0.05f;   // 1 in 20; otherwise Like or Love (50/50)

        static IssueDef issueDef;

        public GameComponent_WeightOpinionPrecept(Game game) { }

        public override void GameComponentTick()
        {
            if (Find.TickManager.TicksGame % CheckInterval != 0) return;

            if (issueDef == null) issueDef = DefDatabase<IssueDef>.GetNamedSilentFail(IssueDefName);
            if (issueDef == null) return; // Ideology is not active

            foreach (Pawn p in PawnsFinder.AllMapsWorldAndTemporary_Alive)
            {
                if (p == null || p.Dead || p.story == null || p.RaceProps == null || !p.RaceProps.Humanlike) continue;
                Ideo ideo = p.Ideo;
                if (ideo == null) continue;

                KeyValuePair<Rule, Rule>? pair = null;
                foreach (Precept precept in ideo.PreceptsListForReading)
                {
                    if (precept.def.issue == issueDef && rules.TryGetValue(precept.def.defName, out KeyValuePair<Rule, Rule> found))
                    {
                        pair = found;
                        break;
                    }
                }
                if (pair == null) continue;

                Rule rule;
                if (p.gender == Gender.Female) rule = pair.Value.Key;
                else if (p.gender == Gender.Male) rule = pair.Value.Value;
                else continue;
                if (rule == Rule.None) continue; // this sex is not affected by the precept

                ThingComp_PawnAttitude comp = p.TryGetComp<ThingComp_PawnAttitude>();
                if (comp == null) continue;

                WeightOpinion current = comp.weightOpinion;
                bool allowed;
                if (rule == Rule.Hate)
                    allowed = current == WeightOpinion.Hate || current == WeightOpinion.Dislike;
                else
                    allowed = current == WeightOpinion.Like || current == WeightOpinion.Love || current == WeightOpinion.Fanatical;

                if (!allowed)
                {
                    WeightOpinion target;
                    if (rule == Rule.Hate)
                        target = Rand.Value < HateChance ? WeightOpinion.Hate : WeightOpinion.Dislike;
                    else if (Rand.Value < FanaticalChance)
                        target = WeightOpinion.Fanatical;
                    else
                        target = Rand.Value < 0.5f ? WeightOpinion.Like : WeightOpinion.Love;

                    float value = WeightOpinionUtility.GetRandomWeightFloatForOpinion(target);
                    if (value >= 0) comp.WeightOpinionFloat = value;
                    if (comp.weightOpinion != target) comp.SetWeightOpinion(target);
                }

                // The weight opinion gene (SwellGlow) must match the opinion/trait.
                SyncGene(p, comp.weightOpinion);
            }
        }

        // Replaces the pawn's weight opinion gene (if the SwellGlow mod is active) with the one that matches the opinion.
        static void SyncGene(Pawn p, WeightOpinion opinion)
        {
            if (p.genes == null) return;

            GeneDef wanted = DefDatabase<GeneDef>.GetNamedSilentFail("SG_GeneWeight" + opinion);
            if (wanted == null) return; // SwellGlow / Biotech is not active, or no gene for this opinion

            Gene old = null;
            foreach (Gene g in p.genes.GenesListForReading)
            {
                if (g.def.exclusionTags != null && g.def.exclusionTags.Contains(OpinionGeneTag)) { old = g; break; }
            }
            if (old != null && old.def == wanted) return;

            bool xenogene = false;
            if (old != null)
            {
                xenogene = p.genes.Xenogenes.Contains(old);
                p.genes.RemoveGene(old);
            }
            p.genes.AddGene(wanted, xenogene);
        }
    }
}
