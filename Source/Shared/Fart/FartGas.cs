using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimRound.Comps;
using RimRound.Utilities;
using RimWorld;
using UnityEngine;
using Verse;

namespace ToxicRimRound
{
    // Brown gas that is drawn by the VANILLA gas renderer (the same animated smoke as the smoke launcher),
    // but it is our own gas: it has no vanilla smoke effects, only our "fart gas" hediff.
    // Same idea as the RimRound fattening gas.
    public class MapComp_FartGas : MapComponent
    {
        // Brown colour and transparency range of the gas (change freely)
        public static readonly Color GasColor = new Color(0.62f, 0.40f, 0.04f, 1f);
        public static readonly FloatRange AlphaRange = new FloatRange(0.6f, 0.95f);

        const int Step = 10;          // gas is updated every 10 ticks
        const int Dissipate = 1;      // density lost every DissipateEvery steps
        const int DissipateEvery = 16; // 1 density per 160 ticks: a full cell lasts about 40000 ticks (~11 minutes at normal speed). Bigger number = lasts longer
        const int MinDiffusion = 17;
        const float PoisonPerStep = 0.01f; // poison added every 30 ticks in the gas (was 0.04: now 4 times slower)

        byte[] density;
        HashSet<int> active = new HashSet<int>();

        public MapComp_FartGas(Map map) : base(map)
        {
            density = new byte[map.cellIndices.NumGridCells];
        }

        public bool AnyGasAt(IntVec3 c)
        {
            return c.InBounds(map) && density[map.cellIndices.CellToIndex(c)] > 0;
        }

        public byte DensityAt(IntVec3 c)
        {
            return c.InBounds(map) ? density[map.cellIndices.CellToIndex(c)] : (byte)0;
        }

        public Color ColorAt(IntVec3 c)
        {
            Color col = GasColor;
            col.a = AlphaRange.LerpThroughRange(DensityAt(c) / 255f);
            return col;
        }

        bool CanHold(IntVec3 c)
        {
            if (!c.InBounds(map)) return false;
            if (c.Filled(map))
            {
                Building_Door door = c.GetDoor(map);
                return door != null && door.Open;
            }
            return true;
        }

        public void AddGas(IntVec3 cell, int amount)
        {
            int remaining = amount;
            if (!CanHold(cell)) return;
            // fill the cell, the rest flows to nearby free cells
            map.floodFiller.FloodFill(cell, c => CanHold(c), c =>
            {
                int i = map.cellIndices.CellToIndex(c);
                int add = Mathf.Min(remaining, 255 - density[i]);
                if (add > 0)
                {
                    density[i] = (byte)(density[i] + add);
                    active.Add(i);
                    map.mapDrawer.MapMeshDirty(c, MapMeshFlagDefOf.Gas);
                    remaining -= add;
                }
                return remaining <= 0;
            }, 60, true, null);
        }

        public override void MapComponentTick()
        {
            if (active.Count == 0) return;
            int t = Find.TickManager.TicksGame;
            if (t % Step == 0) Update();
            if (t % 30 == 0) ApplyEffects();
        }

        void Update()
        {
            int w = map.Size.x;
            bool dissipateNow = (Find.TickManager.TicksGame / Step) % DissipateEvery == 0;
            List<int> cells = new List<int>(active);
            foreach (int i in cells)
            {
                IntVec3 c = CellIndicesUtility.IndexToCell(i, w);
                if (density[i] >= MinDiffusion)
                {
                    foreach (IntVec3 d in GenAdj.CardinalDirections)
                    {
                        IntVec3 n = c + d;
                        if (!CanHold(n)) continue;
                        int j = map.cellIndices.CellToIndex(n);
                        int diff = (density[i] - density[j]) / 2;
                        if (diff >= MinDiffusion)
                        {
                            density[i] = (byte)(density[i] - diff);
                            density[j] = (byte)(density[j] + diff);
                            active.Add(j);
                            map.mapDrawer.MapMeshDirty(n, MapMeshFlagDefOf.Gas);
                        }
                    }
                }
                if (dissipateNow)
                {
                    int left = density[i] - Dissipate;
                    density[i] = (byte)(left < 0 ? 0 : left);
                }
                if (density[i] == 0)
                {
                    active.Remove(i);
                    map.mapDrawer.MapMeshDirty(c, MapMeshFlagDefOf.Gas);
                }
            }
        }

        static StatDef toxRes, toxEnvRes;
        static bool statsLooked;

        // 0 = no protection, 1 = immune. Uses the vanilla toxic resistance stats (genes, apparel and hediffs of any mod
        // that changes them work automatically) and any worn gas mask / respirator (by its defName).
        public static float Protection(Pawn pawn)
        {
            if (!statsLooked)
            {
                statsLooked = true;
                toxRes = DefDatabase<StatDef>.GetNamedSilentFail("ToxicResistance");
                toxEnvRes = DefDatabase<StatDef>.GetNamedSilentFail("ToxicEnvironmentResistance");
            }
            float best = 0f;
            if (toxRes != null) best = Mathf.Max(best, pawn.GetStatValue(toxRes));
            if (toxEnvRes != null) best = Mathf.Max(best, pawn.GetStatValue(toxEnvRes));

            if (pawn.apparel != null)
            {
                foreach (Apparel a in pawn.apparel.WornApparel)
                {
                    string n = a.def.defName.ToLowerInvariant();
                    if (n.Contains("gasmask") || n.Contains("gas_mask") || n.Contains("respirator"))
                        return 1f;
                }
            }
            return Mathf.Clamp01(best);
        }

        // Only our effects: the debuff hediff and (optional) poison
        void ApplyEffects()
        {
            if (!FartUtility.Enabled) return;
            foreach (Pawn pawn in map.mapPawns.AllPawnsSpawned)
            {
                if (pawn.Dead || pawn.RaceProps == null || pawn.RaceProps.IsMechanoid) continue; // people, animals and bugs; not mechanoids
                if (!AnyGasAt(pawn.Position)) continue;
                if (FartUtility.IsFarting(pawn)) continue; // farters are immune and already have the debuffs

                float protection = Protection(pawn);
                if (protection >= 0.99f) continue; // fully protected

                FartUtility.AddOrRefresh(pawn, "FC_FartGas", 90);

                if (FartUtility.PoisonEnabled)
                {
                    HediffDef poison = DefDatabase<HediffDef>.GetNamedSilentFail("FC_FartPoison");
                    if (poison != null && pawn.health != null)
                    {
                        Hediff h = pawn.health.hediffSet.GetFirstHediffOfDef(poison) ?? pawn.health.AddHediff(poison);
                        if (h != null) h.Severity += PoisonPerStep * (1f - protection);
                    }
                }
            }
        }
    }

    // Hooks into the vanilla gas drawing
    [StaticConstructorOnStartup]
    public static class FartGasPatches
    {
        public static bool Ready;
        static readonly PropertyInfo MapProp = typeof(SectionLayer).GetProperty("Map", BindingFlags.NonPublic | BindingFlags.Instance);
        static readonly FieldInfo SectionField = typeof(SectionLayer).GetField("section", BindingFlags.NonPublic | BindingFlags.Instance);
        static readonly MethodInfo AddCellMI = typeof(SectionLayer_Gas).GetMethod("AddCell", BindingFlags.NonPublic | BindingFlags.Instance);

        static FartGasPatches()
        {
            try
            {
                if (MapProp == null || SectionField == null || AddCellMI == null)
                {
                    Log.Warning("[Feed corporation] Vanilla gas drawing was not found, fart gas will use the simple cloud.");
                    return;
                }
                Harmony harmony = new Harmony("feedcorp.fartgas");
                MethodInfo regen = AccessTools.Method(typeof(SectionLayer_Gas), "Regenerate");
                MethodInfo color = AccessTools.Method(typeof(SectionLayer_Gas), "ColorAt");
                if (regen == null || color == null)
                {
                    Log.Warning("[Feed corporation] Vanilla gas methods were not found, fart gas will use the simple cloud.");
                    return;
                }
                harmony.Patch(regen, postfix: new HarmonyMethod(typeof(FartGasPatches), nameof(RegeneratePostfix)));
                harmony.Patch(color, postfix: new HarmonyMethod(typeof(FartGasPatches), nameof(ColorPostfix)));
                Ready = true;
            }
            catch (System.Exception e)
            {
                Log.Warning("[Feed corporation] Fart gas patch failed, simple cloud is used: " + e.Message);
            }
        }

        // After the vanilla mesh is built, add our cells to it
        public static void RegeneratePostfix(SectionLayer_Gas __instance)
        {
            try
            {
                Map map = (Map)MapProp.GetValue(__instance, null);
                Section section = (Section)SectionField.GetValue(__instance);
                MapComp_FartGas comp = map?.GetComponent<MapComp_FartGas>();
                if (comp == null || section == null) return;

                LayerSubMesh subMesh = __instance.GetSubMesh(__instance.Mat);
                float altitude = AltitudeLayer.Gas.AltitudeFor();
                int num = section.botLeft.x;
                bool added = false;
                foreach (IntVec3 c in section.CellRect)
                {
                    if (comp.AnyGasAt(c) && !map.gasGrid.AnyGasAt(c))
                    {
                        AddCellMI.Invoke(__instance, new object[] { c, num, subMesh.verts.Count, subMesh, altitude });
                        added = true;
                    }
                    num++;
                }
                if (added) subMesh.FinalizeMesh(MeshParts.All);
            }
            catch (System.Exception e)
            {
                Log.ErrorOnce("[Feed corporation] Fart gas drawing error: " + e.Message, 7710231);
            }
        }

        public static void ColorPostfix(IntVec3 cell, SectionLayer_Gas __instance, ref Color __result)
        {
            try
            {
                Map map = (Map)MapProp.GetValue(__instance, null);
                MapComp_FartGas comp = map?.GetComponent<MapComp_FartGas>();
                if (comp != null && comp.AnyGasAt(cell) && !map.gasGrid.AnyGasAt(cell))
                    __result = comp.ColorAt(cell);
            }
            catch { }
        }
    }

    // Smell of the gas: disgusting (-4) for those who hate / dislike / are neutral about weight,
    // tasty (+4) for those who like weight and more. Farters do not smell their own gas.
    public class ThoughtWorker_FartSmell : ThoughtWorker
    {
        protected override ThoughtState CurrentStateInternal(Pawn p)
        {
            if (p == null || !p.Spawned || p.Map == null || p.RaceProps == null || !p.RaceProps.Humanlike) return false;
            if (!FartUtility.Enabled) return false;
            MapComp_FartGas gas = p.Map.GetComponent<MapComp_FartGas>();
            if (gas == null || !gas.AnyGasAt(p.Position)) return false;
            if (FartUtility.IsFarting(p)) return false;
            if (MapComp_FartGas.Protection(p) >= 0.99f) return false; // gas mask: no smell, no mood

            ThingComp_PawnAttitude comp = p.TryGetComp<ThingComp_PawnAttitude>();
            bool likes = comp != null && comp.weightOpinion >= WeightOpinion.Like;
            return ThoughtState.ActiveAtStage(likes ? 1 : 0);
        }
    }
}
