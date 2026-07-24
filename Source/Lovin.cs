using System.Collections.Concurrent;
using UnityEngine;
using Verse;

namespace RiceRiceBaby
{
	public readonly struct LovinTransform
	{
		public readonly Vector3 offset;
		public readonly float angle;
		public readonly Rot4 facing;

		public LovinTransform(Vector3 offset, float angle, Rot4 facing)
		{
			this.offset = offset;
			this.angle = angle;
			this.facing = facing;
		}
	}

	public readonly struct LovinPose
	{
		public readonly bool onTop;
		public readonly Rot4 bedRotation;

		public LovinPose(bool onTop, Rot4 bedRotation)
		{
			this.onTop = onTop;
			this.bedRotation = bedRotation;
		}
	}

	public sealed class Lovin
	{
		static readonly ConcurrentDictionary<Pawn, Lovin> state = new ConcurrentDictionary<Pawn, Lovin>();
		static readonly Rot4[] directions = new[] { Rot4.East, Rot4.South, Rot4.West };

		readonly Pawn p1;
		readonly Pawn p2;
		readonly bool onTop;
		readonly Rot4 face0 = Rot4.South;
		readonly Rot4 face1 = Rot4.South;
		readonly Rot4 bedRotation;
		readonly bool flipped;

		Lovin(Pawn p1, Pawn p2, Rot4 bedRotation)
		{
			this.p1 = p1;
			this.p2 = p2;
			this.bedRotation = bedRotation;
			flipped = bedRotation.AsInt < 2;
			onTop = Rand.Bool;
			if (onTop)
			{
				var n = Rand.Range(0, 2);
				if (n == 0)
				{
					face0 = Rot4.North;
					face1 = Rot4.Random;
				}
				else
				{
					face0 = Rot4.Random;
					face1 = Rot4.North;
				}
			}
			else
			{
				while (true)
				{
					face0 = directions[Rand.Range(0, 3)];
					face1 = directions[Rand.Range(0, 3)];
					if (flipped == false && (face0 == Rot4.East || face1 == Rot4.West))
						break;
					if (flipped && (face0 == Rot4.West || face1 == Rot4.East))
						break;
				}
			}
		}

		public static void Prepare(Pawn p1, Pawn p2, Rot4 bedRotation)
		{
			if (p1 == null || p2 == null)
				return;

			Done(p1);
			Done(p2);
			var lovin = new Lovin(p1, p2, bedRotation);
			state.TryAdd(p1, lovin);
			state.TryAdd(p2, lovin);
		}

		public static bool IsActive(Pawn pawn)
		{
			return pawn != null && pawn.CurJobDef == RimWorld.JobDefOf.Lovin && state.ContainsKey(pawn);
		}

		public static bool TryGetTransform(Pawn pawn, float ticks, out LovinTransform transform)
		{
			transform = default;
			if (pawn == null || pawn.CurJobDef != RimWorld.JobDefOf.Lovin || state.TryGetValue(pawn, out var lovin) == false)
				return false;

			var participantIdx = pawn == lovin.p1 ? 0 : pawn == lovin.p2 ? 1 : -1;
			if (participantIdx < 0)
				return false;
			if (!(lovin.p1.jobs.curDriver is RimWorld.JobDriver_Lovin driver1) || !(lovin.p2.jobs.curDriver is RimWorld.JobDriver_Lovin driver2))
				return false;

			var bed = RimWorld.RestUtility.CurrentBed(pawn);
			if (bed == null)
				return false;
			var slot = bed.GetCurOccupantSlotIndex(pawn);
			if (slot != 0 && slot != 1)
				return false;
			var positionIdx = lovin.flipped ? 1 - slot : slot;

			var ticksLeft = Mathf.Min(driver1.ticksLeft, driver2.ticksLeft);
			var hashOffset = pawn.GetHashCode() % 1000 - 500;
			var speed = GenMath.LerpDoubleClamped(0f, 3000f, 3f, 0f, ticksLeft + hashOffset);
			var longHump = (pawn.gender == Gender.Male ? 1 / 25f : 1 / 45f) * Mathf.Sin(ticks * speed);
			var sway = (float)System.Math.Sin(ticks * (speed + hashOffset / 10f)) / 50f;

			var longSide = lovin.bedRotation.FacingCell.ToVector3();
			var shortSide = lovin.bedRotation.Rotated(RotationDirection.Clockwise).FacingCell.ToVector3();
			var offset = longSide * longHump;
			float angle;
			if (lovin.onTop)
			{
				var shortHump = positionIdx == 0 ? -0.45f : 0.45f;
				if (lovin.flipped)
					shortHump *= -1;
				offset += shortSide * shortHump;
				if (slot == 0)
					offset += new Vector3(0f, 0.01f, 0f);
				angle = (float)System.Math.Sin(ticks * 10f) * 3f;
			}
			else
			{
				var shortHump = positionIdx == 0 ? -0.2f - sway : 0.2f + sway;
				if (lovin.flipped)
					shortHump *= -1;
				offset += shortSide * shortHump;
				angle = (float)System.Math.Sin(ticks * 50f) * 2f;
			}

			transform = new LovinTransform(offset, angle, slot == 0 ? lovin.face0 : lovin.face1);
			return true;
		}

		public static bool TryGetPose(Pawn pawn, out LovinPose pose)
		{
			pose = default;
			if (pawn == null || state.TryGetValue(pawn, out var lovin) == false)
				return false;
			pose = new LovinPose(lovin.onTop, lovin.bedRotation);
			return true;
		}

		public static void Done(Pawn pawn)
		{
			if (pawn != null && state.TryRemove(pawn, out var lovin))
			{
				state.TryRemove(lovin.p1, out _);
				state.TryRemove(lovin.p2, out _);
			}
		}
	}
}
