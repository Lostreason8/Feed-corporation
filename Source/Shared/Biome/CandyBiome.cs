using System;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace ToxicRimRound
{
    // Определяет, где на карте мира появляется Candy land.
    // Меняй числа сверху: больше Threshold-окно = биом чаще.
    public class BiomeWorker_Candy : BiomeWorker
    {
        const float MinTemp = 15f;         // minimum temperature (°C): warm, like the jungle
        const float MaxTemp = 60f;         // maximum temperature (practically no limit)
        const float MinRain = 1200f;       // minimum rainfall (jungle is about 2000)
        const float Threshold = 0.2f;    // порог "волны": меньше число = биом чаще (-1 = везде в тёплом влажном поясе)
        const float Score = 45f;           // higher than the jungle score (about 28-45), so the Sweet land wins in warm wet areas

        public override float GetScore(BiomeDef biome, Tile tile, PlanetTile planetTile)
        {
            if (tile.WaterCovered) return -100f;
            if (tile.temperature < MinTemp || tile.temperature > MaxTemp) return 0f;
            if (tile.rainfall < MinRain) return 0f;
            // Плавная "волна" по температуре и осадкам даёт пятна биома без случайной "соли с перцем".
            double wave = Math.Sin(tile.temperature * 0.55 + tile.rainfall * 0.0045);
            if (wave < Threshold) return 0f;
            return Score;
        }
    }
}
