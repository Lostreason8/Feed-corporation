using System;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace ToxicRimRound
{
	// "Food monsters spare neutral pawns" setting.
	// While it is ON, a food monster in the manhunter state is hostile only to:
	//  - pawns of the player's faction (the colony),
	//  - pawns of factions that are hostile to the player (raiders and other enemies).
	// Everybody else (visitors, traders, neutral/allied factions, wild animals) is left alone.
	[StaticConstructorOnStartup]
	public static class MonsterTargetRule
	{
		static MonsterTargetRule()
		{
			try
			{
				Harmony harmony = new Harmony("feedcorp.monstertargets");
				int patched = 0;
				// Only MentalState_Manhunter is referenced directly; a permanent-manhunter subclass is looked up by name if the game has one.
				Type permanent = AccessTools.TypeByName("Verse.AI.MentalState_ManhunterPermanent");
				Type[] states = permanent != null && permanent != typeof(MentalState_Manhunter)
					? new Type[] { typeof(MentalState_Manhunter), permanent }
					: new Type[] { typeof(MentalState_Manhunter) };
				foreach (Type st in states)
				foreach (MethodInfo m in AccessTools.GetDeclaredMethods(st))
				{
					if (m.Name != "ForceHostileTo")
						continue;
					ParameterInfo[] ps = m.GetParameters();
					if (ps.Length != 1)
						continue;
					if (ps[0].ParameterType == typeof(Thing))
					{
						harmony.Patch(m, postfix: new HarmonyMethod(typeof(MonsterTargetRule), nameof(PostfixThing)));
						patched++;
					}
					else if (ps[0].ParameterType == typeof(Faction))
					{
						harmony.Patch(m, postfix: new HarmonyMethod(typeof(MonsterTargetRule), nameof(PostfixFaction)));
						patched++;
					}
				}
				if (patched == 0)
					Log.Warning("[Feed corporation] Manhunter hostility methods not found: monsters will attack everyone.");
			}
			catch (Exception e)
			{
				Log.Warning("[Feed corporation] Monster target patch failed: " + e.Message);
			}
		}

		static bool RuleOn
		{
			get { return FeedCorpMod.Settings == null || FeedCorpMod.Settings.monstersSpareNeutral; }
		}

		static bool IsFoodMonster(MentalState state)
		{
			return state != null && state.pawn != null && state.pawn.def.GetModExtension<FC_FeedingExtension>() != null;
		}

		// Used by the monster code (aggro check, feeding downed pawns) as well.
		public static bool IsValidTarget(Pawn p)
		{
			if (!RuleOn || p == null)
				return true;
			return IsValidFaction(p.Faction);
		}

		static bool IsValidFaction(Faction f)
		{
			if (f == null)
				return false;                       // wild animals, unowned pawns
			if (f.IsPlayer)
				return true;                        // the colony
			return f.HostileTo(Faction.OfPlayer);   // enemies
		}

		public static void PostfixThing(MentalState __instance, Thing t, ref bool __result)
		{
			if (!RuleOn || !IsFoodMonster(__instance))
				return;
			Pawn p = t as Pawn;
			if (p != null)
				__result = IsValidFaction(p.Faction);
		}

		public static void PostfixFaction(MentalState __instance, Faction f, ref bool __result)
		{
			if (!RuleOn || !IsFoodMonster(__instance))
				return;
			__result = IsValidFaction(f);
		}
	}
}
