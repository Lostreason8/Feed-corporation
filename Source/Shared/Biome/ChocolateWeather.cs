using System;
using RimRound.Comps;
using RimWorld;
using Verse;

namespace ToxicRimRound
{
    // Шоколадный дождь и туман постепенно откармливают пешек под открытым небом.
    public class MapComponent_ChocolateWeather : MapComponent
    {
        // ---- Настройки ----
        const int IntervalTicks = 1250;     // 1250 тиков = полчаса игрового времени
        const float RainKg = 0.25f;         // кг за интервал под шоколадным дождём
        const float FogKg = 0.125f;         // кг за интервал в шоколадном тумане
        const float FoggyRainKg = 0.3f;     // шоколадный дождь с туманом
        const float StormKg = 0.4f;         // шоколадная гроза (ливень)

        // Сколько литров добавляется в желудок за интервал (те же полчаса)
        const float RainFull = 0.2f;        // шоколадный дождь
        const float FogFull = 0.1f;         // шоколадный туман
        const float FoggyRainFull = 0.24f;  // шоколадный дождь с туманом
        const float StormFull = 0.32f;      // шоколадная гроза (ливень)

        public MapComponent_ChocolateWeather(Map map) : base(map) { }

        public override void MapComponentTick()
        {
            base.MapComponentTick();
            int now = Find.TickManager.TicksGame;
            if (now % IntervalTicks != 0) return;

            try
            {
                WeatherDef w = map.weatherManager != null ? map.weatherManager.curWeather : null;
                if (w == null) return;
                float kg, full;
                if (w.defName == "FC_ChocolateRain") { kg = RainKg; full = RainFull; }
                else if (w.defName == "FC_ChocolateFog") { kg = FogKg; full = FogFull; }
                else if (w.defName == "FC_ChocolateFoggyRain") { kg = FoggyRainKg; full = FoggyRainFull; }
                else if (w.defName == "FC_ChocolateThunderstorm") { kg = StormKg; full = StormFull; }
                else return;

                foreach (Pawn p in map.mapPawns.AllPawnsSpawned)
                {
                    if (p.Dead || !p.Spawned) continue;
                    // колонисты, их гости, заключённые и рабы
                    bool ours = p.Faction == Faction.OfPlayer || p.IsPrisonerOfColony || p.IsSlaveOfColony || p.HostFaction == Faction.OfPlayer;
                    if (!ours) continue;
                    if (p.Position.Roofed(map)) continue;   // под крышей не откармливает
                    FullnessAndDietStats_ThingComp comp = p.GetComp<FullnessAndDietStats_ThingComp>();
                    if (comp == null) continue;
                    // наполнение желудка (так же, как делает RimRound при еде), не выше жёсткого предела
                    float room = comp.HardLimit - comp.CurrentFullness;
                    float add = full < room ? full : room;
                    if (add > 0f)
                    {
                        comp.UpdateRatio(add, 1f);
                        comp.CurrentFullness += add;
                    }
                    comp.activeWeightGainRequests.Enqueue(new WeightGainRequest(kg, now, 0, false, false));
                }
            }
            catch (Exception e)
            {
                Log.ErrorOnce("[Feed corporation] Ошибка шоколадной погоды: " + e, 918301);
            }
        }
    }
}
