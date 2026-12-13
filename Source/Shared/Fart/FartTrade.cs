using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;

namespace ToxicRimRound
{
    // The gassy stew is sold by caravans and settlements (see Patches/FC_GassyStew_Trade.xml: 7~20 pieces).
    // This code makes it appear in only some of the stocks: the chance below.
    [StaticConstructorOnStartup]
    public static class FartTrade
    {
        // Chance (0..1) that a trader has the gassy stew at all
        public const float Chance = 0.20f;
        const string StewDefName = "FC_GassyStew";

        static FartTrade()
        {
            try
            {
                var method = AccessTools.DeclaredMethod(typeof(StockGenerator_SingleDef), "GenerateThings");
                if (method == null)
                {
                    Log.Warning("[Feed corporation] StockGenerator_SingleDef.GenerateThings was not found: the gassy stew appears in every trader stock.");
                    return;
                }
                new Harmony("feedcorp.farttrade").Patch(method,
                    postfix: new HarmonyMethod(typeof(FartTrade), nameof(Postfix)));
            }
            catch (Exception e)
            {
                Log.Warning("[Feed corporation] Trade patch failed: " + e.Message);
            }
        }

        public static void Postfix(ref IEnumerable<Thing> __result)
        {
            try
            {
                List<Thing> list = __result.ToList();
                if (list.Count > 0 && list[0].def.defName == StewDefName && !Rand.Chance(Chance))
                    __result = new List<Thing>();
                else
                    __result = list;
            }
            catch (Exception e)
            {
                Log.ErrorOnce("[Feed corporation] Trade chance error: " + e.Message, 7710232);
            }
        }
    }
}
