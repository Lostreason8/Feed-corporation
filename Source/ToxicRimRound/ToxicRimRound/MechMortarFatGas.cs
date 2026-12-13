using System;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace ToxicRimRound
{
    // The mortar of the mechanoids (mech cluster auto mortar) fires RimRound's fat gas shell
    // instead of its vanilla shell. Can be switched on/off in the mod settings (off = vanilla shells).
    [StaticConstructorOnStartup]
    public static class MechMortarFatGas
    {
        // defName of the RimRound fat gas projectile ("flab shell")
        const string FatGasProjectileName = "RREW_Bullet_Shell_FatGas";

        static ThingDef fatGasProjectile;
        static bool searched;

        static MechMortarFatGas()
        {
            try
            {
                MethodInfo getter = AccessTools.PropertyGetter(typeof(Verb_LaunchProjectile), "Projectile");
                if (getter != null)
                {
                    Harmony harmony = new Harmony("feedcorp.mechmortarfatgas");
                    harmony.Patch(getter, postfix: new HarmonyMethod(typeof(MechMortarFatGas), nameof(ProjectilePostfix)));
                }
                else
                    Log.Warning("[Feed corporation] Verb_LaunchProjectile.Projectile not found: mechanoid mortar fat gas disabled.");
            }
            catch (Exception e)
            {
                Log.Error("[Feed corporation] Mechanoid mortar init failed: " + e);
            }
        }

        // Finds the RimRound fat gas shell once (exact name first, then any projectile with "FatGas" in its name)
        static ThingDef FatGas()
        {
            if (!searched)
            {
                searched = true;
                fatGasProjectile = DefDatabase<ThingDef>.GetNamedSilentFail(FatGasProjectileName);
                if (fatGasProjectile == null)
                {
                    foreach (ThingDef d in DefDatabase<ThingDef>.AllDefs)
                    {
                        if (d.projectile != null && d.defName.Contains("FatGas"))
                        {
                            fatGasProjectile = d;
                            break;
                        }
                    }
                }
                if (fatGasProjectile == null)
                    Log.Warning("[Feed corporation] RimRound fat gas shell not found: the mechanoid mortar keeps vanilla shells.");
                else
                    Log.Message("[Feed corporation] Mechanoid mortar uses fat gas shell: " + fatGasProjectile.defName);
            }
            return fatGasProjectile;
        }

        static void ProjectilePostfix(Verb_LaunchProjectile __instance, ref ThingDef __result)
        {
            try
            {
                if (FeedCorpMod.Settings == null || !FeedCorpMod.Settings.mechMortarFatGas)
                    return;
                if (__result == null || __result.projectile == null)
                    return;

                // Artillery shells only (they fly over everything). Direct-fire weapons are not touched.
                if (!__result.projectile.flyOverhead)
                    return;

                // Only turrets of the mechanoid faction
                Thing caster = __instance.caster;
                if (!(caster is Building_Turret) || caster.Faction != Faction.OfMechanoids)
                    return;

                ThingDef gas = FatGas();
                if (gas != null)
                    __result = gas;
            }
            catch { }
        }
    }
}
