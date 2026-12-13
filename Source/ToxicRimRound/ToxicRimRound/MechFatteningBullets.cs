using HarmonyLib;
using RimRound.Comps;
using RimWorld;
using System;
using System.Reflection;
using Verse;
using Verse.Sound;

namespace ToxicRimRound
{
    // One entry of the weapon list (Defs/MechBulletDefs/FC_MechBullets.xml):
    // how many kilos (and for how long) a bullet of a given weapon adds.
    public class MechBulletKilosDef : Def
    {
        public string weaponDefName;      // defName of the mechanoid weapon, the mechanoid itself or the turret
        public float kilos = 3f;          // kg added by one hit
        public int durationTicks = 3600;  // how long the weight stays (60000 = 1 day, 0 = permanent)
    }

    // Mechanoid bullets (and mechanoid turret bullets) become fattening bullets:
    // they deal no damage and add weight to the pawn they hit (same mechanism as RimRound fattening bullets).
    // Flamethrowers, lasers, explosive and other special projectiles are NOT affected.
    // Can be switched on/off in the mod settings.
    [StaticConstructorOnStartup]
    public static class MechFatteningBullets
    {
        // ---- Tuning ----
        const float KilosPerHit = 3f;        // kg of weight added by one bullet hit
        const int DurationTicks = 3600;      // how long the weight stays (60000 ticks = 1 day). After that RimRound returns the weight back.
                                             // 0 = permanent weight gain

        static readonly FieldInfo launcherField = AccessTools.Field(typeof(Projectile), "launcher");
        static readonly FieldInfo equipmentDefField = AccessTools.Field(typeof(Projectile), "equipmentDef");
        static System.Collections.Generic.Dictionary<string, MechBulletKilosDef> table;
        static System.Collections.Generic.HashSet<string> logged = new System.Collections.Generic.HashSet<string>();
        static HediffDef weightDef;
        static SoundDef hitSound;
        static bool hitSoundSearched;

        static MechFatteningBullets()
        {
            try
            {
                Harmony harmony = new Harmony("feedcorp.mechfatteningbullets");

                // 1) After a bullet hits something: add weight if it hit a pawn
                MethodInfo impact = AccessTools.Method(typeof(Bullet), "Impact");
                if (impact != null)
                    harmony.Patch(impact, postfix: new HarmonyMethod(typeof(MechFatteningBullets), nameof(ImpactPostfix)));
                else
                    Log.Warning("[Feed corporation] Bullet.Impact not found: mechanoid fattening bullets disabled.");

                // 2) Damage of such bullets becomes 0
                MethodInfo damageGetter = AccessTools.PropertyGetter(typeof(Projectile), "DamageAmount");
                if (damageGetter != null)
                    harmony.Patch(damageGetter, postfix: new HarmonyMethod(typeof(MechFatteningBullets), nameof(DamagePostfix)));
                else
                    Log.Warning("[Feed corporation] Projectile.DamageAmount not found: mechanoid bullets will still deal damage.");
            }
            catch (Exception e)
            {
                Log.Error("[Feed corporation] Mechanoid fattening bullets init failed: " + e);
            }
        }

        // Finds kilos/duration for the weapon that fired the bullet (weapon first, then the mechanoid/turret itself)
        static void LookupWeapon(Projectile p, ref float kilos, ref int duration)
        {
            try
            {
                if (table == null)
                {
                    table = new System.Collections.Generic.Dictionary<string, MechBulletKilosDef>();
                    foreach (MechBulletKilosDef d in DefDatabase<MechBulletKilosDef>.AllDefs)
                    {
                        if (!string.IsNullOrEmpty(d.weaponDefName))
                            table[d.weaponDefName] = d;
                    }
                }

                ThingDef weapon = equipmentDefField != null ? equipmentDefField.GetValue(p) as ThingDef : null;
                Thing launcher = launcherField != null ? launcherField.GetValue(p) as Thing : null;
                string weaponName = weapon != null ? weapon.defName : null;
                string launcherName = launcher != null && launcher.def != null ? launcher.def.defName : null;

                // Developer mode: print each weapon name once, so you know what to write in the XML list
                if (Prefs.DevMode)
                {
                    string key = weaponName + "|" + launcherName;
                    if (logged.Add(key))
                        Log.Message("[Feed corporation] Mechanoid fattening bullet fired. weapon='" + weaponName + "' shooter='" + launcherName + "'");
                }

                MechBulletKilosDef found;
                if (weaponName != null && table.TryGetValue(weaponName, out found))
                {
                    kilos = found.kilos;
                    duration = found.durationTicks;
                }
                else if (launcherName != null && table.TryGetValue(launcherName, out found))
                {
                    kilos = found.kilos;
                    duration = found.durationTicks;
                }
                else
                {
                    // Wildcard entries: weaponDefName ending with '*' matches every name that starts with that text
                    foreach (System.Collections.Generic.KeyValuePair<string, MechBulletKilosDef> pair in table)
                    {
                        if (!pair.Key.EndsWith("*"))
                            continue;
                        string prefix = pair.Key.Substring(0, pair.Key.Length - 1);
                        if ((weaponName != null && weaponName.StartsWith(prefix)) ||
                            (launcherName != null && launcherName.StartsWith(prefix)))
                        {
                            kilos = pair.Value.kilos;
                            duration = pair.Value.durationTicks;
                            break;
                        }
                    }
                }
            }
            catch { }
        }

        // ---- Which projectiles are affected ----
        static bool IsMechanoidFatteningShot(Projectile p)
        {
            try
            {
                if (FeedCorpMod.Settings == null || !FeedCorpMod.Settings.mechFatteningBullets)
                    return false;
                if (!(p is Bullet) || p.def == null || p.def.projectile == null)
                    return false;

                ProjectileProperties pp = p.def.projectile;

                // Only plain bullets: no lasers/beams, no explosions, no fire
                if (pp.damageDef != DamageDefOf.Bullet) return false;
                if (pp.explosionRadius > 0f) return false;
                if (pp.ai_IsIncendiary) return false;

                // Who fired it: a mechanoid, or a turret of the mechanoid faction
                Thing launcher = launcherField != null ? launcherField.GetValue(p) as Thing : null;
                if (launcher == null) return false;

                Pawn pawn = launcher as Pawn;
                if (pawn != null && pawn.RaceProps != null && pawn.RaceProps.IsMechanoid)
                    return true;

                if (launcher is Building_Turret && launcher.Faction == Faction.OfMechanoids)
                    return true;
            }
            catch { }
            return false;
        }

        // Damage = 0 for these bullets
        static void DamagePostfix(Projectile __instance, ref int __result)
        {
            if (IsMechanoidFatteningShot(__instance))
                __result = 0;
        }

        // Add weight when such a bullet hits a pawn
        static void ImpactPostfix(Bullet __instance, Thing __0)
        {
            try
            {
                Pawn victim = __0 as Pawn;
                if (victim == null || victim.Dead || !victim.RaceProps.Humanlike)
                    return;
                if (!IsMechanoidFatteningShot(__instance))
                    return;

                if (weightDef == null)
                    weightDef = DefDatabase<HediffDef>.GetNamedSilentFail("RimRound_Weight");
                if (weightDef == null || victim.health.hediffSet.GetFirstHediffOfDef(weightDef) == null)
                    return;

                FullnessAndDietStats_ThingComp comp = victim.GetComp<FullnessAndDietStats_ThingComp>();
                if (comp == null)
                    return;

                float kilos = KilosPerHit;
                int duration = DurationTicks;
                LookupWeapon(__instance, ref kilos, ref duration);

                comp.activeWeightGainRequests.Enqueue(new WeightGainRequest(kilos, Find.TickManager.TicksGame, duration, false, false));

                // Hit sound (SoundDef FC_FatteningHit from Defs/SoundDefs). If the def does not exist, no sound is played.
                if (!hitSoundSearched)
                {
                    hitSoundSearched = true;
                    hitSound = DefDatabase<SoundDef>.GetNamedSilentFail("FC_FatteningHit");
                }
                if (hitSound != null && victim.Spawned)
                    hitSound.PlayOneShot(new TargetInfo(victim.Position, victim.Map, false));
            }
            catch (Exception e)
            {
                Log.ErrorOnce("[Feed corporation] Mechanoid fattening bullet failed: " + e, 918377);
            }
        }
    }
}
