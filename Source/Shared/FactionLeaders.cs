using System;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace ToxicRimRound
{
    // Our factions (Chefs, Farmers) could be created without a leader. When a save is loaded or a game starts,
    // a leader is generated for each of them that has none, so the "Faction leader is null" error disappears
    // even for old worlds.
    public class GameComponent_FactionLeaders : GameComponent
    {
        static readonly string[] OurFactions = { "FC_Chefs", "FC_Farmers" };

        public GameComponent_FactionLeaders(Game game) { }

        public override void FinalizeInit()
        {
            try
            {
                if (Find.FactionManager == null) return;
                MethodInfo gen = AccessTools.Method(typeof(Faction), "TryGenerateNewLeader");
                if (gen == null || gen.GetParameters().Length != 0) return;

                foreach (Faction f in Find.FactionManager.AllFactionsListForReading)
                {
                    if (f == null || f.def == null || Array.IndexOf(OurFactions, f.def.defName) < 0) continue;
                    if (f.leader != null) continue;
                    gen.Invoke(f, null);
                    Log.Message("[Feed corporation] Leader generated for faction " + f.Name + ": " + (f.leader != null ? f.leader.LabelShort : "failed"));
                }
            }
            catch (Exception e)
            {
                Log.Warning("[Feed corporation] Could not generate faction leaders: " + e.Message);
            }
        }
    }
}
