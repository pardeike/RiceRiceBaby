using HarmonyLib;
using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using UnityEngine;
using Verse;

namespace RiceRiceBaby
{
	[HarmonyPatch(typeof(FleckMaker), nameof(FleckMaker.ThrowMetaIcon))]
	static class MoteMaker_ThrowMetaIcon_Patch1
	{
		static bool Lovin(Pawn pawn)
		{
			var cell = pawn.Position;
			var map = pawn.Map;

			var soundDef = Rand.Chance(0.5f) ? Defs.mmmSound : Defs.achSound;
			if (pawn.gender == Gender.Male)
				soundDef = Defs.mmmSound;
			if (pawn.gender == Gender.Female)
				soundDef = Defs.achSound;

			var playDefaultSound = true;

			if (Rand.Chance(0.25f))
			{
				if (Rand.Chance(0.5f))
					soundDef.PlaySound(cell, map);

				FleckMaker.ThrowMetaIcon(cell, map, Defs.riceMote);
				Defs.riceSound.PlaySound(cell, map);
				return false;
			}
			else
			{
				if (pawn.gender == Gender.Male)
				{
					var bed = map.thingGrid.ThingAt<Building_Bed>(cell);
					if (bed != null && Rand.Chance(0.2f))
					{
						Defs.damageSound.PlaySound(cell, map);
						Throttled.Every(3, pawn, ThrottleType.breakingBed, () =>
						{
							Defs.breakSound.PlaySound(cell, map);
							var factor = RiceRiceBabyMain.Settings.riceForce;
							if (factor > 0)
							{
								var damageInfo = new DamageInfo(DamageDefOf.Crush, factor * Rand.Range(20f, 40f));
								_ = bed.TakeDamage(damageInfo);
							}
						});
						playDefaultSound = false;
					}
				}
			}

			if (playDefaultSound)
				Defs.bedSound.PlaySound(cell, map);

			return true;
		}

		static bool Mating(Pawn pawn)
		{
			var cell = pawn.Position;
			var map = pawn.Map;

			if (pawn.gender == Gender.Male)
			{
				var stop = false;
				Throttled.AfterIdle(10, pawn, ThrottleType.lastBreath, () =>
				{
					Defs.whisleSound.PlaySound(cell, map);
					FleckMaker.ThrowMetaIcon(cell, map, Defs.wantRiceMote);
					stop = true;
				});
				if (stop)
					return false;
			}
			else
			{
				if (Rand.Chance(0.1f))
				{
					Defs.achSound.PlaySound(cell, map);
					FleckMaker.ThrowMetaIcon(cell, map, Defs.wantRiceMote);
					return false;
				}
			}

			return true;
		}

		static bool Prefix(IntVec3 cell, Map map, FleckDef fleckDef)
		{
			if (RiceRiceBabyMain.Settings.lovin && fleckDef == FleckDefOf.Heart)
			{
				var pawn = map.thingGrid.ThingAt<Pawn>(cell);
				if (pawn == null || pawn.IsColonist == false)
					return true;

				if (pawn.CurJobDef == JobDefOf.Lovin)
					if (Lovin(pawn) == false)
						return false;

				if (pawn.CurJobDef == JobDefOf.Mate)
					if (Mating(pawn) == false)
						return false;
			}

			return true;
		}
	}

	static class LoveAnimation
	{
		static volatile float frameTicks;

		public static void UpdateFrame()
		{
			frameTicks = Tools.Ticker();
		}

		public static bool IsActive(Pawn pawn)
		{
			return RiceRiceBabyMain.Settings.lovin && Lovin.IsActive(pawn);
		}

		public static bool TryGetTransform(Pawn pawn, out LovinTransform transform)
		{
			transform = default;
			return RiceRiceBabyMain.Settings.lovin && Lovin.TryGetTransform(pawn, frameTicks, out transform);
		}
	}

	[HarmonyPatch(typeof(JobDriver_Lovin), "MakeNewToils")]
	static class JobDriver_Lovin_MakeNewToils_Patch
	{
		static void Postfix(JobDriver_Lovin __instance)
		{
			var bed = __instance.Bed;
			if (bed != null)
				Lovin.Prepare(__instance.pawn, __instance.Partner, bed.Rotation);
		}
	}

	[HarmonyPatch(typeof(DynamicDrawManager), nameof(DynamicDrawManager.DrawDynamicThings))]
	static class DynamicDrawManager_DrawDynamicThings_Patch
	{
		static void Prefix()
		{
			LoveAnimation.UpdateFrame();
		}
	}

	[HarmonyPatch(typeof(PawnRenderer), "ParallelGetPreRenderResults")]
	[HarmonyPatch(new[] { typeof(Vector3), typeof(Rot4?), typeof(bool), typeof(bool) })]
	static class PawnRenderer_ParallelGetPreRenderResults_Patch
	{
		static void Prefix(Pawn ___pawn, ref bool disableCache)
		{
			disableCache |= LoveAnimation.IsActive(___pawn);
		}

		static PawnDrawParms GetAnimatedDrawParms(PawnRenderer renderer, Vector3 rootLoc, float angle, Rot4 bodyFacing, RotDrawMode bodyDrawType, PawnRenderFlags flags)
		{
			var parms = renderer.GetDrawParms(rootLoc, angle, bodyFacing, bodyDrawType, flags);
			if (LoveAnimation.TryGetTransform(parms.pawn, out var transform))
			{
				parms.facing = transform.facing;
				parms.matrix = Matrix4x4.Translate(transform.offset) * parms.matrix * Matrix4x4.Rotate(Quaternion.AngleAxis(transform.angle, Vector3.up));
			}
			return parms;
		}

		static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
		{
			var argumentTypes = new[] { typeof(Vector3), typeof(float), typeof(Rot4), typeof(RotDrawMode), typeof(PawnRenderFlags) };
			var original = AccessTools.Method(typeof(PawnRenderer), "GetDrawParms", argumentTypes);
			var replacement = AccessTools.Method(typeof(PawnRenderer_ParallelGetPreRenderResults_Patch), nameof(GetAnimatedDrawParms));
			var result = instructions.ToList();
			var replacements = 0;
			foreach (var instruction in result)
			{
				if (instruction.Calls(original))
				{
					instruction.opcode = OpCodes.Call;
					instruction.operand = replacement;
					replacements++;
				}
			}
			var diagnostic = replacements == 1 ? null : $"expected one PawnRenderer.GetDrawParms call, found {replacements}";
			if (diagnostic != null)
				Log.Error($"Rice Rice Baby {diagnostic}");
			return result;
		}
	}

	[HarmonyPatch]
	static class FacialStuff_HarmonyPatch_PawnRenderer_Prefix_Patch
	{
		static bool Prepare()
		{
			return TargetMethod() != null;
		}

		static MethodBase TargetMethod()
		{
			return AccessTools.Method("FacialStuff.Harmony.HarmonyPatch_PawnRenderer:Prefix");
		}

		static void Prefix([HarmonyArgument(0)] PawnRenderer renderer, ref Rot4 headFacing)
		{
			var pawn = renderer.renderTree.pawn;
			if (LoveAnimation.TryGetTransform(pawn, out var transform))
				headFacing = transform.facing;
		}
	}

	[HarmonyPatch(typeof(MemoryThoughtHandler), nameof(MemoryThoughtHandler.TryGainMemory))]
	[HarmonyPatch(new Type[] { typeof(Thought_Memory), typeof(Pawn) })]
	static class MemoryThoughtHandler_TryGainMemory_Patch2
	{
		static void Postfix(Thought_Memory newThought, Pawn ___pawn)
		{
			if (newThought.def == ThoughtDefOf.GotSomeLovin)
			{
				Lovin.Done(___pawn);
				Throttled.ResetEvery(___pawn, ThrottleType.breakingBed);
			}

			// https://github.com/fluffy-mods/BirdsAndBees/blob/master/Defs/ThoughtDefs/Thoughts_Memory_Social.xml
			if (newThought.def.defName == "LovinPerformance")
			{
				if (newThought.CurStageIndex == 0) // terribly lovin
				{
					Defs.mehSound.PlaySound(___pawn);
					___pawn.interactions.StartSocialFight(newThought.otherPawn);
				}

				if (newThought.CurStageIndex == 3) // amazing lovin
				{
					var bed = ___pawn.CurrentBed();
					if (bed != null && bed.GetCurOccupantSlotIndex(___pawn) == 0)
					{
						var mote = (Mote)ThingMaker.MakeThing(Defs.amazingMote, null);
						_ = GenSpawn.Spawn(mote, ___pawn.Position, ___pawn.Map, WipeMode.Vanish);
						mote.exactPosition = bed.TrueCenter();

						Defs.riceEchoSound.PlaySound(___pawn);
						Find.CameraDriver.shaker.DoShake(4f);
					}
				}
			}
		}
	}

	[HarmonyPatch(typeof(Pawn_InteractionsTracker), nameof(Pawn_InteractionsTracker.TryInteractWith))]
	static class Pawn_InteractionsTracker_TryInteractWith_Patch
	{
		static void Postfix(InteractionDef intDef, Pawn ___pawn, bool __result)
		{
			if (__result == false || ___pawn.IsColonist == false)
				return;

			if (RiceRiceBabyMain.Settings.lovin)
				if ("RomanceAttempt".Contains(intDef.defName))
				{
					var soundDef = Rand.Chance(0.5f) ? Defs.mmmSound : Defs.achSound;
					if (___pawn.gender == Gender.Male)
						soundDef = Defs.mmmSound;
					if (___pawn.gender == Gender.Female)
						soundDef = Defs.achSound;
					soundDef.PlaySound(___pawn.Position, ___pawn.Map);
				}
		}
	}
}
