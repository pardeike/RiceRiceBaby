using HarmonyLib;
using RimBridgeServer.Sdk;
using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using Verse;
using Verse.AI;

namespace RiceRiceBaby;

public sealed class RiceRiceBabyBridgeTools
{
	const string ProductionHarmonyId = "net.pardeike.rimworld.mod.ricericebaby";

	sealed class LovinFixture
	{
		public Building_Bed bed;
		public Pawn first;
		public Pawn second;
		public bool activeBeforePrepare;
	}

	sealed class LovinContractResult
	{
		public bool success;
		public bool activeBeforePrepare;
		public bool firstActiveAfterPrepare;
		public bool secondActiveAfterPrepare;
		public bool firstTransformAvailable;
		public bool secondTransformAvailable;
		public bool transformsFinite;
		public bool firstActiveAfterDone;
		public bool secondActiveAfterDone;
		public object firstTransform;
		public object secondTransform;
	}

	sealed class RomanceContractResult
	{
		public bool success;
		public bool forcedInteractionRan;
		public string forcedInteraction;
		public bool ordinaryInteractionRan;
		public bool nonRomanceDeclined;
		public bool nonRomanceListPreserved;
		public string[] nonRomanceDefs;
		public string specialInteractionDef;
		public bool productionTranspilerInstalled;
		public bool patchedRandomInteractionResult;
		public int patchedRandomInteractionAttempts;
	}

	sealed class ProductionPatchState
	{
		public bool romanceTranspilerInstalled;
		public bool rendererTranspilerInstalled;
	}

	sealed class RenderEvidence
	{
		public bool complete;
		public object first;
		public object second;
	}

	sealed class RenderFixture
	{
		public Building_Bed bed;
		public Pawn first;
		public Pawn second;
		public IntVec3 cell;
		public Rot4 rotation;
		public bool onTop;
		public string firstBody;
		public string firstHead;
		public string secondBody;
		public string secondHead;
	}

	[Tool("ricericebaby/get_status", Description = "Read the live Rice Rice Baby configuration and a compact current-map state without changing the game.")]
	public static object GetStatus()
	{
		var settings = RiceRiceBabyMain.Settings;
		var map = Find.CurrentMap;
		var selectedPawn = Current.ProgramState == ProgramState.Playing
			? Find.Selector?.SingleSelectedThing as Pawn
			: null;
		var spawnedPawns = map?.mapPawns?.AllPawnsSpawned;

		return new
		{
			success = settings != null,
			modVersion = typeof(RiceRiceBabyMain).Assembly.GetName().Version?.ToString(),
			currentMap = map == null ? null : new
			{
				id = map.uniqueID,
				name = map.info?.parent?.LabelCap,
				size = new { x = map.Size.x, z = map.Size.z },
				spawnedPawnCount = spawnedPawns?.Count ?? 0,
				lovinPawnCount = spawnedPawns?.Count(pawn => pawn.CurJobDef == JobDefOf.Lovin) ?? 0
			},
			selectedPawn = selectedPawn == null ? null : new
			{
				id = selectedPawn.ThingID,
				name = selectedPawn.Name?.ToStringShort ?? selectedPawn.LabelShort,
				job = selectedPawn.CurJobDef?.defName,
				isLovin = selectedPawn.CurJobDef == JobDefOf.Lovin
			},
			settings = settings == null ? null : new
			{
				settings.whipAchtungForce,
				settings.lovin,
				settings.profanity,
				settings.swearing,
				settings.death,
				settings.homosexuality,
				settings.romancing,
				settings.romanceLevel,
				settings.cheatingLevel,
				settings.riceLevel,
				settings.riceForce
			}
		};
	}

	[Tool(
		"ricericebaby/test_ingest_chew_contract",
		Description = "Reproduce the Snowhare chew-toil shape from rice-test and invoke Rice Rice Baby's pre-tick action while vanilla tickAction is null.",
		ResultDescription = "Confirms the null vanilla tick delegate is preserved and the added pre-tick action executes without a NullReferenceException.")]
	public static object TestIngestChewContract(
		[ToolParameter(Description = "Pawn label from the loaded rice-test save.", DefaultValue = "Snowhare")] string pawnName = "Snowhare",
		[ToolParameter(Description = "Exact thing ID number from the original error's Snowhare11415 label.", DefaultValue = 11415)] int thingIdNumber = 11415)
	{
		var map = Find.CurrentMap ?? throw new InvalidOperationException("No current map is loaded.");
		var matches = map.mapPawns.AllPawnsSpawned
			.Where(pawn =>
				(string.Equals(pawn.Name?.ToStringShort, pawnName, StringComparison.OrdinalIgnoreCase)
					|| string.Equals(pawn.LabelShort, pawnName, StringComparison.OrdinalIgnoreCase))
				&& (thingIdNumber <= 0 || pawn.thingIDNumber == thingIdNumber))
			.ToList();
		if (matches.Count != 1)
			throw new InvalidOperationException($"Expected exactly one spawned pawn labeled '{pawnName}' with thing ID number {thingIdNumber}; found {matches.Count}.");

		var settings = RiceRiceBabyMain.Settings ?? throw new InvalidOperationException("Rice Rice Baby settings are unavailable.");
		var previousProfanity = settings.profanity;
		Toil toil = null;
		try
		{
			settings.profanity = true;
			toil = Toils_Ingest.ChewIngestible(matches[0], 1f, TargetIndex.A);
			if (toil == null)
				throw new InvalidOperationException("Toils_Ingest.ChewIngestible returned null.");

			var vanillaTickActionWasNull = toil.tickAction == null;
			var preTickActionCount = toil.preTickActions?.Count ?? 0;
			var addedPreTickAction = toil.preTickActions?.LastOrDefault();
			var addedActionType = addedPreTickAction?.Method.DeclaringType?.FullName ?? string.Empty;
			var isRiceRiceBabyAction = addedActionType.Contains("Toils_Ingest_ChewIngestible_Patch");
			toil.actor = null;
			addedPreTickAction?.Invoke();

			return new
			{
				success = vanillaTickActionWasNull
					&& preTickActionCount > 0
					&& addedPreTickAction != null
					&& isRiceRiceBabyAction
					&& toil.tickAction == null,
				pawn = new
				{
					name = matches[0].Name?.ToStringShort ?? matches[0].LabelShort,
					id = matches[0].ThingID
				},
				vanillaTickActionWasNull,
				preTickActionCount,
				addedActionType,
				isRiceRiceBabyAction,
				tickActionRemainedNull = toil.tickAction == null,
				preTickActionsExecuted = addedPreTickAction == null ? 0 : 1
			};
		}
		finally
		{
			settings.profanity = previousProfanity;
			toil?.Clear();
		}
	}

	[Tool(
		"ricericebaby/test_behavior_contracts",
		Description = "Exercise Rice Rice Baby's production lovin-state/render transform and romance-selection paths against temporary pawns.",
		ResultDescription = "Returns structured assertions for lovin lifecycle, forced romance, ordinary interaction, and non-romance preservation.")]
	public static async Task<object> TestBehaviorContracts(
		IRimBridgeContext ctx,
		CancellationToken cancellationToken)
	{
		var manifest = RimBridgeEvidence.CreateManifest("ricericebaby/behavior_contracts");
		manifest.modVersion = typeof(RiceRiceBabyMain).Assembly.GetName().Version?.ToString() ?? string.Empty;
		manifest.gameVersion = VersionControl.CurrentVersionStringWithRev;
		manifest.environment.modVersion = manifest.modVersion;
		manifest.environment.gameVersion = manifest.gameVersion;

		if (ctx == null)
		{
			manifest.errors.Add(new RimBridgeEvidenceError
			{
				stage = "setup",
				message = "RimBridge context was not injected."
			});
			RimBridgeEvidence.Complete(manifest);
			return manifest;
		}

		var hasMap = await ctx.MainThread.InvokeAsync(() => Find.CurrentMap != null, cancellationToken);
		manifest.assertions.Add(RimBridgeEvidence.IsTrue(
			"current map loaded",
			hasMap,
			"The behavior contract requires a loaded playable map."));
		if (hasMap == false)
		{
			RimBridgeEvidence.Complete(manifest);
			return manifest;
		}

		var integration = await ctx.MainThread.InvokeAsync(CaptureProductionPatchState, cancellationToken);
		manifest.assertions.Add(RimBridgeEvidence.IsTrue(
			"TryInteractRandomly production transpiler installed",
			integration.romanceTranspilerInstalled,
			"Rice Rice Baby must have transformed the installed RimWorld method during Harmony startup.",
			integration));
		manifest.assertions.Add(RimBridgeEvidence.IsTrue(
			"PawnRenderer production transpiler installed",
			integration.rendererTranspilerInstalled,
			"Rice Rice Baby must have replaced the installed PawnRenderer draw-parms call during Harmony startup.",
			integration));

		LovinFixture lovinFixture = null;
		try
		{
			lovinFixture = await ctx.MainThread.InvokeAsync(CreateLovinFixture, cancellationToken);
			var lovin = await ctx.MainThread.InvokeAsync(
				() => CaptureLovinContract(lovinFixture),
				cancellationToken);
			var romance = await ctx.MainThread.InvokeAsync(
				RunRomanceContract,
				cancellationToken);

			manifest.assertions.Add(RimBridgeEvidence.IsTrue(
				"lovin state and render transform lifecycle",
				lovin.success,
				details: lovin));
			manifest.assertions.Add(RimBridgeEvidence.IsTrue(
				"forced romance uses the production interaction path",
				romance.forcedInteractionRan
					&& romance.forcedInteraction == InteractionDefOf.RomanceAttempt.defName,
				details: romance));
			manifest.assertions.Add(RimBridgeEvidence.IsTrue(
				"production TryInteractRandomly transpiler is registered",
				romance.productionTranspilerInstalled,
				"The live RimWorld method must have Rice Rice Baby's Harmony patch registration.",
				romance));
			manifest.assertions.Add(RimBridgeEvidence.IsTrue(
				"ordinary vanilla interaction remains callable",
				romance.ordinaryInteractionRan,
				details: romance));
			manifest.assertions.Add(RimBridgeEvidence.IsTrue(
				"non-romance and special interactions remain eligible for vanilla selection",
				romance.nonRomanceDeclined && romance.nonRomanceListPreserved,
				details: romance));
		}
		catch (Exception exception)
		{
			manifest.errors.Add(new RimBridgeEvidenceError
			{
				stage = "behavior_contracts",
				message = exception.Message,
				details = new
				{
					type = exception.GetType().FullName,
					exception.StackTrace
				}
			});
		}
		finally
		{
			if (lovinFixture != null)
				await ctx.MainThread.InvokeAsync(
					() => CleanupLovinFixture(lovinFixture),
					CancellationToken.None);
		}

		RimBridgeEvidence.Complete(manifest);
		return manifest;
	}

	[Tool(
		"ricericebaby/test_lovin_render_contract",
		Description = "Capture the real Rice Rice Baby lovin render path for both pose families, every bed rotation, both partners, and representative body/head types.",
		ResultDescription = "Returns eight screenshots plus production Harmony hook counters and effective pawn render matrices.")]
	public static async Task<object> TestLovinRenderContract(
		IRimBridgeContext ctx,
		CancellationToken cancellationToken)
	{
		var manifest = RimBridgeEvidence.CreateManifest("ricericebaby/lovin_render_contract");
		manifest.modVersion = typeof(RiceRiceBabyMain).Assembly.GetName().Version?.ToString() ?? string.Empty;
		manifest.gameVersion = VersionControl.CurrentVersionStringWithRev;
		manifest.environment.modVersion = manifest.modVersion;
		manifest.environment.gameVersion = manifest.gameVersion;
		var cases = new List<object>();
		var completeRenderEvidence = 0;

		foreach (var rotation in new[] { Rot4.North, Rot4.East, Rot4.South, Rot4.West })
		{
			foreach (var onTop in new[] { true, false })
			{
				RenderFixture fixture = null;
				try
				{
					fixture = await ctx.MainThread.InvokeAsync(
						() => CreateRenderFixture(rotation, onTop),
						cancellationToken);
					await ctx.Game.StepTicksAsync(2, cancellationToken: cancellationToken);
					var label = $"{rotation}_{(onTop ? "on_top" : "side_by_side")}";
					var logWindowClosed = await ctx.MainThread.InvokeAsync(CloseLogWindowForEvidence, cancellationToken);
					var screenshot = await ctx.Tools.CallAsync("rimworld/screenshot_cell_rect", new
					{
						x = fixture.cell.x - 2,
						z = fixture.cell.z - 2,
						width = 5,
						height = 6,
						paddingCells = 1,
						rootSize = 8f,
						fileName = $"ricericebaby_lovin_{label.ToLowerInvariant()}",
						suppressMessage = true
					}, cancellationToken: cancellationToken);
					string path = null;
					if (screenshot.Succeeded())
						screenshot.TryReadResult(out path, "path");
					var renderEvidence = await ctx.MainThread.InvokeAsync(
						() => CaptureRenderEvidence(fixture),
						cancellationToken);
					if (renderEvidence.complete)
						completeRenderEvidence++;
					var details = new
					{
						label,
						rotation = rotation.ToString(),
						pose = onTop ? "on_top" : "side_by_side",
						first = new { id = fixture.first.ThingID, gender = fixture.first.gender.ToString(), body = fixture.firstBody, head = fixture.firstHead },
						second = new { id = fixture.second.ThingID, gender = fixture.second.gender.ToString(), body = fixture.secondBody, head = fixture.secondHead },
						logWindowClosed,
						renderEvidence
					};
					cases.Add(details);
					manifest.captures.Add(new RimBridgeEvidenceCapture
					{
						success = screenshot.Succeeded() && string.IsNullOrEmpty(path) == false,
						label = label,
						kind = "screenshot",
						path = path ?? string.Empty,
						capturedAtUtc = DateTimeOffset.UtcNow,
						details = details
					});
				}
				catch (Exception exception)
				{
					manifest.errors.Add(new RimBridgeEvidenceError
					{
						stage = $"{rotation}_{(onTop ? "on_top" : "side_by_side")}",
						message = exception.Message,
						details = exception.GetType().FullName
					});
				}
				finally
				{
					if (fixture != null)
						await ctx.MainThread.InvokeAsync(() => CleanupRenderFixture(fixture), CancellationToken.None);
				}
			}
		}

		var productionPatches = await ctx.MainThread.InvokeAsync(CaptureProductionPatchState, cancellationToken);
		var hookEvidence = new
		{
			productionPatches,
			completeRenderEvidence,
			cases
		};
		manifest.assertions.Add(RimBridgeEvidence.IsTrue(
			"all pose and rotation captures succeeded",
			manifest.captures.Count == 8 && manifest.captures.All(capture => capture.success),
			details: hookEvidence));
		manifest.assertions.Add(RimBridgeEvidence.IsTrue(
			"production PawnRenderer patch is installed",
			productionPatches.rendererTranspilerInstalled,
			details: hookEvidence));
		manifest.assertions.Add(RimBridgeEvidence.IsTrue(
			"real renders produced head matrices and current production transforms",
			completeRenderEvidence == 8,
			details: hookEvidence));
		RimBridgeEvidence.Complete(manifest);
		return manifest;
	}

	static ProductionPatchState CaptureProductionPatchState()
	{
		var tryInteractRandomly = AccessTools.Method(
			typeof(Pawn_InteractionsTracker),
			nameof(Pawn_InteractionsTracker.TryInteractRandomly));
		var parallelGetPreRenderResults = AccessTools.Method(
			typeof(PawnRenderer),
			"ParallelGetPreRenderResults",
			new[] { typeof(Vector3), typeof(Rot4?), typeof(bool), typeof(bool) });
		return new ProductionPatchState
		{
			romanceTranspilerInstalled = HasProductionPatch(tryInteractRandomly),
			rendererTranspilerInstalled = HasProductionPatch(parallelGetPreRenderResults)
		};
	}

	static bool HasProductionPatch(MethodBase method)
	{
		return method != null
			&& Harmony.GetPatchInfo(method)?.Owners.Contains(ProductionHarmonyId) == true;
	}

	static RenderEvidence CaptureRenderEvidence(RenderFixture fixture)
	{
		var first = CapturePawnRenderEvidence(fixture.first, out var firstComplete);
		var second = CapturePawnRenderEvidence(fixture.second, out var secondComplete);
		return new RenderEvidence
		{
			complete = firstComplete && secondComplete,
			first = first,
			second = second
		};
	}

	static object CapturePawnRenderEvidence(Pawn pawn, out bool complete)
	{
		var hasHead = RiceRiceBabyHeadAlphaDiagnostic.TryGetHeadMatrix(pawn, out var matrix, out var nodeType);
		var hasTransform = RiceRiceBabyHeadAlphaDiagnostic.TryGetCurrentTransform(pawn, out var transform);
		complete = hasHead && hasTransform;
		var angle = hasHead ? Mathf.Atan2(matrix.m02, matrix.m00) * Mathf.Rad2Deg : 0f;
		if (angle < 0f)
			angle += 360f;
		return new
		{
			pawn = pawn.ThingID,
			hasHead,
			headNode = nodeType,
			headPosition = hasHead ? new { x = matrix.m03, y = matrix.m13, z = matrix.m23 } : null,
			headAngle = angle,
			hasTransform,
			animationOffset = hasTransform ? new { transform.offset.x, transform.offset.y, transform.offset.z } : null,
			animationAngle = hasTransform ? transform.angle : 0f,
			facing = hasTransform ? transform.facing.ToString() : null
		};
	}

	static RenderFixture CreateRenderFixture(Rot4 rotation, bool onTop)
	{
		var map = Find.CurrentMap ?? throw new InvalidOperationException("No current map is loaded.");
		var bedDef = DefDatabase<ThingDef>.GetNamed("DoubleBed");
		var root = new IntVec3(map.Size.x / 2, 0, map.Size.z / 2);
		if (TryFindClearSpawnCell(map, root, 25f, out var cell) == false)
			throw new InvalidOperationException("No clear cell was available for the render bed.");
		var bed = (Building_Bed)ThingMaker.MakeThing(bedDef, GenStuff.DefaultStuffFor(bedDef));
		var first = PawnGenerator.GeneratePawn(PawnKindDefOf.Colonist, Faction.OfPlayer);
		var second = PawnGenerator.GeneratePawn(PawnKindDefOf.Colonist, Faction.OfPlayer);
		first.gender = Gender.Male;
		second.gender = Gender.Female;
		first.story.bodyType = BodyTypeDefOf.Male;
		second.story.bodyType = BodyTypeDefOf.Female;
		var narrowHead = DefDatabase<HeadTypeDef>.AllDefsListForReading.FirstOrDefault(def => def.defName.IndexOf("Narrow", StringComparison.OrdinalIgnoreCase) >= 0);
		if (narrowHead != null)
			second.story.headType = narrowHead;

		bed.SetFactionDirect(Faction.OfPlayer);
		GenSpawn.Spawn(bed, cell, map, rotation, WipeMode.Vanish, false);
		GenSpawn.Spawn(first, bed.GetSleepingSlotPos(0), map, rotation);
		GenSpawn.Spawn(second, bed.GetSleepingSlotPos(1), map, rotation.Opposite);
		bed.CompAssignableToPawn?.TryAssignPawn(first);
		bed.CompAssignableToPawn?.TryAssignPawn(second);
		SetSyntheticLovinJob(first, second, bed);
		SetSyntheticLovinJob(second, first, bed);
		_ = ((JobDriver_Lovin)first.jobs.curDriver).MakeNewToils().ToList();
		_ = ((JobDriver_Lovin)second.jobs.curDriver).MakeNewToils().ToList();

		for (var seed = 1; seed < 1000; seed++)
		{
			Rand.PushState(seed);
			try
			{
				Lovin.Prepare(first, second, rotation);
			}
			finally
			{
				Rand.PopState();
			}
			if (Lovin.TryGetPose(first, out var pose) && pose.onTop == onTop)
				break;
		}
		if (Lovin.TryGetPose(first, out var selectedPose) == false || selectedPose.onTop != onTop)
			throw new InvalidOperationException($"Could not select the requested {(onTop ? "on-top" : "side-by-side")} pose.");

		return new RenderFixture
		{
			bed = bed,
			first = first,
			second = second,
			cell = cell,
			rotation = rotation,
			onTop = onTop,
			firstBody = first.story.bodyType?.defName,
			firstHead = first.story.headType?.defName,
			secondBody = second.story.bodyType?.defName,
			secondHead = second.story.headType?.defName
		};
	}

	static void SetSyntheticLovinJob(Pawn pawn, Pawn partner, Building_Bed bed)
	{
		var job = JobMaker.MakeJob(JobDefOf.Lovin, partner, bed);
		pawn.jobs.curJob = job;
		pawn.jobs.curDriver = new JobDriver_Lovin
		{
			pawn = pawn,
			job = job,
			ticksLeft = 1200
		};
	}

	static void CleanupRenderFixture(RenderFixture fixture)
	{
		Lovin.Done(fixture.first);
		DestroyTemporaryPawn(fixture.first);
		DestroyTemporaryPawn(fixture.second);
		if (fixture.bed is { Destroyed: false })
			fixture.bed.Destroy(DestroyMode.Vanish);
	}

	static LovinFixture CreateLovinFixture()
	{
		var renderFixture = CreateRenderFixture(Rot4.North, true);
		Lovin.Done(renderFixture.first);
		Lovin.Done(renderFixture.second);

		var fixture = new LovinFixture
		{
			bed = renderFixture.bed,
			first = renderFixture.first,
			second = renderFixture.second,
			activeBeforePrepare = Lovin.IsActive(renderFixture.first) || Lovin.IsActive(renderFixture.second)
		};

		Rand.PushState(1729);
		try
		{
			Lovin.Prepare(fixture.first, fixture.second, Rot4.North);
		}
		finally
		{
			Rand.PopState();
		}
		return fixture;
	}

	static LovinContractResult CaptureLovinContract(LovinFixture fixture)
	{
		var firstActive = Lovin.IsActive(fixture.first);
		var secondActive = Lovin.IsActive(fixture.second);
		var firstAvailable = Lovin.TryGetTransform(fixture.first, 100f, out var firstTransform);
		var secondAvailable = Lovin.TryGetTransform(fixture.second, 100f, out var secondTransform);
		var finite = firstAvailable
			&& secondAvailable
			&& IsFinite(firstTransform.offset.x)
			&& IsFinite(firstTransform.offset.y)
			&& IsFinite(firstTransform.offset.z)
			&& IsFinite(firstTransform.angle)
			&& IsFinite(secondTransform.offset.x)
			&& IsFinite(secondTransform.offset.y)
			&& IsFinite(secondTransform.offset.z)
			&& IsFinite(secondTransform.angle);

		Lovin.Done(fixture.first);
		var firstAfterDone = Lovin.IsActive(fixture.first);
		var secondAfterDone = Lovin.IsActive(fixture.second);

		return new LovinContractResult
		{
			success = fixture.activeBeforePrepare == false
				&& firstActive
				&& secondActive
				&& firstAvailable
				&& secondAvailable
				&& finite
				&& firstAfterDone == false
				&& secondAfterDone == false,
			activeBeforePrepare = fixture.activeBeforePrepare,
			firstActiveAfterPrepare = firstActive,
			secondActiveAfterPrepare = secondActive,
			firstTransformAvailable = firstAvailable,
			secondTransformAvailable = secondAvailable,
			transformsFinite = finite,
			firstActiveAfterDone = firstAfterDone,
			secondActiveAfterDone = secondAfterDone,
			firstTransform = DescribeTransform(firstTransform),
			secondTransform = DescribeTransform(secondTransform)
		};
	}

	static RomanceContractResult RunRomanceContract()
	{
		var map = Find.CurrentMap;
		var root = new IntVec3(map.Size.x / 2, 0, map.Size.z / 2);
		if (TryFindClearSpawnCell(map, root, 18f, out var firstCell) == false
			|| TryFindClearSpawnCell(map, firstCell + IntVec3.East, 18f, out var secondCell) == false)
			throw new InvalidOperationException("No clear cells were available for temporary romance pawns.");

		var forcedInitiator = PawnGenerator.GeneratePawn(PawnKindDefOf.Colonist, Faction.OfPlayer);
		var forcedRecipient = PawnGenerator.GeneratePawn(PawnKindDefOf.Colonist, Faction.OfPlayer);
		var ordinaryInitiator = PawnGenerator.GeneratePawn(PawnKindDefOf.Colonist, Faction.OfPlayer);
		var ordinaryRecipient = PawnGenerator.GeneratePawn(PawnKindDefOf.Colonist, Faction.OfPlayer);
		var entryInitiator = PawnGenerator.GeneratePawn(PawnKindDefOf.Colonist, Faction.OfPlayer);
		var entryRecipient = PawnGenerator.GeneratePawn(PawnKindDefOf.Colonist, Faction.OfPlayer);
		var settings = RiceRiceBabyMain.Settings;
		var previousRomancing = settings.romancing;
		var previousHomosexuality = settings.homosexuality;
		var previousRomanceLevel = settings.romanceLevel;
		var previousCheatingLevel = settings.cheatingLevel;

		try
		{
			GenSpawn.Spawn(forcedInitiator, firstCell, map, Rot4.East);
			GenSpawn.Spawn(forcedRecipient, secondCell, map, Rot4.West);
			if (TryFindClearSpawnCell(map, secondCell + IntVec3.East, 18f, out var thirdCell) == false
				|| TryFindClearSpawnCell(map, thirdCell + IntVec3.East, 18f, out var fourthCell) == false)
				throw new InvalidOperationException("No clear cells were available for temporary ordinary-interaction pawns.");
			GenSpawn.Spawn(ordinaryInitiator, thirdCell, map, Rot4.East);
			GenSpawn.Spawn(ordinaryRecipient, fourthCell, map, Rot4.West);
			if (TryFindClearSpawnCell(map, fourthCell + IntVec3.East, 18f, out var fifthCell) == false
				|| TryFindClearSpawnCell(map, fifthCell + IntVec3.East, 18f, out var sixthCell) == false)
				throw new InvalidOperationException("No clear cells were available for temporary patched-entry pawns.");
			GenSpawn.Spawn(entryInitiator, fifthCell, map, Rot4.East);
			GenSpawn.Spawn(entryRecipient, sixthCell, map, Rot4.West);

			forcedInitiator.gender = Gender.Male;
			forcedRecipient.gender = Gender.Female;
			entryInitiator.gender = Gender.Male;
			entryRecipient.gender = Gender.Female;
			settings.romancing = true;
			settings.homosexuality = true;
			settings.romanceLevel = 1f;
			settings.cheatingLevel = 1f;

			var romanceDefs = new List<InteractionDef> { InteractionDefOf.RomanceAttempt };
			InteractionDef forcedResult;
			bool forced;
			Rand.PushState(1733);
			try
			{
				forced = RomanceSelection.TryForce(
					romanceDefs,
					forcedInitiator,
					forcedRecipient,
					out forcedResult);
			}
			finally
			{
				Rand.PopState();
			}
			var productionTranspilerInstalled = CaptureProductionPatchState().romanceTranspilerInstalled;
			var randomInteractionAttempts = 0;
			var randomInteractionResult = false;
			var tryInteractRandomly = AccessTools.Method(typeof(Pawn_InteractionsTracker), "TryInteractRandomly");
			if (tryInteractRandomly == null)
				throw new MissingMethodException(typeof(Pawn_InteractionsTracker).FullName, "TryInteractRandomly");
			for (; randomInteractionAttempts < 8; randomInteractionAttempts++)
			{
				Rand.PushState(1800 + randomInteractionAttempts);
				try
				{
					randomInteractionResult |= (bool)tryInteractRandomly.Invoke(entryInitiator.interactions, null);
				}
				finally
				{
					Rand.PopState();
				}
				if (randomInteractionResult)
				{
					randomInteractionAttempts++;
					break;
				}
			}
			settings.romancing = false;
			var ordinary = ordinaryInitiator.interactions.TryInteractWith(
				ordinaryRecipient,
				InteractionDefOf.Insult);

			var nonRomanceDefs = new List<InteractionDef> { InteractionDefOf.Insult };
			var specialDef = DefDatabase<InteractionDef>.GetNamedSilentFail("OccultTeaching");
			if (specialDef != null)
				nonRomanceDefs.Add(specialDef);
			var before = nonRomanceDefs.Select(def => def.defName).ToArray();
			var declined = RomanceSelection.TryForce(
				nonRomanceDefs,
				forcedInitiator,
				forcedRecipient,
				out var nonRomanceResult) == false
				&& nonRomanceResult == null;
			var after = nonRomanceDefs.Select(def => def.defName).ToArray();
			var preserved = before.SequenceEqual(after);

			return new RomanceContractResult
			{
				success = forced
					&& forcedResult == InteractionDefOf.RomanceAttempt
					&& ordinary
					&& declined
					&& preserved
					&& productionTranspilerInstalled,
				forcedInteractionRan = forced,
				forcedInteraction = forcedResult?.defName,
				ordinaryInteractionRan = ordinary,
				nonRomanceDeclined = declined,
				nonRomanceListPreserved = preserved,
				nonRomanceDefs = after,
				specialInteractionDef = specialDef?.defName,
				productionTranspilerInstalled = productionTranspilerInstalled,
				patchedRandomInteractionResult = randomInteractionResult,
				patchedRandomInteractionAttempts = randomInteractionAttempts
			};
		}
		finally
		{
			settings.romancing = previousRomancing;
			settings.homosexuality = previousHomosexuality;
			settings.romanceLevel = previousRomanceLevel;
			settings.cheatingLevel = previousCheatingLevel;
			DestroyTemporaryPawn(forcedInitiator);
			DestroyTemporaryPawn(forcedRecipient);
			DestroyTemporaryPawn(ordinaryInitiator);
			DestroyTemporaryPawn(ordinaryRecipient);
			DestroyTemporaryPawn(entryInitiator);
			DestroyTemporaryPawn(entryRecipient);
		}
	}

	static bool TryFindClearSpawnCell(Map map, IntVec3 root, float radius, out IntVec3 cell)
	{
		foreach (var candidate in GenRadial.RadialCellsAround(root, radius, true))
		{
			if (candidate.InBounds(map) == false
				|| candidate.Standable(map) == false
				|| candidate.Fogged(map)
				|| candidate.GetThingList(map).Any(thing => thing is Pawn))
				continue;
			cell = candidate;
			return true;
		}

		cell = IntVec3.Invalid;
		return false;
	}

	static bool CloseLogWindowForEvidence()
	{
		var logWindowType = AccessTools.TypeByName("LudeonTK.EditWindow_Log");
		return logWindowType != null && Find.WindowStack.TryRemove(logWindowType);
	}

	static void CleanupLovinFixture(LovinFixture fixture)
	{
		Lovin.Done(fixture.first);
		Lovin.Done(fixture.second);
		DestroyTemporaryPawn(fixture.first);
		DestroyTemporaryPawn(fixture.second);
		if (fixture.bed is { Destroyed: false })
			fixture.bed.Destroy(DestroyMode.Vanish);
	}

	static void DestroyTemporaryPawn(Pawn pawn)
	{
		if (pawn is { Destroyed: false })
			pawn.Destroy(DestroyMode.Vanish);
	}

	static object DescribeTransform(LovinTransform transform)
	{
		return new
		{
			offset = new
			{
				x = transform.offset.x,
				y = transform.offset.y,
				z = transform.offset.z
			},
			transform.angle,
			facing = transform.facing.ToString()
		};
	}

	static bool IsFinite(float value)
	{
		return float.IsNaN(value) == false && float.IsInfinity(value) == false;
	}
}
