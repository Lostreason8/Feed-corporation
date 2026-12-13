using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI.Group;

namespace ToxicRimRound
{
    // Siege raids: every artillery shell that raiders receive (drop pods) or load into their mortars
    // becomes RimRound's fat gas shell. Can be switched on/off in the mod settings (off = vanilla shells).
    [StaticConstructorOnStartup]
    public static class SiegeFatGasShells
    {
        // RimRound fat gas shell ITEM ("flab shell")
        const string FatGasShellName = "RREW_Shell_FatGas";

        static ThingDef fatGasShell;
        static bool searched;

        static SiegeFatGasShells()
        {
            try
            {
                Harmony harmony = new Harmony("feedcorp.siegefatgasshells");

                // 1) Shells dropped in pods: patch every overload of DropPodUtility.DropThingsNear
                int patched = 0;
                foreach (MethodInfo m in AccessTools.GetDeclaredMethods(typeof(DropPodUtility)))
                {
                    if (m.Name != "DropThingsNear")
                        continue;
                    harmony.Patch(m, prefix: new HarmonyMethod(typeof(SiegeFatGasShells), nameof(DropPrefix)));
                    patched++;
                }
                if (patched == 0)
                    Log.Warning("[Feed corporation] DropPodUtility.DropThingsNear not found: siege shells are not replaced in drop pods.");

                // 2) Shells loaded into a mortar (safety net)
                MethodInfo load = AccessTools.Method(typeof(CompChangeableProjectile), "LoadShell");
                if (load != null)
                    harmony.Patch(load, prefix: new HarmonyMethod(typeof(SiegeFatGasShells), nameof(LoadPrefix)));
                else
                    Log.Warning("[Feed corporation] CompChangeableProjectile.LoadShell not found: shells loaded into mortars are not replaced.");
            }
            catch (Exception e)
            {
                Log.Error("[Feed corporation] Siege fat gas shells init failed: " + e);
            }
        }

        // Finds the RimRound fat gas shell item once
        static ThingDef FatGasShell()
        {
            if (!searched)
            {
                searched = true;
                fatGasShell = DefDatabase<ThingDef>.GetNamedSilentFail(FatGasShellName);
                if (fatGasShell == null)
                {
                    foreach (ThingDef d in DefDatabase<ThingDef>.AllDefs)
                    {
                        if (d.projectileWhenLoaded != null && d.defName.Contains("FatGas"))
                        {
                            fatGasShell = d;
                            break;
                        }
                    }
                }
                if (fatGasShell == null)
                    Log.Warning("[Feed corporation] RimRound fat gas shell item not found: siege raids keep vanilla shells.");
                else
                    Log.Message("[Feed corporation] Siege raids use fat gas shell: " + fatGasShell.defName);
            }
            return fatGasShell;
        }

        static bool Enabled()
        {
            return FeedCorpMod.Settings != null && FeedCorpMod.Settings.siegeFatGasShells;
        }

        // Is a siege going on at this map right now?
        static bool SiegeActive(Map map)
        {
            if (map == null || map.lordManager == null)
                return false;
            foreach (Lord lord in map.lordManager.lords)
            {
                if (lord.LordJob is LordJob_Siege)
                    return true;
            }
            return false;
        }

        static bool IsArtilleryShell(ThingDef def)
        {
            return def != null && def.projectileWhenLoaded != null;
        }

        // DropThingsNear(..., Map map, IEnumerable<Thing> things, ...): swap shells for fat gas shells during a siege
        static void DropPrefix(object[] __args)
        {
            try
            {
                if (!Enabled())
                    return;

                Map map = null;
                int thingsIndex = -1;
                for (int i = 0; i < __args.Length; i++)
                {
                    if (__args[i] is Map) map = (Map)__args[i];
                    else if (thingsIndex < 0 && __args[i] is IEnumerable<Thing>) thingsIndex = i;
                }
                if (thingsIndex < 0 || !SiegeActive(map))
                    return;

                ThingDef gas = FatGasShell();
                if (gas == null)
                    return;

                List<Thing> result = new List<Thing>();
                bool changed = false;
                foreach (Thing t in (IEnumerable<Thing>)__args[thingsIndex])
                {
                    if (t != null && IsArtilleryShell(t.def) && t.def != gas)
                    {
                        Thing replacement = ThingMaker.MakeThing(gas);
                        replacement.stackCount = Math.Min(t.stackCount, gas.stackLimit);
                        result.Add(replacement);
                        if (!t.Destroyed)
                            t.Destroy();
                        changed = true;
                    }
                    else
                        result.Add(t);
                }
                if (changed)
                    __args[thingsIndex] = result;
            }
            catch (Exception e)
            {
                Log.ErrorOnce("[Feed corporation] Siege shell drop swap failed: " + e, 918391);
            }
        }

        // LoadShell(ThingDef shell, int count): enemy mortars get fat gas shells during a siege
        static void LoadPrefix(CompChangeableProjectile __instance, object[] __args)
        {
            try
            {
                if (!Enabled() || __args.Length == 0)
                    return;

                ThingDef shell = __args[0] as ThingDef;
                if (!IsArtilleryShell(shell))
                    return;

                Thing turret = __instance.parent;
                if (turret == null || turret.Faction == null || turret.Faction == Faction.OfPlayer || !turret.Faction.HostileTo(Faction.OfPlayer))
                    return;
                if (!SiegeActive(turret.MapHeld))
                    return;

                ThingDef gas = FatGasShell();
                if (gas != null && shell != gas)
                    __args[0] = gas;
            }
            catch (Exception e)
            {
                Log.ErrorOnce("[Feed corporation] Siege shell load swap failed: " + e, 918392);
            }
        }
    }
}
