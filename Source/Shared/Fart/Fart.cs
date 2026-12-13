using System.Collections.Generic;
using RimRound.Comps;
using RimRound.Utilities;
using RimWorld;
using Verse;
using Verse.Sound;

namespace ToxicRimRound
{
    // Farting. A pawn that is digesting food (RimRound stomach is not empty) can fart with a chance that depends on
    // the weight level. A fart:
    //   - plays the sound of the level (FC_Fart_<tier>),
    //   - puts the "farting" hediff on the pawn (shown in the health tab with the remaining time) and makes it blush,
    //   - releases a brown gas cloud, bigger for a higher level (FC_FartCloud_*).
    // Everybody in the cloud gets the "fart gas" hediff (same penalties) while they stay in it. With the second setting
    // ON the gas also poisons slowly (faint, never lethal); pawns that are farting at the moment are immune.
    // The numbers are in the tables below: change them freely.
    public static class FartUtility
    {
        // Weight levels: 0 = under 65 kg, then 65, 76, 92, 120, 150, 190, 230, 310, 460, 1500 kg and more
        public static readonly float[] LevelKg = { 0f, 65f, 76f, 92f, 120f, 150f, 190f, 230f, 310f, 460f, 1500f };

        // Chance of a fart (percent) for every check, per level 0..10
        public static readonly float[] ChancePercent = { 0.25f, 0.5f, 0.75f, 1f, 1.5f, 2f, 2.5f, 3.25f, 4f, 5f, 6.25f };

        // How often the chance is checked (ticks). 250 ticks = about 4 seconds at normal speed
        public const int CheckInterval = 250;

        // Duration of the "farting" hediff, in ticks (60 ticks = 1 second), per level 0..10
        public static readonly int[] DurationTicks = { 120, 180, 240, 300, 360, 420, 480, 540, 600, 660, 720 };

        // Size of the gas cloud: the 4 ThingDefs (radius in cells), chosen by level 0..10
        static readonly string[] CloudDef = { "FC_FartCloud_S", "FC_FartCloud_S", "FC_FartCloud_S",
                                              "FC_FartCloud_M", "FC_FartCloud_M", "FC_FartCloud_M",
                                              "FC_FartCloud_L", "FC_FartCloud_L", "FC_FartCloud_L",
                                              "FC_FartCloud_XL", "FC_FartCloud_XL" };
        public static readonly Dictionary<string, float> CloudRadius = new Dictionary<string, float>
        {
            { "FC_FartCloud_S", 1.5f }, { "FC_FartCloud_M", 2.5f }, { "FC_FartCloud_L", 3.5f }, { "FC_FartCloud_XL", 5f }
        };
        // Amount of gas released per level 0..10 (255 = one full cell; more spreads to nearby cells)
        public static readonly int[] GasAmount = { 240, 320, 400, 520, 640, 800, 1000, 1300, 1600, 8000, 10400 };

        // How long a cloud stays (ticks)
        public const int CloudTicks = 600;

        // From this weight (kg) the pawn has its own, "Giant" sounds
        public const float GiantSoundKg = 1436f;

        // Sound set of the pawn: "Normal" (under 1436 kg) or "Giant" (1436 kg and more)
        public static string SoundTier(Pawn pawn)
        {
            return pawn.Weight() >= GiantSoundKg ? "Giant" : "Normal";
        }

        public const int BlushTicks = 1250; // half a game hour, same as after teasing

        public static bool Enabled => FeedCorpMod.Settings == null || FeedCorpMod.Settings.fartsEnabled;
        public static bool PoisonEnabled => FeedCorpMod.Settings != null && FeedCorpMod.Settings.fartGasPoison;

        public static int Level(Pawn pawn)
        {
            float kg = pawn.Weight();
            int level = 0;
            for (int i = 1; i < LevelKg.Length; i++)
            {
                if (kg >= LevelKg[i]) level = i;
            }
            return level;
        }

        public static bool IsFarting(Pawn pawn)
        {
            HediffDef def = DefDatabase<HediffDef>.GetNamedSilentFail("FC_Farting");
            return def != null && pawn.health != null && pawn.health.hediffSet.HasHediff(def);
        }

        // Adds the hediff or restarts its timer
        public static Hediff AddOrRefresh(Pawn pawn, string defName, int ticks)
        {
            HediffDef def = DefDatabase<HediffDef>.GetNamedSilentFail(defName);
            if (def == null || pawn.health == null) return null;

            Hediff hediff = pawn.health.hediffSet.GetFirstHediffOfDef(def);
            if (hediff == null) hediff = pawn.health.AddHediff(def);
            HediffComp_Disappears timer = hediff?.TryGetComp<HediffComp_Disappears>();
            if (timer != null) timer.ticksToDisappear = ticks;
            return hediff;
        }

        // withSound = false is used by the meal, which has its own looped sound
        public static void DoFart(Pawn pawn, bool withSound)
        {
            if (pawn == null || !pawn.Spawned || pawn.Map == null) return;
            int level = Level(pawn);

            AddOrRefresh(pawn, "FC_Farting", DurationTicks[level]);
            AddOrRefresh(pawn, "FC_Blush", BlushTicks);

            if (withSound)
            {
                SoundDef sound = DefDatabase<SoundDef>.GetNamedSilentFail("FC_Fart_" + SoundTier(pawn));
                if (sound != null) sound.PlayOneShot(SoundInfo.InMap(new TargetInfo(pawn.Position, pawn.Map)));
            }

            // Vanilla-style brown gas
            MapComp_FartGas gas = pawn.Map.GetComponent<MapComp_FartGas>();
            if (gas != null) gas.AddGas(pawn.Position, GasAmount[level]);
        }
    }

    // Rolls the chance for every pawn that is digesting
    public class GameComponent_Farts : GameComponent
    {
        public GameComponent_Farts(Game game) { }

        public override void GameComponentTick()
        {
            if (Find.TickManager.TicksGame % FartUtility.CheckInterval != 0) return;
            if (!FartUtility.Enabled) return;

            foreach (Map map in Find.Maps)
            {
                IReadOnlyList<Pawn> pawns = map.mapPawns.AllPawnsSpawned;
                for (int i = 0; i < pawns.Count; i++)
                {
                    Pawn pawn = pawns[i];
                    if (pawn.Dead || pawn.RaceProps == null || !pawn.RaceProps.Humanlike) continue;
                    if (pawn.DevelopmentalStage != DevelopmentalStage.Adult) continue;
                    if (pawn.Faction != Faction.OfPlayer && !pawn.IsPrisonerOfColony) continue;
                    if (FartUtility.IsFarting(pawn)) continue;

                    // Only while food is being digested
                    FullnessAndDietStats_ThingComp comp = pawn.TryGetComp<FullnessAndDietStats_ThingComp>();
                    if (comp == null || comp.CurrentFullness <= 0.01f) continue;

                    if (Rand.Chance(FartUtility.ChancePercent[FartUtility.Level(pawn)] / 100f))
                        FartUtility.DoFart(pawn, true);
                }
            }
        }
    }

    // The gas cloud is an ordinary thing with this comp. It lives CloudTicks and every 30 ticks affects all pawns
    // inside the radius.
    public class CompProperties_FartCloud : CompProperties
    {
        public CompProperties_FartCloud() { compClass = typeof(CompFartCloud); }
    }

    public class CompFartCloud : ThingComp
    {
        int ticksLeft = -1;

        public override void PostSpawnSetup(bool respawningAfterLoad)
        {
            base.PostSpawnSetup(respawningAfterLoad);
            if (ticksLeft < 0) ticksLeft = FartUtility.CloudTicks;
        }

        public override void CompTick()
        {
            base.CompTick();
            Thing cloud = parent;
            if (cloud == null || !cloud.Spawned) return;
            if (--ticksLeft <= 0) { cloud.Destroy(); return; }
            if (!cloud.IsHashIntervalTick(30)) return;

            float radius;
            if (!FartUtility.CloudRadius.TryGetValue(cloud.def.defName, out radius)) radius = 2f;

            foreach (Pawn pawn in cloud.Map.mapPawns.AllPawnsSpawned)
            {
                if (pawn.Dead || pawn.RaceProps == null || !pawn.RaceProps.Humanlike) continue;
                if (!pawn.Position.InHorDistOf(cloud.Position, radius)) continue;

                // Those who are farting right now already have the same penalties and are immune to the poison
                if (FartUtility.IsFarting(pawn)) continue;

                FartUtility.AddOrRefresh(pawn, "FC_FartGas", 90);

                if (FartUtility.PoisonEnabled)
                {
                    HediffDef poison = DefDatabase<HediffDef>.GetNamedSilentFail("FC_FartPoison");
                    if (poison != null && pawn.health != null)
                    {
                        Hediff h = pawn.health.hediffSet.GetFirstHediffOfDef(poison) ?? pawn.health.AddHediff(poison);
                        if (h != null) h.Severity += 0.04f;
                    }
                }
            }
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref ticksLeft, "ticksLeft", -1);
        }
    }
}
