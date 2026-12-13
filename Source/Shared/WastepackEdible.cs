using System;
using RimWorld;
using Verse;

namespace ToxicRimRound
{
	// Switches waste packs between "edible" and "not edible" with the mod setting.
	// The XML patch FC_EdibleWastepack.xml gives the Wastepack its edible data (ingestible);
	// this class keeps that data and hides it while the setting is OFF.
	[StaticConstructorOnStartup]
	public static class WastepackEdible
	{
		static ThingDef def;
		static IngestibleProperties edibleData;

		static WastepackEdible()
		{
			try
			{
				def = DefDatabase<ThingDef>.GetNamedSilentFail("Wastepack");
				if (def == null)
					return;

				edibleData = def.ingestible;
				if (edibleData == null)
				{
					Log.Warning("[Feed corporation] Wastepack has no edible data: put FC_EdibleWastepack.xml into the Patches folder of the mod, otherwise the 'Edible waste packs' setting does nothing.");
					return;
				}
				Apply();
			}
			catch (Exception e)
			{
				Log.Warning("[Feed corporation] Edible waste pack setup failed: " + e.Message);
			}
		}

		public static bool Enabled
		{
			get { return FeedCorpMod.Settings != null && FeedCorpMod.Settings.edibleWastepack; }
		}

		public static void Apply()
		{
			if (def == null || edibleData == null)
				return;
			def.ingestible = Enabled ? edibleData : null;
		}
	}
}
