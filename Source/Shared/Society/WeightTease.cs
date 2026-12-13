using System.Collections.Generic;
using RimRound.Comps;
using RimRound.Utilities;
using RimWorld;
using Verse;
using Verse.Sound;

namespace ToxicRimRound
{
    // Weight teasing (social interactions between pawns).
    //   Haters (Hate/Dislike) mock people who are fatter than themselves (from 65 kg).
    //     They never mock if they are fatter than the target, or if they weigh more than 150 kg.
    //   Lovers (Like/Love/Fanatical) fondly tease anyone from 65 kg, whatever the target thinks about weight.
    //   Neutrals never start these interactions, but they can be teased.
    // The teased pawn gets a 1-day mood memory and a 1-day opinion of the teaser (see FC_Social_WeightTease.xml).
    public static class WeightTeaseUtility
    {
        public const float MinTeasedKg = 65f;
        public const float HaterMaxKg = 150f;
        // Total selection weight of one kind; it is split between its 6 variants (6 InteractionDefs per kind)
        public const float TotalWeight = 0.9f;
        public const float WeightPerVariant = TotalWeight / 6f;

        // A hater teases this many times more often a colony enemy who is fatter by at least one weight level
        // (levels: 120 / 230 / 460 / 1500 kg, see WeightGloat.cs). Not used if the enemy is on the same level or lighter.
        public const float EnemyMultiplier = 3f;

        public static bool IsFatterEnemy(Pawn initiator, Pawn recipient)
        {
            if (!recipient.IsColonist && !recipient.IsSlaveOfColony) return false;
            int theirLevel = ThoughtWorker_WeightGloat.Level(recipient.Weight());
            if (theirLevel < 1) return false;
            if (theirLevel <= ThoughtWorker_WeightGloat.Level(initiator.Weight())) return false;
            return ThoughtWorker_WeightGloat.IsEnemy(initiator, recipient);
        }

        public enum Kind { Neutral, Hater, Lover }

        public static Kind GetKind(Pawn p)
        {
            ThingComp_PawnAttitude comp = p.TryGetComp<ThingComp_PawnAttitude>();
            if (comp == null) return Kind.Neutral;
            switch (comp.weightOpinion)
            {
                case WeightOpinion.Hate:
                case WeightOpinion.Dislike:
                    return Kind.Hater;
                case WeightOpinion.Like:
                case WeightOpinion.Love:
                case WeightOpinion.Fanatical:
                case WeightOpinion.Extreme:
                    return Kind.Lover;
                default:
                    return Kind.Neutral;
            }
        }

        public static bool BothOk(Pawn initiator, Pawn recipient)
        {
            if (initiator == null || recipient == null || initiator == recipient) return false;
            if (!initiator.RaceProps.Humanlike || !recipient.RaceProps.Humanlike) return false;
            if (initiator.DevelopmentalStage != DevelopmentalStage.Adult) return false;
            return true;
        }

        // 0..4, see the stages of FC_WeightTeaseMood
        public static int GetStage(bool cruel, Kind target)
        {
            if (cruel) return target == Kind.Lover ? 1 : 0;
            if (target == Kind.Hater) return 2;
            if (target == Kind.Neutral) return 3;
            return 4;
        }

        public static void Apply(Pawn initiator, Pawn recipient, bool cruel, InteractionDef interaction)
        {
            int stage = GetStage(cruel, GetKind(recipient));
            if (Prefs.DevMode)
                Log.Message("[Feed corporation] weight tease: " + initiator.LabelShort + " -> " + recipient.LabelShort + " (" + (interaction != null ? interaction.defName : "?") + ", stage " + stage + ")");

            if (recipient.needs?.mood?.thoughts?.memories != null)
            {
                ThoughtDef moodDef = DefDatabase<ThoughtDef>.GetNamedSilentFail("FC_WeightTeaseMood");
                if (moodDef != null)
                {
                    Thought_Memory mood = (Thought_Memory)ThoughtMaker.MakeThought(moodDef);
                    mood.SetForcedStage(stage);
                    recipient.needs.mood.thoughts.memories.TryGainMemory(mood, initiator);
                }

                ThoughtDef opinionDef = DefDatabase<ThoughtDef>.GetNamedSilentFail("FC_WeightTeaseOpinion");
                if (opinionDef != null)
                {
                    Thought_Memory opinion = (Thought_Memory)ThoughtMaker.MakeThought(opinionDef);
                    opinion.SetForcedStage(stage);
                    recipient.needs.mood.thoughts.memories.TryGainMemory(opinion, initiator);
                }
            }

            // The teased pawn blushes for half a game hour (the hediff removes itself)
            HediffDef blushDef = DefDatabase<HediffDef>.GetNamedSilentFail("FC_Blush");
            if (blushDef != null && recipient.health != null)
            {
                Hediff blush = recipient.health.hediffSet.GetFirstHediffOfDef(blushDef);
                if (blush == null)
                    recipient.health.AddHediff(blushDef);
                else
                {
                    HediffComp_Disappears timer = blush.TryGetComp<HediffComp_Disappears>();
                    if (timer != null) timer.ticksToDisappear = 1250;
                }
            }

            // Each interaction variant has its own sound: SoundDef "FC_Sound_" + interaction defName
            // The one who fondly teases enjoys it: +2 mood for 1 day, every time
            if (!cruel && initiator.needs?.mood?.thoughts?.memories != null)
            {
                ThoughtDef joyDef = DefDatabase<ThoughtDef>.GetNamedSilentFail("FC_EnjoyedTeasingFat");
                if (joyDef != null) initiator.needs.mood.thoughts.memories.TryGainMemory(joyDef);
            }

            SoundDef poke = interaction == null ? null : DefDatabase<SoundDef>.GetNamedSilentFail("FC_Sound_" + interaction.defName);
            if (poke != null && recipient.Map != null && recipient.Spawned)
                poke.PlayOneShot(SoundInfo.InMap(new TargetInfo(recipient.Position, recipient.Map)));
        }
    }

    public class InteractionWorker_TeaseFatCruel : InteractionWorker
    {
        public override float RandomSelectionWeight(Pawn initiator, Pawn recipient)
        {
            if (!WeightTeaseUtility.BothOk(initiator, recipient)) return 0f;
            if (WeightTeaseUtility.GetKind(initiator) != WeightTeaseUtility.Kind.Hater) return 0f;

            float mine = initiator.Weight();
            float theirs = recipient.Weight();
            if (mine > WeightTeaseUtility.HaterMaxKg) return 0f;       // too heavy to mock anybody
            if (theirs < WeightTeaseUtility.MinTeasedKg) return 0f;
            if (theirs <= mine) return 0f;                              // only people fatter than the hater

            float weight = WeightTeaseUtility.WeightPerVariant;
            if (WeightTeaseUtility.IsFatterEnemy(initiator, recipient)) weight *= WeightTeaseUtility.EnemyMultiplier;
            return weight;
        }

        public override void Interacted(Pawn initiator, Pawn recipient, List<RulePackDef> extraSentencePacks,
            out string letterText, out string letterLabel, out LetterDef letterDef, out LookTargets lookTargets)
        {
            letterText = null; letterLabel = null; letterDef = null; lookTargets = null;
            WeightTeaseUtility.Apply(initiator, recipient, true, interaction);
        }
    }

    public class InteractionWorker_TeaseFatFond : InteractionWorker
    {
        public override float RandomSelectionWeight(Pawn initiator, Pawn recipient)
        {
            if (!WeightTeaseUtility.BothOk(initiator, recipient)) return 0f;
            if (WeightTeaseUtility.GetKind(initiator) != WeightTeaseUtility.Kind.Lover) return 0f;
            if (recipient.Weight() < WeightTeaseUtility.MinTeasedKg) return 0f;

            return WeightTeaseUtility.WeightPerVariant;
        }

        public override void Interacted(Pawn initiator, Pawn recipient, List<RulePackDef> extraSentencePacks,
            out string letterText, out string letterLabel, out LetterDef letterDef, out LookTargets lookTargets)
        {
            letterText = null; letterLabel = null; letterDef = null; lookTargets = null;
            WeightTeaseUtility.Apply(initiator, recipient, false, interaction);
        }
    }
}
