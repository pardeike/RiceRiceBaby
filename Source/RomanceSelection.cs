using RimWorld;
using System.Collections.Generic;
using System.Linq;
using Verse;

namespace RiceRiceBaby
{
	public static class RomanceSelection
	{
		public static bool TryForceFromRandomInteraction(
			List<InteractionDef> defs,
			Pawn initiator,
			Pawn recipient,
			out InteractionDef result)
		{
			return TryForce(defs, initiator, recipient, out result);
		}

		public static bool TryForce(
			List<InteractionDef> defs,
			Pawn initiator,
			Pawn recipient,
			out InteractionDef result)
		{
			result = null;

			if (RiceRiceBabyMain.Settings.romancing == false)
				return false;

			if (RiceRiceBabyMain.Settings.homosexuality == false && initiator.gender == recipient.gender)
				return false;

			if (defs.Any(def => def == InteractionDefOf.RomanceAttempt) == false)
				return false;

			if (initiator.IsColonist == false || recipient.IsColonist == false)
				return false;

			if (LovePartnerRelationUtility.LovePartnerRelationExists(initiator, recipient))
				return false;

			var p1 = LovePartnerRelationUtility.HasAnyLovePartner(initiator);
			var p2 = LovePartnerRelationUtility.HasAnyLovePartner(recipient);
			var chance = (p1 || p2)
				? RiceRiceBabyMain.Settings.cheatingLevel
				: RiceRiceBabyMain.Settings.romanceLevel;
			if (Rand.Chance(chance) == false)
				return false;

			var romanceAttempt = InteractionDefOf.RomanceAttempt;
			if (initiator.interactions.TryInteractWith(recipient, romanceAttempt) == false)
				return false;

			result = romanceAttempt;
			Pawn_InteractionsTracker.workingList.Clear();
			return true;
		}
	}
}
