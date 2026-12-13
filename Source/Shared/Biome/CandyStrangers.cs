using System.Collections.Generic;
using RimRound.Comps;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace ToxicRimRound
{
    // When a NEW colony map or a temporary caravan camp map is generated in the Candy land biome, a few strangers are scattered around the map
    // before the base is set up. Each stranger:
    //   - is a random kind of person from any faction (tribal, outlander, pirate, ...) or a wild man/woman,
    //     all kinds are different from each other,
    //   - has no faction (they are harmless wanderers and can be captured and recruited),
    //   - 2 to 4 strangers, but in 2% of cases only one giant of 100000 kg
    //   - weighs at least 1500 kg (they are too heavy to walk far, so they wait where they were placed).
    public class MapComponent_CandyStrangers : MapComponent
    {
        // How many strangers are placed: a random number from MinCount to MaxCount
        const int MinCount = 2;
        const int MaxCount = 4;
        // Rare case: only ONE stranger, but a giant
        const float GiantChance = 0.02f;
        const float GiantWeightKg = 100000f;
        const float MinWeightKg = 1500f;
        // Random extra weight on top of the minimum
        const float MaxExtraKg = 500f;
        // How far from the middle of the map (where the colony starts) they are placed, in cells
        const float MinDistanceFromStart = 35f;
        const string BiomeDefName = "FC_CandyLand";

        public MapComponent_CandyStrangers(Map map) : base(map) { }

        public override void MapGenerated()
        {
            base.MapGenerated();
            try
            {
                if (map.Biome == null || map.Biome.defName != BiomeDefName) return;
                // A new colony or a temporary camp of a caravan
                if (!map.IsPlayerHome && !(map.Parent is Camp)) return;
                PlaceStrangers();
            }
            catch (System.Exception e)
            {
                Log.Error("[Feed corporation] Error placing candy land strangers: " + e);
            }
        }

        void PlaceStrangers()
        {
            List<PawnKindDef> pool = BuildKindPool();
            if (pool.Count == 0) return;

            pool.Shuffle();
            bool giant = Rand.Chance(GiantChance);
            int count = giant ? 1 : Rand.RangeInclusive(MinCount, MaxCount);
            int placed = 0;
            foreach (PawnKindDef kind in pool)
            {
                if (placed >= count) break;

                IntVec3 cell;
                if (!CellFinder.TryFindRandomCell(map, c => GoodCell(c), out cell)) break;

                Pawn pawn = PawnGenerator.GeneratePawn(kind, null);
                if (pawn == null) continue;
                MakeAdult(pawn);
                RemoveBannedApparel(pawn);
                GenSpawn.Spawn(pawn, cell, map);
                MakeHeavy(pawn, giant ? GiantWeightKg : MinWeightKg, giant ? 0f : MaxExtraKg);
                placed++;

                if (Prefs.DevMode)
                    Log.Message("[Feed corporation] Candy land stranger: " + pawn.LabelShort + " (" + kind.defName + ") at " + cell);
            }
        }

        // Strangers are always adults: age from MinAge to MaxAge years
        const int MinAge = 20;
        const int MaxAge = 50;

        static void MakeAdult(Pawn pawn)
        {
            try
            {
                if (pawn.ageTracker == null) return;
                float age = pawn.ageTracker.AgeBiologicalYearsFloat;
                if (age >= MinAge && age <= MaxAge) return;
                long ticks = (long)(Rand.Range(MinAge, MaxAge) * 3600000f);
                pawn.ageTracker.AgeBiologicalTicks = ticks;
                pawn.ageTracker.AgeChronologicalTicks = ticks;
            }
            catch (System.Exception e)
            {
                Log.ErrorOnce("[Feed corporation] Could not set stranger age: " + e.Message, 7710233);
            }
        }

        // Apparel the strangers must not wear: any def whose name contains one of these words
        // (recon armor and recon helmet are too strong). Add more words here if needed.
        static readonly string[] BannedApparelWords = { "recon" };

        static void RemoveBannedApparel(Pawn pawn)
        {
            if (pawn.apparel == null) return;
            foreach (Apparel a in new List<Apparel>(pawn.apparel.WornApparel))
            {
                string name = a.def.defName.ToLowerInvariant();
                foreach (string word in BannedApparelWords)
                {
                    if (name.Contains(word))
                    {
                        pawn.apparel.Remove(a);
                        a.Destroy();
                        break;
                    }
                }
            }
        }

        bool GoodCell(IntVec3 c)
        {
            if (!c.Standable(map) || c.Fogged(map) || c.Roofed(map)) return false;
            // Camp maps are small, so the distance is limited to a quarter of the map size
            float minDistance = System.Math.Min(MinDistanceFromStart, map.Size.x * 0.25f);
            return (c - map.Center).LengthHorizontal >= minDistance;
        }

        // All human kinds that belong to non-player factions (except the Empire) + wild men
        static List<PawnKindDef> BuildKindPool()
        {
            HashSet<PawnKindDef> set = new HashSet<PawnKindDef>();
            foreach (FactionDef fd in DefDatabase<FactionDef>.AllDefs)
            {
                if (fd.isPlayer || fd.hidden || fd.pawnGroupMakers == null) continue;
                if (fd.defName == "Empire") continue; // no Empire people (their gear would break the balance)
                foreach (PawnGroupMaker maker in fd.pawnGroupMakers)
                {
                    foreach (PawnGenOption option in maker.options)
                    {
                        PawnKindDef kind = option.kind;
                        if (kind == null || kind.RaceProps == null || !kind.RaceProps.Humanlike) continue;
                        if (kind.defName.StartsWith("Empire_")) continue;
                        if (kind.defName.Contains("Child") || kind.maxGenerationAge < MinAge) continue; // no children
                        set.Add(kind);
                    }
                }
            }
            PawnKindDef wild = DefDatabase<PawnKindDef>.GetNamedSilentFail("WildMan");
            if (wild != null) set.Add(wild);
            return new List<PawnKindDef>(set);
        }

        // Adds weight through the RimRound queue until the pawn weighs at least minKg
        static void MakeHeavy(Pawn pawn, float minKg, float extraKg)
        {
            FullnessAndDietStats_ThingComp comp = pawn.GetComp<FullnessAndDietStats_ThingComp>();
            if (comp == null) return;

            float current = FC_FatUtil.GetWeightKg(pawn);
            if (current < 0f) current = 60f;
            float need = (minKg - current) + Rand.Range(0f, extraKg);
            if (need <= 0f) return;

            // Same style as the fat injector: permanent (duration 0) requests, in parts of up to 250 kg
            int now = Find.TickManager.TicksGame;
            while (need > 0.01f)
            {
                float part = need > 250f ? 250f : need;
                comp.activeWeightGainRequests.Enqueue(new WeightGainRequest(part, now, 0, false, false));
                need -= part;
            }
        }
    }
}
