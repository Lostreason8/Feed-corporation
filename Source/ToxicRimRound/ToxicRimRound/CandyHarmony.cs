using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace ToxicRimRound
{
    // Привязывает сахарную породу к биому Candy land:
    // в Candy land горы только сахарные, в остальных биомах сахарной породы нет.
    [StaticConstructorOnStartup]
    public static class CandyHarmony
    {
        const string RockDefName = "FC_SugarRock";
        const string BiomeDefName = "FC_CandyLand";

        static CandyHarmony()
        {
            try
            {
                Harmony harmony = new Harmony("jucorx.feedcorp.candy");
                MethodInfo target = AccessTools.Method(typeof(World), "NaturalRockTypesIn");
                if (target == null)
                {
                    Log.Error("[Feed corporation] Method not found World.NaturalRockTypesIn, Sugar rock is not tied to a biome.");
                    return;
                }
                harmony.Patch(target, postfix: new HarmonyMethod(typeof(CandyHarmony), nameof(Postfix)));

                // Каменистый грунт (гравий) у подножия гор -> розовый сахар (только в Candy land)
                MethodInfo terrainFrom = AccessTools.Method(typeof(GenStep_Terrain), "TerrainFrom");
                if (terrainFrom == null)
                    Log.Error("[Feed corporation] Method not found GenStep_Terrain.TerrainFrom, gravel not replaced.");
                else
                    harmony.Patch(terrainFrom, postfix: new HarmonyMethod(typeof(CandyHarmony), nameof(TerrainPostfix)));

                // Надёжный способ: после генерации поверхности заменяем весь гравий на карте Candy land.
                MethodInfo genTerrain = AccessTools.Method(typeof(GenStep_Terrain), "Generate");
                if (genTerrain == null)
                    Log.Error("[Feed corporation] Method not found GenStep_Terrain.Generate.");
                else
                    harmony.Patch(genTerrain, postfix: new HarmonyMethod(typeof(CandyHarmony), nameof(GeneratePostfix)));

                // Гравий может появляться и на более поздних этапах, поэтому проверяем ещё и после горных пород и в самом конце создания карты.
                MethodInfo genRocks = AccessTools.Method(typeof(GenStep_RocksFromGrid), "Generate");
                if (genRocks != null)
                    harmony.Patch(genRocks, postfix: new HarmonyMethod(typeof(CandyHarmony), nameof(GeneratePostfix)));
                MethodInfo genMap = AccessTools.Method(typeof(MapGenerator), "GenerateMap");
                if (genMap != null)
                    harmony.Patch(genMap, postfix: new HarmonyMethod(typeof(CandyHarmony), nameof(MapPostfix)));
                else
                    Log.Warning("[Feed corporation] Not found MapGenerator.GenerateMap (gravel replacement at the end of generation is disabled).");
            }
            catch (Exception e)
            {
                Log.Error("[Feed corporation] Harmony error: " + e);
            }
        }

        static TerrainDef pinkSugar;

        public static void GeneratePostfix(object[] __args)
        {
            Map map = null;
            foreach (object a in __args) { map = a as Map; if (map != null) break; }
            ReplaceGravel(map);
        }

        public static void MapPostfix(ref Map __result)
        {
            ReplaceGravel(__result);
        }

        // Заменяет весь гравий на карте Candy land розовым сахаром.
        static void ReplaceGravel(Map map)
        {
            try
            {
                if (map == null || map.Biome == null || map.Biome.defName != BiomeDefName) return;
                if (pinkSugar == null) pinkSugar = DefDatabase<TerrainDef>.GetNamedSilentFail("FC_PinkSugar");
                if (pinkSugar == null) return;
                int count = 0;
                foreach (IntVec3 c in map.AllCells)
                {
                    if (map.terrainGrid.TerrainAt(c) == TerrainDefOf.Gravel)
                    {
                        map.terrainGrid.SetTerrain(c, pinkSugar);
                        count++;
                    }
                }
                if (Prefs.DevMode) Log.Message("[Feed corporation] Gravel replaced with pink sugar: " + count + " cells.");
            }
            catch (Exception e)
            {
                Log.ErrorOnce("[Feed corporation] Gravel replacement error: " + e, 918275);
            }
        }

        // __args = все аргументы оригинального метода (ищем среди них карту)
        public static void TerrainPostfix(object[] __args, ref TerrainDef __result)
        {
            try
            {
                if (__result != TerrainDefOf.Gravel) return;
                Map map = null;
                foreach (object a in __args) { map = a as Map; if (map != null) break; }
                if (map == null || map.Biome == null || map.Biome.defName != BiomeDefName) return;
                if (pinkSugar == null) pinkSugar = DefDatabase<TerrainDef>.GetNamedSilentFail("FC_PinkSugar");
                if (pinkSugar != null) __result = pinkSugar;
            }
            catch (Exception e)
            {
                Log.ErrorOnce("[Feed corporation] Gravel replacement error: " + e, 918274);
            }
        }

        // __0 = аргумент "тайл" (int или PlanetTile, зависит от версии игры)
        public static void Postfix(object __0, ref IEnumerable<ThingDef> __result)
        {
            try
            {
                if (__result == null) return;
                BiomeDef biome = BiomeOf(__0);
                bool candy = biome != null && biome.defName == BiomeDefName;
                if (candy)
                {
                    ThingDef sugar = DefDatabase<ThingDef>.GetNamedSilentFail(RockDefName);
                    if (sugar != null) __result = new List<ThingDef> { sugar };
                }
                else
                {
                    List<ThingDef> filtered = __result.Where(d => d.defName != RockDefName).ToList();
                    if (filtered.Count > 0) __result = filtered;
                }
            }
            catch (Exception e)
            {
                Log.ErrorOnce("[Feed corporation] Breed selection error: " + e, 918273);
            }
        }

        // Достаёт биом тайла через рефлексию, чтобы код не зависел от версии игры.
        static BiomeDef BiomeOf(object tileArg)
        {
            if (tileArg == null) return null;
            WorldGrid grid = Find.WorldGrid;
            PropertyInfo indexer = grid.GetType().GetProperty("Item", new[] { tileArg.GetType() });
            if (indexer == null) return null;
            object tile = indexer.GetValue(grid, new[] { tileArg });
            if (tile == null) return null;
            Type t = tile.GetType();
            foreach (string name in new[] { "PrimaryBiome", "biome" })
            {
                PropertyInfo p = t.GetProperty(name, BindingFlags.Public | BindingFlags.Instance);
                if (p != null && typeof(BiomeDef).IsAssignableFrom(p.PropertyType)) return (BiomeDef)p.GetValue(tile, null);
                FieldInfo f = t.GetField(name, BindingFlags.Public | BindingFlags.Instance);
                if (f != null && typeof(BiomeDef).IsAssignableFrom(f.FieldType)) return (BiomeDef)f.GetValue(tile);
            }
            return null;
        }
    }
}