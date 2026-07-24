using HarmonyLib;
using RimBridgeServer.Sdk;
using RimWorld;
using System;
using System.Collections.Concurrent;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using Verse;

namespace RiceRiceBaby;

public sealed class RiceRiceBabyLovinProbeTools
{
	static readonly FieldInfo StateField = AccessTools.Field(typeof(Lovin), "state");
	static readonly FieldInfo FirstParticipantField = AccessTools.Field(typeof(Lovin), "p1");
	static readonly FieldInfo SecondParticipantField = AccessTools.Field(typeof(Lovin), "p2");

	[Tool(
		"ricericebaby/probe_current_lovin_render_state",
		Description = "Read the current paused or running lovin pair, bed slots, production participant order, facing pair, animation transforms, and effective head render matrices without changing game state.")]
	public static async Task<object> ProbeCurrentLovinRenderState(
		IRimBridgeContext ctx,
		CancellationToken cancellationToken,
		[ToolParameter(Description = "First named pawn to probe.", DefaultValue = "Hayhouse")] string firstPawnName = "Hayhouse",
		[ToolParameter(Description = "Second named pawn to probe.", DefaultValue = "Bubbles")] string secondPawnName = "Bubbles",
		[ToolParameter(Description = "Minimum x coordinate of the exact 2x2 bed rectangle.", DefaultValue = 144)] int bedX = 144,
		[ToolParameter(Description = "Minimum z coordinate of the exact 2x2 bed rectangle.", DefaultValue = 121)] int bedZ = 121)
	{
		if (ctx == null)
			return new { success = false, error = "RimBridge SDK context was not injected." };

		return await ctx.MainThread.InvokeAsync(
			() => Probe(firstPawnName, secondPawnName, bedX, bedZ),
			cancellationToken);
	}

	static object Probe(string firstPawnName, string secondPawnName, int bedX, int bedZ)
	{
		var map = Find.CurrentMap ?? throw new InvalidOperationException("No current map is loaded.");
		var first = FindPawn(map, firstPawnName);
		var second = FindPawn(map, secondPawnName);
		var bed = map.listerThings
			.ThingsInGroup(ThingRequestGroup.Bed)
			.OfType<Building_Bed>()
			.Single(candidate => BedMatches(candidate, bedX, bedZ));
		var state = StateField?.GetValue(null) as ConcurrentDictionary<Pawn, Lovin>;
		if (state == null || state.TryGetValue(first, out var lovin) == false)
			throw new InvalidOperationException("The named pawns do not have active Rice Rice Baby lovin state.");
		var animationFirst = FirstParticipantField?.GetValue(lovin) as Pawn;
		var animationSecond = SecondParticipantField?.GetValue(lovin) as Pawn;
		if (animationFirst == null || animationSecond == null)
			throw new InvalidOperationException("Could not resolve the production lovin participant order.");
		if (Lovin.TryGetPose(animationFirst, out var pose) == false
			|| RiceRiceBabyHeadAlphaDiagnostic.TryGetCurrentTransform(animationFirst, out var firstTransform) == false
			|| RiceRiceBabyHeadAlphaDiagnostic.TryGetCurrentTransform(animationSecond, out var secondTransform) == false)
			throw new InvalidOperationException("Could not resolve the active production lovin pose.");

		return new
		{
			success = true,
			paused = Find.TickManager.Paused,
			tick = Find.TickManager.TicksGame,
			bed = new
			{
				id = bed.ThingID,
				position = Cell(bed.Position),
				rotation = Direction(bed.Rotation),
				occupiedCells = bed.OccupiedRect().Cells.Select(Cell).ToArray(),
				firstNamedPawnSlot = bed.GetCurOccupantSlotIndex(first),
				secondNamedPawnSlot = bed.GetCurOccupantSlotIndex(second)
			},
			namedPawns = new[]
			{
				DescribePawn(first),
				DescribePawn(second)
			},
			pose = new
			{
				family = pose.onTop ? "on_top" : "side_by_side",
				bedRotation = Direction(pose.bedRotation),
				animationFirst = DescribeAnimationParticipant(animationFirst, bed, firstTransform),
				animationSecond = DescribeAnimationParticipant(animationSecond, bed, secondTransform)
			}
		};
	}

	static object DescribePawn(Pawn pawn)
	{
		return new
		{
			name = PawnName(pawn),
			id = pawn.ThingID,
			position = Cell(pawn.Position),
			rotation = Direction(pawn.Rotation),
			job = pawn.CurJobDef?.defName,
			jobTargetA = pawn.CurJob?.targetA.Thing?.ThingID,
			jobTargetB = pawn.CurJob?.targetB.Thing?.ThingID,
			driver = pawn.jobs?.curDriver?.GetType().FullName
		};
	}

	static object DescribeAnimationParticipant(
		Pawn pawn,
		Building_Bed bed,
		LovinTransform transform)
	{
		var hasHead = RiceRiceBabyHeadAlphaDiagnostic.TryGetHeadMatrix(pawn, out var matrix, out var nodeType);
		var angle = hasHead ? Mathf.Atan2(matrix.m02, matrix.m00) * Mathf.Rad2Deg : 0f;
		if (angle < 0f)
			angle += 360f;
		return new
		{
			name = PawnName(pawn),
			id = pawn.ThingID,
			bedSlot = bed.GetCurOccupantSlotIndex(pawn),
			position = Cell(pawn.Position),
			facing = Direction(transform.facing),
			animationOffset = Vector(transform.offset),
			animationAngle = transform.angle,
			head = hasHead ? new
			{
				nodeType,
				position = new
				{
					x = matrix.m03,
					y = matrix.m13,
					z = matrix.m23
				},
				angleDegrees = angle
			} : null
		};
	}

	static Pawn FindPawn(Map map, string name)
	{
		return map.mapPawns.AllPawnsSpawned.Single(pawn =>
			string.Equals(pawn.Name?.ToStringShort, name, StringComparison.OrdinalIgnoreCase)
			|| string.Equals(pawn.LabelShort, name, StringComparison.OrdinalIgnoreCase));
	}

	static bool BedMatches(Building_Bed bed, int bedX, int bedZ)
	{
		var cells = bed.OccupiedRect().Cells.ToList();
		return cells.Count == 4
			&& cells.All(cell => cell.x >= bedX && cell.x <= bedX + 1 && cell.z >= bedZ && cell.z <= bedZ + 1);
	}

	static object Cell(IntVec3 cell)
	{
		return new { cell.x, cell.z };
	}

	static object Vector(Vector3 value)
	{
		return new { value.x, value.y, value.z };
	}

	static string PawnName(Pawn pawn)
	{
		return pawn?.Name?.ToStringShort ?? pawn?.LabelShort ?? string.Empty;
	}

	static string Direction(Rot4 rotation)
	{
		if (rotation == Rot4.North)
			return "north";
		if (rotation == Rot4.East)
			return "east";
		if (rotation == Rot4.South)
			return "south";
		if (rotation == Rot4.West)
			return "west";
		return rotation.AsInt.ToString(CultureInfo.InvariantCulture);
	}
}
