using HarmonyLib;
using RimWorld;
using System.Collections.Generic;
using System.Reflection;
using Verse;

namespace RiceRiceBaby
{
	[HarmonyPatch(typeof(Root_Play), nameof(Root_Play.Start))]
	static class Root_Play_Start_Patch
	{
		static void Prefix()
		{
			if (RiceRiceBabyMain.Settings.romancing == false)
				return;
			Tools.ManipulateDefs();
		}
	}

	[HarmonyPatch(typeof(LovePartnerRelationUtility), nameof(LovePartnerRelationUtility.GetLovinMtbHours))]
	static class LovePartnerRelationUtility_GetLovinMtbHours_Patch
	{
		static void Postfix(Pawn pawn, Pawn partner, ref float __result)
		{
			if (RiceRiceBabyMain.Settings.romancing == false)
				return;

			if (pawn.health.capacities.GetLevel(PawnCapacityDefOf.Consciousness) < 0.5f)
				return;
			if (pawn.health.hediffSet.PainTotal > 0.5f)
				return;

			if (partner.health.capacities.GetLevel(PawnCapacityDefOf.Consciousness) < 0.5f)
				return;
			if (partner.health.hediffSet.PainTotal > 0.5f)
				return;

			if (RiceRiceBabyMain.Settings.homosexuality == false && pawn.gender == partner.gender)
				return;

			if (Rand.Chance(RiceRiceBabyMain.Settings.riceLevel))
				__result = 0.1f;
		}
	}

	[HarmonyPatch(typeof(JobDriver_Lovin), nameof(JobDriver_Lovin.GenerateRandomMinTicksToNextLovin))]
	static class JobDriver_Lovin_GenerateRandomMinTicksToNextLovin_Patch
	{
		static void Postfix(ref int __result)
		{
			if (RiceRiceBabyMain.Settings.romancing == false)
				return;
			__result = (int)GenMath.LerpDoubleClamped(0f, 1f, 5000, 60, RiceRiceBabyMain.Settings.riceLevel);
		}
	}

	[HarmonyPatch(typeof(Pawn_InteractionsTracker), nameof(Pawn_InteractionsTracker.TryInteractRandomly))]
	static class GenCollection_TryInteractRandomly_Patch
	{
		static InteractionDef dummy = null;
		static readonly MethodInfo m_SelectRomanceAttempt = SymbolExtensions.GetMethodInfo(() => RomanceSelection.TryForceFromRandomInteraction(default, null, null, out dummy));
		static readonly FieldInfo fPawn = AccessTools.Field(typeof(Pawn_InteractionsTracker), nameof(Pawn_InteractionsTracker.pawn));
		static readonly MethodInfo m_TryInteractWith = AccessTools.Method(typeof(Pawn_InteractionsTracker), nameof(Pawn_InteractionsTracker.TryInteractWith));

		static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
		{
			var randomSelection = AccessTools.Method(typeof(GenCollection), nameof(GenCollection.TryRandomElementByWeight)).MakeGenericMethod(typeof(InteractionDef));
			if (RomanceTranspiler.TryInsert(instructions, randomSelection, fPawn, m_SelectRomanceAttempt, m_TryInteractWith, out var result, out var diagnostic) == false)
				Log.Error($"Rice Rice Baby {diagnostic}");
			return result;
		}
	}

	[HarmonyPatch(typeof(InteractionWorker_RomanceAttempt), nameof(InteractionWorker_RomanceAttempt.SuccessChance))]
	static class InteractionWorker_RomanceAttempt_SuccessChance_Patch
	{
		// https://github.com/rwpsychology/Psychology/blob/638698b6982931216a25465067b1e37034f842a3/Source/Psychology/Harmony/InteractionWorker_RomanceAttempt.cs#L194
		//
		[HarmonyPriority(-100)] // Psychology uses Priority.Last
		[HarmonyPostfix]
		static void Postfix(Pawn initiator, Pawn recipient, ref float __result)
		{
			if (RiceRiceBabyMain.Settings.romancing == false)
				return;
			if (initiator.IsColonist == false)
				return;
			if (recipient.IsColonist == false)
				return;

			if (RiceRiceBabyMain.Settings.homosexuality == false && initiator.gender == recipient.gender)
				return;

			var p1 = initiator.relations != null && LovePartnerRelationUtility.HasAnyLovePartner(initiator);
			var p2 = recipient.relations != null && LovePartnerRelationUtility.HasAnyLovePartner(recipient);

			if (p1 && p2)
				__result = RiceRiceBabyMain.Settings.cheatingLevel / 2f;
			else if (p1 || p2)
				__result = RiceRiceBabyMain.Settings.cheatingLevel;
			else
				__result = RiceRiceBabyMain.Settings.romanceLevel;
		}
	}
}
