using System;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace ToxicRimRound
{
    // Candy trees drop 25% regular wood logs and 75% sweet wood.
    // The XML of the tree gives the regular wood (harvestYield), this patch adds 3x that amount of sweet wood.
    [StaticConstructorOnStartup]
    public static class SweetWoodDrop
    {
        const string TreePrefix = "FC_Plant_";
        const string SweetWoodDefName = "FC_SweetWood";
        // Sweet wood per 1 regular log: 2.3 means 14 regular logs give 32 sweet wood.
        const double SweetPerLog = 2.3;

        static SweetWoodDrop()
        {
            try
            {
                Harmony harmony = new Harmony("jucorx.feedcorp.sweetwood");
                MethodInfo target = AccessTools.Method(typeof(Plant), "PlantCollected");
                if (target == null)
                {
                    Log.Warning("[Feed corporation] Plant.PlantCollected not found: candy trees will drop only regular wood.");
                    return;
                }
                harmony.Patch(target, prefix: new HarmonyMethod(typeof(SweetWoodDrop), nameof(Prefix)));
            }
            catch (Exception e)
            {
                Log.Error("[Feed corporation] Sweet wood drop patch failed: " + e);
            }
        }

        public static void Prefix(Plant __instance)
        {
            try
            {
                if (__instance == null || __instance.def == null || __instance.Map == null) return;
                if (!__instance.def.defName.StartsWith(TreePrefix)) return;
                if (!__instance.def.plant.IsTree) return;
                if (__instance.def.plant.harvestedThingDef != ThingDefOf.WoodLog) return;

                int logs = __instance.YieldNow();
                int sweet = (int)Math.Round(logs * SweetPerLog);
                if (sweet <= 0) return;

                ThingDef sweetDef = DefDatabase<ThingDef>.GetNamedSilentFail(SweetWoodDefName);
                if (sweetDef == null) return;

                Thing thing = ThingMaker.MakeThing(sweetDef);
                thing.stackCount = sweet;
                GenPlace.TryPlaceThing(thing, __instance.Position, __instance.Map, ThingPlaceMode.Near);
            }
            catch (Exception e)
            {
                Log.Warning("[Feed corporation] Sweet wood drop error: " + e.Message);
            }
        }
    }
}
