using System.Collections.Generic;
using RimWorld;
using Verse;

namespace ToxicRimRound
{
    // Warning about attacking food monsters, like the vanilla "enemies are assaulting" text:
    // a message in the top-left corner of the screen with the vanilla alert sound (no letter on the right).
    // It is shown once for each monster at the moment it starts to attack a pawn of the player's faction
    // (attacks on visitors, raiders and other factions give no warning),
    // and not more often than once per CooldownTicks, so a pack of monsters gives only one message.
    // Clicking the message jumps the camera to the monster.
    public class GameComponent_MonsterWarning : GameComponent
    {
        const int CheckInterval = 30;
        // 600 ticks = 10 seconds of normal game speed
        const int CooldownTicks = 600;

        HashSet<int> warned = new HashSet<int>();
        int lastWarnTick = -99999;

        public GameComponent_MonsterWarning(Game game) { }

        public override void GameComponentTick()
        {
            if (Find.TickManager.TicksGame % CheckInterval != 0) return;

            HashSet<int> alive = new HashSet<int>();
            Pawn toWarn = null;

            foreach (Map map in Find.Maps)
            {
                if (map.mapPawns.FreeColonistsSpawnedCount == 0) continue;

                IReadOnlyList<Pawn> pawns = map.mapPawns.AllPawnsSpawned;
                for (int i = 0; i < pawns.Count; i++)
                {
                    Pawn pawn = pawns[i];
                    if (pawn.Dead || pawn.def.GetModExtension<FC_FeedingExtension>() == null) continue;

                    alive.Add(pawn.thingIDNumber);

                    if (toWarn == null && !warned.Contains(pawn.thingIDNumber) && IsAttackingColony(pawn))
                    {
                        toWarn = pawn;
                    }
                }
            }

            // Forget monsters that are gone
            warned.IntersectWith(alive);

            if (toWarn == null) return;

            // Every monster that is already attacking counts as warned, so a pack gives one message
            foreach (Map map in Find.Maps)
            {
                if (map.mapPawns.FreeColonistsSpawnedCount == 0) continue;
                foreach (Pawn pawn in map.mapPawns.AllPawnsSpawned)
                {
                    if (!pawn.Dead && pawn.def.GetModExtension<FC_FeedingExtension>() != null && IsAttackingColony(pawn))
                        warned.Add(pawn.thingIDNumber);
                }
            }

            if (Find.TickManager.TicksGame - lastWarnTick < CooldownTicks) return;
            lastWarnTick = Find.TickManager.TicksGame;

            Messages.Message(toWarn.LabelShort + " is attacking!", new LookTargets(toWarn), MessageTypeDefOf.ThreatBig, false);
        }

        // The monster is attacking and its target belongs to the player (colonist, slave, tame animal...).
        // Attacks on pawns of other factions (visitors, raiders, traders) give no warning.
        static bool IsAttackingColony(Pawn monster)
        {
            if (!monster.InMentalState || monster.MentalStateDef != MentalStateDefOf.ManhunterPermanent) return false;

            Thing target = monster.mindState != null ? monster.mindState.enemyTarget : null;
            if (target == null && monster.CurJob != null) target = monster.CurJob.targetA.Thing;

            Pawn victim = target as Pawn;
            return victim != null && !victim.Dead && victim.Faction == Faction.OfPlayer;
        }

        public override void ExposeData()
        {
            Scribe_Collections.Look(ref warned, "warned", LookMode.Value);
            Scribe_Values.Look(ref lastWarnTick, "lastWarnTick", -99999);
            if (Scribe.mode == LoadSaveMode.PostLoadInit && warned == null) warned = new HashSet<int>();
        }
    }
}
