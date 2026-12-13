using System.Collections.Generic;
using RimRound.Utilities;
using RimWorld;
using Verse;
using Verse.AI;

namespace ToxicRimRound
{
    // Right-click order: select a colonist, right-click a pawn weighing 65 kg or more -> "Tease <name> about weight".
    // The colonist walks up close to the target and teases it twice. Each tease is a random one of the 6 variants
    // (own symbol over the head and own sound), the two teases are always different.
    //   Haters (Hate/Dislike) tease cruelly (FC_TeaseFatCruel1..6), everybody else fondly (FC_TeaseFatFond1..6).
    // The effects (mood, opinion, +2 joy of the fond teaser) are the same as for the random teasing.
    public class FloatMenuOptionProvider_TeaseFat : FloatMenuOptionProvider
    {
        protected override bool Drafted => true;
        protected override bool Undrafted => true;
        protected override bool Multiselect => false;
        protected override bool RequiresManipulation => false;

        protected override FloatMenuOption GetSingleOptionFor(Pawn clickedPawn, FloatMenuContext context)
        {
            Pawn teaser = context?.FirstSelectedPawn;
            if (teaser == null || clickedPawn == null || teaser == clickedPawn) return null;
            if (!WeightTeaseUtility.BothOk(teaser, clickedPawn)) return null;
            if (clickedPawn.Dead || !clickedPawn.Spawned) return null;

            string label = "Tease " + clickedPawn.LabelShort + " about weight";

            if (clickedPawn.Weight() < WeightTeaseUtility.MinTeasedKg)
                return new FloatMenuOption(label + " (under " + WeightTeaseUtility.MinTeasedKg + " kg)", null);
            if (!teaser.health.capacities.CapableOf(PawnCapacityDefOf.Talking))
                return new FloatMenuOption(label + " (cannot talk)", null);
            if (!teaser.CanReach(clickedPawn, PathEndMode.Touch, Danger.Deadly))
                return new FloatMenuOption(label + " (no path)", null);

            return new FloatMenuOption(label, delegate
            {
                Job job = JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed("FC_TeaseFatJob"), clickedPawn);
                teaser.jobs.TryTakeOrderedJob(job);
            });
        }
    }

    public class JobDriver_TeaseFat : JobDriver
    {
        const int WaitBeforeTicks = 45;
        const int RetryEveryTicks = 30;
        const int TeaseTimeoutTicks = 800;

        InteractionDef lastDef;

        Pawn Target => (Pawn)job.targetA.Thing;

        public override bool TryMakePreToilReservations(bool errorOnFailed) => true;

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedOrNull(TargetIndex.A);
            this.FailOn(() => Target == null || Target.Dead);

            // Walk right up to the target
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);

            Toil wait = Toils_General.Wait(WaitBeforeTicks);
            wait.tickAction = delegate { pawn.rotationTracker.FaceTarget(Target); };
            yield return wait;

            yield return MakeTeaseToil();
            yield return MakeTeaseToil();
        }

        // One tease. The game forbids two interactions in a row within about 320 ticks,
        // so the toil keeps trying until it succeeds (or the timeout ends it).
        Toil MakeTeaseToil()
        {
            Toil toil = ToilMaker.MakeToil("FC_TeaseFat");
            toil.defaultCompleteMode = ToilCompleteMode.Delay;
            toil.defaultDuration = TeaseTimeoutTicks;
            toil.tickAction = delegate
            {
                pawn.rotationTracker.FaceTarget(Target);
                if (pawn.IsHashIntervalTick(RetryEveryTicks) && TryTease())
                    ReadyForNextToil();
            };
            return toil;
        }

        bool TryTease()
        {
            Pawn target = Target;
            if (target == null || pawn.interactions == null) return false;

            string prefix = WeightTeaseUtility.GetKind(pawn) == WeightTeaseUtility.Kind.Hater ? "FC_TeaseFatCruel" : "FC_TeaseFatFond";
            List<InteractionDef> options = new List<InteractionDef>();
            for (int i = 1; i <= 6; i++)
            {
                InteractionDef def = DefDatabase<InteractionDef>.GetNamedSilentFail(prefix + i);
                if (def != null && def != lastDef) options.Add(def);
            }
            if (options.Count == 0) return false;

            InteractionDef chosen = options.RandomElement();
            if (pawn.interactions.TryInteractWith(target, chosen))
            {
                lastDef = chosen;
                return true;
            }
            return false;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Defs.Look(ref lastDef, "lastDef");
        }
    }
}
