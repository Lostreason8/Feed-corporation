using System;
using System.Reflection;
using HarmonyLib;
using Verse;

namespace ToxicRimRound
{
    // When "temporary weight" is OFF, every weight gain from fattening weapons
    // (RimRound fattening bullets, fat gas, mech bullets of this mod) becomes permanent.
    [StaticConstructorOnStartup]
    public static class TemporaryWeight
    {
        static TemporaryWeight()
        {
            try
            {
                Type comp = AccessTools.TypeByName("RimRound.Comps.FullnessAndDietStats_ThingComp");
                MethodInfo target = comp == null ? null : AccessTools.Method(comp, "CreateWLRequestIfNonZeroDuration");
                if (target == null)
                {
                    Log.Warning("[Feed corporation] Could not find RimRound weight-loss method; temporary weight setting is disabled.");
                    return;
                }
                Harmony harmony = new Harmony("feedcorp.temporaryweight");
                harmony.Patch(target, prefix: new HarmonyMethod(typeof(TemporaryWeight), nameof(Prefix)));
            }
            catch (Exception e)
            {
                Log.Warning("[Feed corporation] Temporary weight patch failed: " + e.Message);
            }
        }

        // Returning false skips the creation of the delayed weight-loss request,
        // so the gained weight is never taken away.
        public static bool Prefix()
        {
            return FeedCorpMod.Settings == null || FeedCorpMod.Settings.temporaryWeight;
        }
    }
}
