using HarmonyLib;
using RimBridgeServer.Sdk;
using RimWorld;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using Verse;

namespace RiceRiceBaby;

public sealed class RiceRiceBabyLovinCaptureTools
{
	sealed class PoseRequest
	{
		public string Id { get; set; }
		public bool OnTop { get; set; }
		public Rot4 SlotZeroFacing { get; set; }
		public Rot4 SlotOneFacing { get; set; }
	}

	sealed class ParticipantOrderRequest
	{
		public string Id { get; set; }
		public bool NamedFirstIsPreparationFirst { get; set; }
	}

	sealed class LovinFixture
	{
		public Map Map { get; set; }
		public Building_Bed Bed { get; set; }
		public Pawn First { get; set; }
		public Pawn Second { get; set; }
		public int BedX { get; set; }
		public int BedZ { get; set; }
	}

	sealed class ConfiguredPose
	{
		public int Seed { get; set; }
		public int StartTick { get; set; }
		public string BedAnchorCell { get; set; }
		public string FirstCell { get; set; }
		public string SecondCell { get; set; }
		public Pawn SlotZeroPawn { get; set; }
		public Pawn SlotOnePawn { get; set; }
	}

	sealed class HeadMotionSample
	{
		public string PawnName { get; set; }
		public string PawnId { get; set; }
		public string NodeType { get; set; }
		public string Facing { get; set; }
		public float HeadX { get; set; }
		public float HeadY { get; set; }
		public float HeadZ { get; set; }
		public float HeadAngleDegrees { get; set; }
		public float AnimationOffsetX { get; set; }
		public float AnimationOffsetY { get; set; }
		public float AnimationOffsetZ { get; set; }
		public float AnimationAngleDegrees { get; set; }
	}

	sealed class HeadMotionFrame
	{
		public int Frame { get; set; }
		public int Tick { get; set; }
		public HeadMotionSample SlotZero { get; set; }
		public HeadMotionSample SlotOne { get; set; }
		public float SeparationX { get; set; }
		public float SeparationZ { get; set; }
		public float SeparationDistance { get; set; }
		public float LayerDifference { get; set; }
		public string UpperByRenderLayer { get; set; }
	}

	sealed class SeriesResult
	{
		public string Label { get; set; }
		public string Rotation { get; set; }
		public string Pose { get; set; }
		public string PreparationOrder { get; set; }
		public string SlotZeroPawn { get; set; }
		public string SlotOnePawn { get; set; }
		public string SlotZeroFacing { get; set; }
		public string SlotOneFacing { get; set; }
		public int Seed { get; set; }
		public int NaturalWaitTicks { get; set; }
		public int NaturalWaitFrames { get; set; }
		public int StartTick { get; set; }
		public int EndTick { get; set; }
		public string BedAnchorCell { get; set; }
		public string FirstCell { get; set; }
		public string SecondCell { get; set; }
		public string HeadMotionDataPath { get; set; }
		public float MinimumHeadSeparation { get; set; }
		public float MaximumHeadSeparation { get; set; }
		public float MinimumLayerDifference { get; set; }
		public float MaximumLayerDifference { get; set; }
		public float DiagnosticHeadAlpha { get; set; }
		public List<int> FrameTicks { get; } = new List<int>();
		public List<string> FramePaths { get; } = new List<string>();
		public List<string> DiagnosticFramePaths { get; } = new List<string>();
	}

	[Tool(
		"ricericebaby/capture_lovin_animation_suite",
		Description = "Reload a prepared save for every requested production lovin pose and bed rotation, wait for natural lovin in live game time, then capture a tightly cropped real-time frame series.",
		ResultDescription = "Returns one evidence capture per animation series, with exact frame paths and ticks suitable for 6 fps GIF generation.")]
	public static async Task<object> CaptureLovinAnimationSuite(
		IRimBridgeContext ctx,
		CancellationToken cancellationToken,
		[ToolParameter(Description = "Prepared save reloaded before every animation series.", DefaultValue = "rice-test")] string saveName = "rice-test",
		[ToolParameter(Description = "First named pawn; participantOrderFilter controls whether this pawn is passed first or second to production pose preparation.", DefaultValue = "Hayhouse")] string firstPawnName = "Hayhouse",
		[ToolParameter(Description = "Second named pawn; participantOrderFilter controls whether this pawn is passed first or second to production pose preparation.", DefaultValue = "Bubbles")] string secondPawnName = "Bubbles",
		[ToolParameter(Description = "Minimum x coordinate of the double bed's exact 2x2 occupied rectangle.", DefaultValue = 144)] int bedX = 144,
		[ToolParameter(Description = "Minimum z coordinate of the double bed's exact 2x2 occupied rectangle.", DefaultValue = 121)] int bedZ = 121,
		[ToolParameter(Description = "Additional map cells captured on every side of the exact 2x2 bed rectangle.", DefaultValue = 3)] int capturePaddingCells = 3,
		[ToolParameter(Description = "Production preparation-call order: both, first_pawn_first, or second_pawn_first. Both verifies that the rendered pose is invariant to callback order.", DefaultValue = "both")] string participantOrderFilter = "both",
		[ToolParameter(Description = "Alpha used for an additional diagnostic render of the upper head in on-top poses; use 0 to disable.", DefaultValue = 0.5f)] float diagnosticHeadAlpha = 0.5f,
		[ToolParameter(Description = "Frames captured for each animation series.", DefaultValue = 12)] int frameCount = 12,
		[ToolParameter(Description = "Live normal-speed game ticks between frames; 10 ticks gives 6 fps at RimWorld's 60 ticks per second.", DefaultValue = 10)] int ticksBetweenFrames = 10,
		[ToolParameter(Description = "Maximum real milliseconds to wait for the two pawns to enter a natural lovin job after each reload.", DefaultValue = 120000)] int lovinTimeoutMs = 120000,
		[ToolParameter(Description = "Capture id used in screenshot file names; an UTC timestamp is generated when omitted.", DefaultValue = "")] string captureId = "",
		[ToolParameter(Description = "Rotation filter: all, north, east, south, or west.", DefaultValue = "all")] string rotationFilter = "all",
		[ToolParameter(Description = "Pose filter: all, on_top, side_by_side, or one exact pose id returned by the suite.", DefaultValue = "all")] string poseFilter = "all")
	{
		if (ctx == null)
			return new { success = false, error = "RimBridge SDK context was not injected." };

		var validationError = ValidateArguments(
			saveName,
			firstPawnName,
			secondPawnName,
			frameCount,
			ticksBetweenFrames,
			lovinTimeoutMs,
			capturePaddingCells,
			diagnosticHeadAlpha);
		if (validationError != null)
			return new { success = false, error = validationError };

		var rotations = SelectRotations(rotationFilter);
		if (rotations.Count == 0)
			return new { success = false, error = $"Unknown rotation filter '{rotationFilter}'." };
		var participantOrders = SelectParticipantOrders(participantOrderFilter);
		if (participantOrders.Count == 0)
			return new { success = false, error = $"Unknown preparation-order filter '{participantOrderFilter}'." };

		captureId = SafeFilePart(string.IsNullOrWhiteSpace(captureId)
			? DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)
			: captureId);
		if (string.IsNullOrEmpty(captureId))
			return new { success = false, error = "The capture id contained no file-name-safe characters." };

		var requestedSeries = rotations
			.SelectMany(rotation => participantOrders
				.SelectMany(order => CreatePoseRequests(rotation)
					.Where(pose => PoseSelected(pose, poseFilter))
					.Select(pose => new { rotation, order, pose })))
			.ToList();
		if (requestedSeries.Count == 0)
			return new { success = false, error = $"Pose filter '{poseFilter}' did not match a production pose." };

		var manifest = RimBridgeEvidence.CreateManifest("ricericebaby/lovin_animation_suite", captureId);
		manifest.saveName = saveName;
		manifest.modVersion = typeof(RiceRiceBabyMain).Assembly.GetName().Version?.ToString() ?? string.Empty;
		manifest.gameVersion = VersionControl.CurrentVersionStringWithRev;
		manifest.environment.modVersion = manifest.modVersion;
		manifest.environment.gameVersion = manifest.gameVersion;
		manifest.environment.saveName = saveName;
		manifest.environment.details = new
		{
			firstPawnName,
			secondPawnName,
			bedRect = new { x = bedX, z = bedZ, width = 2, height = 2 },
			captureRect = new
			{
				x = bedX - capturePaddingCells,
				z = bedZ - capturePaddingCells,
				width = 2 + capturePaddingCells * 2,
				height = 2 + capturePaddingCells * 2
			},
			capturePaddingCells,
			preparationOrderFilter = participantOrderFilter,
			preparationOrders = participantOrders.Select(order => order.Id).ToArray(),
			diagnosticHeadAlpha,
			diagnosticCapture = "ordinary frame plus same-tick upper-head alpha frame for on-top poses",
			frameCount,
			ticksBetweenFrames,
			sourceFramesPerSecond = 60f / ticksBetweenFrames,
			requestedSeries = requestedSeries.Count,
			reloadBeforeEverySeries = true,
			captureClock = "live normal-speed game ticks",
			waitClock = "live ultrafast game time"
		};

		LovinFixture fixture = null;
		var diagnosticInstalled = false;
		try
		{
			if (diagnosticHeadAlpha > 0f)
			{
				await ctx.MainThread.InvokeAsync(
					RiceRiceBabyHeadAlphaDiagnostic.Install,
					cancellationToken);
				diagnosticInstalled = true;
			}

			foreach (var request in requestedSeries)
			{
				cancellationToken.ThrowIfCancellationRequested();
				fixture = null;
				var label = $"{RotationId(request.rotation)}_{request.order.Id}_{request.pose.Id}";
				try
				{
					var load = await ctx.Tools.CallAsync(
						"rimworld/load_game_ready",
						new
						{
							saveName,
							timeoutMs = 120000,
							pollIntervalMs = 50,
							readiness = "visual",
							pauseIfNeeded = true
						},
						new RimBridgeToolCallOptions { TimeoutMs = 135000 },
						cancellationToken);
					if (load.Succeeded() == false)
						throw new InvalidOperationException($"Loading '{saveName}' failed for {label}: {load.Error?.Message ?? load.Status}.");

					fixture = await ctx.MainThread.InvokeAsync(
						() => FindFixture(firstPawnName, secondPawnName, bedX, bedZ),
						cancellationToken);
					if (string.IsNullOrEmpty(manifest.environment.mapId))
						manifest.environment.mapId = fixture.Map.uniqueID.ToString(CultureInfo.InvariantCulture);

					await ctx.MainThread.InvokeAsync(
						() => Find.TickManager.CurTimeSpeed = TimeSpeed.Ultrafast,
						cancellationToken);
					RimBridgeWaitResult wait;
					try
					{
						wait = await ctx.Game.RunUntilAsync(
							() => NaturalLovinReadyAndPause(fixture),
							new RimBridgeWaitOptions
							{
								TimeoutMs = lovinTimeoutMs,
								FailIfBusy = true
							},
							cancellationToken);
					}
					finally
					{
						await PauseAsync(ctx, CancellationToken.None);
					}
					if (wait.Success == false)
						throw new InvalidOperationException($"Natural lovin did not begin for {label}: {wait.Message}");

					var configured = await ctx.MainThread.InvokeAsync(
						() => ConfigurePose(fixture, request.rotation, request.order, request.pose),
						cancellationToken);
					var settle = await ctx.Game.RunForTicksAsync(
						2,
						LiveTickOptions(),
						cancellationToken);
					if (settle.Success == false)
						throw new InvalidOperationException($"Live pose settling failed for {label}: {settle.Message}");

					var result = new SeriesResult
					{
						Label = label,
						Rotation = RotationId(request.rotation),
						Pose = request.pose.OnTop ? "on_top" : "side_by_side",
						PreparationOrder = request.order.Id,
						SlotZeroPawn = PawnName(configured.SlotZeroPawn),
						SlotOnePawn = PawnName(configured.SlotOnePawn),
						SlotZeroFacing = FacingId(request.pose.SlotZeroFacing),
						SlotOneFacing = FacingId(request.pose.SlotOneFacing),
						Seed = configured.Seed,
						NaturalWaitTicks = wait.AdvancedTicks,
						NaturalWaitFrames = wait.ElapsedFrames,
						StartTick = configured.StartTick,
						BedAnchorCell = configured.BedAnchorCell,
						FirstCell = configured.FirstCell,
						SecondCell = configured.SecondCell,
						DiagnosticHeadAlpha = request.pose.OnTop ? diagnosticHeadAlpha : 0f
					};
					var headMotion = new List<HeadMotionFrame>();

					for (var frame = 0; frame < frameCount; frame++)
					{
						if (frame > 0)
						{
							var advance = await ctx.Game.RunForTicksAsync(
								ticksBetweenFrames,
								LiveTickOptions(),
								cancellationToken);
							if (advance.Success == false)
								throw new InvalidOperationException($"Live frame advance {frame} failed for {label}: {advance.Message}");
						}

						var frameState = await ctx.MainThread.InvokeAsync(
							() => VerifyPoseAndReadTick(fixture, configured, request.rotation, request.pose),
							cancellationToken);
						var fileName = $"rrb_lovin_{captureId}_{RotationId(request.rotation)}_{request.order.Id}_{request.pose.Id}_{frame:00}";
						var screenshot = await ctx.Tools.CallAsync(
							"rimworld/screenshot_cell_rect",
							new
							{
								x = bedX,
								z = bedZ,
								width = 2,
								height = 2,
								paddingCells = capturePaddingCells,
								rootSize = 11f,
								fileName,
								includeTargets = false,
								suppressMessage = true,
								doNotResetCamera = true
							},
							new RimBridgeToolCallOptions { TimeoutMs = 30000 },
							cancellationToken);
						if (screenshot.Succeeded() == false || screenshot.TryReadResult<string>(out var path, "path") == false || string.IsNullOrEmpty(path))
							throw new InvalidOperationException($"Screenshot frame {frame} failed for {label}: {screenshot.Error?.Message ?? screenshot.Status}.");

						result.FrameTicks.Add(frameState);
						result.FramePaths.Add(path);
						var motion = await ctx.MainThread.InvokeAsync(
							() => CaptureHeadMotion(configured, request.pose, frame, frameState),
							cancellationToken);
						headMotion.Add(motion);

						if (request.pose.OnTop && diagnosticHeadAlpha > 0f)
						{
							try
							{
								await ctx.MainThread.InvokeAsync(
									() => RiceRiceBabyHeadAlphaDiagnostic.Enable(configured.SlotZeroPawn, diagnosticHeadAlpha),
									cancellationToken);
								await ctx.Game.NextFrameAsync(cancellationToken);
								var diagnosticFileName = $"rrb_lovin_diagnostic_{captureId}_{RotationId(request.rotation)}_{request.order.Id}_{request.pose.Id}_{frame:00}";
								var diagnostic = await ctx.Tools.CallAsync(
									"rimworld/screenshot_cell_rect",
									new
									{
										x = bedX,
										z = bedZ,
										width = 2,
										height = 2,
										paddingCells = capturePaddingCells,
										rootSize = 11f,
										fileName = diagnosticFileName,
										includeTargets = false,
										suppressMessage = true,
										doNotResetCamera = true
									},
									new RimBridgeToolCallOptions { TimeoutMs = 30000 },
									cancellationToken);
								if (diagnostic.Succeeded() == false
									|| diagnostic.TryReadResult<string>(out var diagnosticPath, "path") == false
									|| string.IsNullOrEmpty(diagnosticPath))
									throw new InvalidOperationException($"Transparent-head diagnostic frame {frame} failed for {label}: {diagnostic.Error?.Message ?? diagnostic.Status}.");
								result.DiagnosticFramePaths.Add(diagnosticPath);
							}
							finally
							{
								await ctx.MainThread.InvokeAsync(
									RiceRiceBabyHeadAlphaDiagnostic.Disable,
									CancellationToken.None);
							}
						}
					}

					result.EndTick = result.FrameTicks[result.FrameTicks.Count - 1];
					result.HeadMotionDataPath = WriteHeadMotionData(
						result.FramePaths[0],
						captureId,
						request.rotation,
						request.order,
						request.pose,
						headMotion);
					result.MinimumHeadSeparation = headMotion.Min(frame => frame.SeparationDistance);
					result.MaximumHeadSeparation = headMotion.Max(frame => frame.SeparationDistance);
					result.MinimumLayerDifference = headMotion.Min(frame => frame.LayerDifference);
					result.MaximumLayerDifference = headMotion.Max(frame => frame.LayerDifference);
					manifest.captures.Add(new RimBridgeEvidenceCapture
					{
						success = result.FramePaths.Count == frameCount
							&& (!request.pose.OnTop
								|| diagnosticHeadAlpha <= 0f
								|| result.DiagnosticFramePaths.Count == frameCount)
							&& File.Exists(result.HeadMotionDataPath),
						label = label,
						kind = request.pose.OnTop && diagnosticHeadAlpha > 0f
							? "animation_frame_series_with_transparent_upper_head"
							: "animation_frame_series",
						path = result.FramePaths[0],
						capturedAtUtc = DateTimeOffset.UtcNow,
						details = result
					});
					manifest.logs.Add(new RimBridgeEvidenceLogEntry
					{
						level = "info",
						message = $"Captured {label}.",
						details = new
						{
							frames = result.FramePaths.Count,
							diagnosticFrames = result.DiagnosticFramePaths.Count,
							result.HeadMotionDataPath,
							minimumHeadSeparation = result.MinimumHeadSeparation,
							maximumHeadSeparation = result.MaximumHeadSeparation,
							firstTick = result.FrameTicks[0],
							lastTick = result.FrameTicks[result.FrameTicks.Count - 1]
						}
					});
				}
				catch (Exception exception)
				{
					manifest.errors.Add(new RimBridgeEvidenceError
					{
						stage = label,
						message = exception.Message,
						details = new
						{
							type = exception.GetType().FullName,
							exception.StackTrace
						}
					});
					break;
				}
				finally
				{
					if (fixture != null)
					{
						await ctx.MainThread.InvokeAsync(
							() => CleanupSeries(fixture),
							CancellationToken.None);
						fixture = null;
					}
					await PauseAsync(ctx, CancellationToken.None);
				}
			}

			manifest.assertions.Add(RimBridgeEvidence.AreEqual(
				"all requested animation series captured",
				requestedSeries.Count,
				manifest.captures.Count,
				details: new
				{
					requested = requestedSeries.Select(item => $"{RotationId(item.rotation)}_{item.order.Id}_{item.pose.Id}").ToArray(),
					preparationOrders = requestedSeries.Select(item => item.order.Id).Distinct().ToArray(),
					captured = manifest.captures.Select(capture => capture.label).ToArray()
				}));
			manifest.assertions.Add(RimBridgeEvidence.IsTrue(
				"every series contains the requested frame count",
				manifest.captures.All(capture =>
					capture.success
					&& capture.details is SeriesResult result
					&& result.FramePaths.Count == frameCount
					&& File.Exists(result.HeadMotionDataPath)
					&& (result.Pose != "on_top"
						|| diagnosticHeadAlpha <= 0f
						|| result.DiagnosticFramePaths.Count == frameCount)),
				details: new { frameCount, diagnosticHeadAlpha }));
		}
		finally
		{
			if (fixture != null)
				await ctx.MainThread.InvokeAsync(() => CleanupSeries(fixture), CancellationToken.None);
			if (diagnosticInstalled)
				await ctx.MainThread.InvokeAsync(RiceRiceBabyHeadAlphaDiagnostic.Uninstall, CancellationToken.None);
			await PauseAsync(ctx, CancellationToken.None);
		}

		if (manifest.errors.Count == 0 && manifest.captures.Count == requestedSeries.Count)
		{
			var finalLoad = await ctx.Tools.CallAsync(
				"rimworld/load_game_ready",
				new
				{
					saveName,
					timeoutMs = 120000,
					pollIntervalMs = 50,
					readiness = "visual",
					pauseIfNeeded = true
				},
				new RimBridgeToolCallOptions { TimeoutMs = 135000 },
				CancellationToken.None);
			manifest.assertions.Add(RimBridgeEvidence.ToolSucceeded(
				"fixture save restored after capture",
				finalLoad));
		}

		RimBridgeEvidence.Complete(manifest);
		return manifest;
	}

	static string ValidateArguments(
		string saveName,
		string firstPawnName,
		string secondPawnName,
		int frameCount,
		int ticksBetweenFrames,
		int lovinTimeoutMs,
		int capturePaddingCells,
		float diagnosticHeadAlpha)
	{
		if (string.IsNullOrWhiteSpace(saveName))
			return "A save name is required.";
		if (string.IsNullOrWhiteSpace(firstPawnName) || string.IsNullOrWhiteSpace(secondPawnName))
			return "Both pawn names are required.";
		if (string.Equals(firstPawnName, secondPawnName, StringComparison.OrdinalIgnoreCase))
			return "The two pawn names must be different.";
		if (frameCount < 2 || frameCount > 60)
			return "Frame count must be between 2 and 60.";
		if (ticksBetweenFrames < 1 || ticksBetweenFrames > 120)
			return "Ticks between frames must be between 1 and 120.";
		if (lovinTimeoutMs < 1000 || lovinTimeoutMs > 600000)
			return "Lovin timeout must be between 1000 and 600000 milliseconds.";
		if (capturePaddingCells < 0 || capturePaddingCells > 12)
			return "Capture padding must be between 0 and 12 cells.";
		if (float.IsNaN(diagnosticHeadAlpha) || float.IsInfinity(diagnosticHeadAlpha) || diagnosticHeadAlpha < 0f || diagnosticHeadAlpha >= 1f)
			return "Diagnostic head alpha must be at least 0 and less than 1.";
		return null;
	}

	static List<Rot4> SelectRotations(string filter)
	{
		if (string.IsNullOrWhiteSpace(filter) || string.Equals(filter, "all", StringComparison.OrdinalIgnoreCase))
			return new List<Rot4> { Rot4.North, Rot4.East, Rot4.South, Rot4.West };
		if (string.Equals(filter, "north", StringComparison.OrdinalIgnoreCase))
			return new List<Rot4> { Rot4.North };
		if (string.Equals(filter, "east", StringComparison.OrdinalIgnoreCase))
			return new List<Rot4> { Rot4.East };
		if (string.Equals(filter, "south", StringComparison.OrdinalIgnoreCase))
			return new List<Rot4> { Rot4.South };
		if (string.Equals(filter, "west", StringComparison.OrdinalIgnoreCase))
			return new List<Rot4> { Rot4.West };
		return new List<Rot4>();
	}

	static List<ParticipantOrderRequest> SelectParticipantOrders(string filter)
	{
		var first = new ParticipantOrderRequest
		{
			Id = "first_pawn_first",
			NamedFirstIsPreparationFirst = true
		};
		var second = new ParticipantOrderRequest
		{
			Id = "second_pawn_first",
			NamedFirstIsPreparationFirst = false
		};

		if (string.IsNullOrWhiteSpace(filter) || string.Equals(filter, "both", StringComparison.OrdinalIgnoreCase))
			return new List<ParticipantOrderRequest> { first, second };
		if (string.Equals(filter, first.Id, StringComparison.OrdinalIgnoreCase))
			return new List<ParticipantOrderRequest> { first };
		if (string.Equals(filter, second.Id, StringComparison.OrdinalIgnoreCase))
			return new List<ParticipantOrderRequest> { second };
		return new List<ParticipantOrderRequest>();
	}

	static List<PoseRequest> CreatePoseRequests(Rot4 rotation)
	{
		var poses = new List<PoseRequest>
		{
			Pose(true, Rot4.North, Rot4.North),
			Pose(true, Rot4.North, Rot4.East),
			Pose(true, Rot4.North, Rot4.South),
			Pose(true, Rot4.North, Rot4.West),
			Pose(true, Rot4.East, Rot4.North),
			Pose(true, Rot4.South, Rot4.North),
			Pose(true, Rot4.West, Rot4.North)
		};

		if (rotation.AsInt < 2)
		{
			poses.Add(Pose(false, Rot4.West, Rot4.East));
			poses.Add(Pose(false, Rot4.West, Rot4.South));
			poses.Add(Pose(false, Rot4.West, Rot4.West));
			poses.Add(Pose(false, Rot4.East, Rot4.East));
			poses.Add(Pose(false, Rot4.South, Rot4.East));
		}
		else
		{
			poses.Add(Pose(false, Rot4.East, Rot4.East));
			poses.Add(Pose(false, Rot4.East, Rot4.South));
			poses.Add(Pose(false, Rot4.East, Rot4.West));
			poses.Add(Pose(false, Rot4.South, Rot4.West));
			poses.Add(Pose(false, Rot4.West, Rot4.West));
		}

		return poses;
	}

	static PoseRequest Pose(bool onTop, Rot4 firstFacing, Rot4 secondFacing)
	{
		return new PoseRequest
		{
			Id = $"{(onTop ? "on_top" : "side_by_side")}_{FacingId(firstFacing)}_{FacingId(secondFacing)}",
			OnTop = onTop,
			SlotZeroFacing = firstFacing,
			SlotOneFacing = secondFacing
		};
	}

	static bool PoseSelected(PoseRequest pose, string filter)
	{
		if (string.IsNullOrWhiteSpace(filter) || string.Equals(filter, "all", StringComparison.OrdinalIgnoreCase))
			return true;
		if (string.Equals(filter, "on_top", StringComparison.OrdinalIgnoreCase))
			return pose.OnTop;
		if (string.Equals(filter, "side_by_side", StringComparison.OrdinalIgnoreCase))
			return pose.OnTop == false;
		return string.Equals(filter, pose.Id, StringComparison.OrdinalIgnoreCase);
	}

	static LovinFixture FindFixture(string firstPawnName, string secondPawnName, int bedX, int bedZ)
	{
		var map = Find.CurrentMap ?? throw new InvalidOperationException("No current map is loaded.");
		var first = FindNamedPawn(map, firstPawnName);
		var second = FindNamedPawn(map, secondPawnName);
		var beds = map.listerThings
			.ThingsInGroup(ThingRequestGroup.Bed)
			.OfType<Building_Bed>()
			.Where(bed => BedMatches(bed, bedX, bedZ))
			.ToList();
		if (beds.Count != 1)
			throw new InvalidOperationException($"Expected exactly one 2x2 bed at x={bedX}..{bedX + 1}, z={bedZ}..{bedZ + 1}; found {beds.Count}.");

		return new LovinFixture
		{
			Map = map,
			Bed = beds[0],
			First = first,
			Second = second,
			BedX = bedX,
			BedZ = bedZ
		};
	}

	static Pawn FindNamedPawn(Map map, string name)
	{
		var matches = map.mapPawns.AllPawnsSpawned
			.Where(pawn =>
				string.Equals(pawn.Name?.ToStringShort, name, StringComparison.OrdinalIgnoreCase)
				|| string.Equals(pawn.LabelShort, name, StringComparison.OrdinalIgnoreCase))
			.ToList();
		if (matches.Count != 1)
			throw new InvalidOperationException($"Expected exactly one spawned pawn named '{name}'; found {matches.Count}.");
		return matches[0];
	}

	static bool BedMatches(Building_Bed bed, int bedX, int bedZ)
	{
		var cells = bed.OccupiedRect().Cells.ToList();
		return cells.Count == 4
			&& cells.All(cell => cell.x >= bedX && cell.x <= bedX + 1 && cell.z >= bedZ && cell.z <= bedZ + 1);
	}

	static bool NaturalLovinReady(LovinFixture fixture)
	{
		var first = fixture.First;
		var second = fixture.Second;
		if (first == null || second == null || first.Destroyed || second.Destroyed)
			return false;
		if (first.CurJobDef != JobDefOf.Lovin || second.CurJobDef != JobDefOf.Lovin)
			return false;
		if (first.jobs?.curDriver is JobDriver_Lovin == false || second.jobs?.curDriver is JobDriver_Lovin == false)
			return false;
		if (first.CurJob?.targetA.Thing != second || second.CurJob?.targetA.Thing != first)
			return false;
		if (first.CurJob.targetB.Thing != fixture.Bed || second.CurJob.targetB.Thing != fixture.Bed)
			return false;
		return Lovin.IsActive(first) && Lovin.IsActive(second);
	}

	static bool NaturalLovinReadyAndPause(LovinFixture fixture)
	{
		if (NaturalLovinReady(fixture) == false)
			return false;

		((JobDriver_Lovin)fixture.First.jobs.curDriver).ticksLeft = 1200;
		((JobDriver_Lovin)fixture.Second.jobs.curDriver).ticksLeft = 1200;
		Find.TickManager.CurTimeSpeed = TimeSpeed.Paused;
		return true;
	}

	static ConfiguredPose ConfigurePose(
		LovinFixture fixture,
		Rot4 rotation,
		ParticipantOrderRequest order,
		PoseRequest request)
	{
		if (NaturalLovinReady(fixture) == false)
			throw new InvalidOperationException("The natural lovin job ended before pose configuration.");

		var namedFirstSlot = fixture.Bed.GetCurOccupantSlotIndex(fixture.First);
		var namedSecondSlot = fixture.Bed.GetCurOccupantSlotIndex(fixture.Second);
		if (namedFirstSlot < 0 || namedSecondSlot < 0 || namedFirstSlot == namedSecondSlot)
			throw new InvalidOperationException($"Could not preserve distinct production sleeping slots; got {namedFirstSlot} and {namedSecondSlot}.");

		var bedAnchor = FindBedAnchor(fixture.Bed, rotation, fixture.BedX, fixture.BedZ);
		fixture.Bed.Rotation = rotation;
		fixture.Bed.Position = bedAnchor;
		if (BedMatches(fixture.Bed, fixture.BedX, fixture.BedZ) == false)
			throw new InvalidOperationException($"Rotating the bed to {RotationId(rotation)} did not preserve its exact 2x2 occupied rectangle.");
		fixture.First.Position = fixture.Bed.GetSleepingSlotPos(namedFirstSlot);
		fixture.Second.Position = fixture.Bed.GetSleepingSlotPos(namedSecondSlot);
		fixture.First.Rotation = rotation;
		fixture.Second.Rotation = rotation.Opposite;
		((JobDriver_Lovin)fixture.First.jobs.curDriver).ticksLeft = 1200;
		((JobDriver_Lovin)fixture.Second.jobs.curDriver).ticksLeft = 1200;

		var preparationFirst = order.NamedFirstIsPreparationFirst ? fixture.First : fixture.Second;
		var preparationSecond = order.NamedFirstIsPreparationFirst ? fixture.Second : fixture.First;
		var slotZeroPawn = namedFirstSlot == 0 ? fixture.First : fixture.Second;
		var slotOnePawn = namedFirstSlot == 1 ? fixture.First : fixture.Second;
		var selectedSeed = SelectProductionPose(
			preparationFirst,
			preparationSecond,
			slotZeroPawn,
			slotOnePawn,
			rotation,
			request);
		Find.Selector?.ClearSelection();
		var logWindowType = AccessTools.TypeByName("LudeonTK.EditWindow_Log");
		if (logWindowType != null)
			Find.WindowStack.TryRemove(logWindowType);

		return new ConfiguredPose
		{
			Seed = selectedSeed,
			StartTick = Find.TickManager.TicksGame,
			BedAnchorCell = fixture.Bed.Position.ToString(),
			FirstCell = fixture.First.Position.ToString(),
			SecondCell = fixture.Second.Position.ToString(),
			SlotZeroPawn = slotZeroPawn,
			SlotOnePawn = slotOnePawn
		};
	}

	static IntVec3 FindBedAnchor(Building_Bed bed, Rot4 rotation, int bedX, int bedZ)
	{
		for (var x = bedX - 2; x <= bedX + 2; x++)
		{
			for (var z = bedZ - 2; z <= bedZ + 2; z++)
			{
				var candidate = new IntVec3(x, bed.Position.y, z);
				var cells = GenAdj.OccupiedRect(candidate, rotation, bed.def.size).Cells.ToList();
				if (cells.Count == 4
					&& cells.All(cell => cell.x >= bedX && cell.x <= bedX + 1 && cell.z >= bedZ && cell.z <= bedZ + 1))
					return candidate;
			}
		}

		throw new InvalidOperationException($"No bed anchor preserves x={bedX}..{bedX + 1}, z={bedZ}..{bedZ + 1} at {RotationId(rotation)} rotation.");
	}

	static int SelectProductionPose(
		Pawn preparationFirst,
		Pawn preparationSecond,
		Pawn slotZeroPawn,
		Pawn slotOnePawn,
		Rot4 rotation,
		PoseRequest request)
	{
		for (var seed = 1; seed <= 100000; seed++)
		{
			Rand.PushState(seed);
			try
			{
				Lovin.Prepare(preparationFirst, preparationSecond, rotation);
			}
			finally
			{
				Rand.PopState();
			}

			if (PoseMatches(slotZeroPawn, slotOnePawn, rotation, request))
				return seed;
		}

		throw new InvalidOperationException($"No production RNG seed generated pose '{request.Id}' for {rotation}.");
	}

	static int VerifyPoseAndReadTick(
		LovinFixture fixture,
		ConfiguredPose configured,
		Rot4 rotation,
		PoseRequest request)
	{
		if (NaturalLovinReady(fixture) == false)
			throw new InvalidOperationException("The natural lovin job ended during frame capture.");
		if (PoseMatches(configured.SlotZeroPawn, configured.SlotOnePawn, rotation, request) == false)
			throw new InvalidOperationException($"The production pose changed while capturing '{request.Id}'.");
		if (fixture.Bed.Rotation != rotation)
			throw new InvalidOperationException($"The bed rotation changed from {rotation} during capture.");
		if (BedMatches(fixture.Bed, fixture.BedX, fixture.BedZ) == false)
			throw new InvalidOperationException("The bed moved out of the requested 2x2 capture anchor during capture.");
		return Find.TickManager.TicksGame;
	}

	static bool PoseMatches(Pawn animationFirst, Pawn animationSecond, Rot4 rotation, PoseRequest request)
	{
		if (Lovin.TryGetPose(animationFirst, out var pose) == false
			|| pose.onTop != request.OnTop
			|| pose.bedRotation != rotation)
			return false;
		if (Lovin.TryGetTransform(animationFirst, 0f, out var firstTransform) == false
			|| Lovin.TryGetTransform(animationSecond, 0f, out var secondTransform) == false)
			return false;
		return firstTransform.facing == request.SlotZeroFacing
			&& secondTransform.facing == request.SlotOneFacing;
	}

	static HeadMotionFrame CaptureHeadMotion(
		ConfiguredPose configured,
		PoseRequest request,
		int frame,
		int tick)
	{
		var first = CaptureHeadMotionSample(configured.SlotZeroPawn, request.SlotZeroFacing);
		var second = CaptureHeadMotionSample(configured.SlotOnePawn, request.SlotOneFacing);
		var separationX = first.HeadX - second.HeadX;
		var separationZ = first.HeadZ - second.HeadZ;
		var layerDifference = first.HeadY - second.HeadY;
		return new HeadMotionFrame
		{
			Frame = frame,
			Tick = tick,
			SlotZero = first,
			SlotOne = second,
			SeparationX = separationX,
			SeparationZ = separationZ,
			SeparationDistance = Mathf.Sqrt(separationX * separationX + separationZ * separationZ),
			LayerDifference = layerDifference,
			UpperByRenderLayer = Mathf.Abs(layerDifference) < 0.00001f
				? "same_layer"
				: layerDifference > 0f ? first.PawnName : second.PawnName
		};
	}

	static HeadMotionSample CaptureHeadMotionSample(
		Pawn pawn,
		Rot4 facing)
	{
		if (RiceRiceBabyHeadAlphaDiagnostic.TryGetHeadMatrix(pawn, out var matrix, out var nodeType) == false)
			throw new InvalidOperationException($"No computed head render matrix was available for {PawnName(pawn)}.");
		if (RiceRiceBabyHeadAlphaDiagnostic.TryGetCurrentTransform(pawn, out var transform) == false)
			throw new InvalidOperationException($"No current production animation transform was available for {PawnName(pawn)}.");

		var angle = Mathf.Atan2(matrix.m02, matrix.m00) * Mathf.Rad2Deg;
		if (angle < 0f)
			angle += 360f;
		return new HeadMotionSample
		{
			PawnName = PawnName(pawn),
			PawnId = pawn.ThingID,
			NodeType = nodeType,
			Facing = FacingId(facing),
			HeadX = matrix.m03,
			HeadY = matrix.m13,
			HeadZ = matrix.m23,
			HeadAngleDegrees = angle,
			AnimationOffsetX = transform.offset.x,
			AnimationOffsetY = transform.offset.y,
			AnimationOffsetZ = transform.offset.z,
			AnimationAngleDegrees = transform.angle
		};
	}

	static string WriteHeadMotionData(
		string firstScreenshotPath,
		string captureId,
		Rot4 rotation,
		ParticipantOrderRequest order,
		PoseRequest pose,
		IReadOnlyList<HeadMotionFrame> frames)
	{
		var directory = Path.GetDirectoryName(firstScreenshotPath);
		if (string.IsNullOrEmpty(directory))
			throw new InvalidOperationException("Could not resolve the screenshot directory for head-motion data.");
		var path = Path.Combine(
			directory,
			$"rrb_lovin_{captureId}_{RotationId(rotation)}_{order.Id}_{pose.Id}__head_motion.csv");
		var builder = new StringBuilder();
		builder.AppendLine(
			"capture_id,rotation,preparation_order,pose,frame,tick,slot_zero_pawn,slot_zero_id,slot_zero_facing,slot_zero_head_x,slot_zero_head_y,slot_zero_head_z,slot_zero_head_angle_degrees,slot_zero_offset_x,slot_zero_offset_y,slot_zero_offset_z,slot_zero_animation_angle_degrees,"
			+ "slot_one_pawn,slot_one_id,slot_one_facing,slot_one_head_x,slot_one_head_y,slot_one_head_z,slot_one_head_angle_degrees,slot_one_offset_x,slot_one_offset_y,slot_one_offset_z,slot_one_animation_angle_degrees,"
			+ "separation_x,separation_z,separation_distance,layer_difference_slot_zero_minus_one,upper_by_render_layer");
		foreach (var frame in frames)
		{
			var first = frame.SlotZero;
			var second = frame.SlotOne;
			builder
				.Append(Csv(captureId)).Append(',')
				.Append(RotationId(rotation)).Append(',')
				.Append(order.Id).Append(',')
				.Append(pose.Id).Append(',')
				.Append(frame.Frame).Append(',')
				.Append(frame.Tick).Append(',')
				.Append(Csv(first.PawnName)).Append(',')
				.Append(Csv(first.PawnId)).Append(',')
				.Append(first.Facing).Append(',')
				.Append(Float(first.HeadX)).Append(',')
				.Append(Float(first.HeadY)).Append(',')
				.Append(Float(first.HeadZ)).Append(',')
				.Append(Float(first.HeadAngleDegrees)).Append(',')
				.Append(Float(first.AnimationOffsetX)).Append(',')
				.Append(Float(first.AnimationOffsetY)).Append(',')
				.Append(Float(first.AnimationOffsetZ)).Append(',')
				.Append(Float(first.AnimationAngleDegrees)).Append(',')
				.Append(Csv(second.PawnName)).Append(',')
				.Append(Csv(second.PawnId)).Append(',')
				.Append(second.Facing).Append(',')
				.Append(Float(second.HeadX)).Append(',')
				.Append(Float(second.HeadY)).Append(',')
				.Append(Float(second.HeadZ)).Append(',')
				.Append(Float(second.HeadAngleDegrees)).Append(',')
				.Append(Float(second.AnimationOffsetX)).Append(',')
				.Append(Float(second.AnimationOffsetY)).Append(',')
				.Append(Float(second.AnimationOffsetZ)).Append(',')
				.Append(Float(second.AnimationAngleDegrees)).Append(',')
				.Append(Float(frame.SeparationX)).Append(',')
				.Append(Float(frame.SeparationZ)).Append(',')
				.Append(Float(frame.SeparationDistance)).Append(',')
				.Append(Float(frame.LayerDifference)).Append(',')
				.Append(Csv(frame.UpperByRenderLayer))
				.AppendLine();
		}
		File.WriteAllText(path, builder.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
		return path;
	}

	static string Float(float value)
	{
		return value.ToString("0.######", CultureInfo.InvariantCulture);
	}

	static string Csv(string value)
	{
		return $"\"{(value ?? string.Empty).Replace("\"", "\"\"")}\"";
	}

	static string PawnName(Pawn pawn)
	{
		return pawn?.Name?.ToStringShort ?? pawn?.LabelShort ?? string.Empty;
	}

	static RimBridgeRunTicksOptions LiveTickOptions()
	{
		return new RimBridgeRunTicksOptions
		{
			TimeoutMs = 30000,
			ForceNormalSpeed = true,
			PauseWhenDone = true,
			FailIfBusy = true
		};
	}

	static async Task PauseAsync(IRimBridgeContext ctx, CancellationToken cancellationToken)
	{
		if (ctx == null)
			return;
		await ctx.MainThread.InvokeAsync(
			() =>
			{
				if (Current.Game != null && Find.TickManager != null)
					Find.TickManager.CurTimeSpeed = TimeSpeed.Paused;
			},
			cancellationToken);
	}

	static void CleanupSeries(LovinFixture fixture)
	{
		if (fixture == null)
			return;
		RiceRiceBabyHeadAlphaDiagnostic.Disable();
		Lovin.Done(fixture.First);
		Lovin.Done(fixture.Second);
		if (Current.Game != null && Find.TickManager != null)
			Find.TickManager.CurTimeSpeed = TimeSpeed.Paused;
	}

	static string RotationId(Rot4 rotation)
	{
		if (rotation == Rot4.North)
			return "north";
		if (rotation == Rot4.East)
			return "east";
		if (rotation == Rot4.South)
			return "south";
		if (rotation == Rot4.West)
			return "west";
		throw new ArgumentOutOfRangeException(nameof(rotation));
	}

	static string FacingId(Rot4 facing)
	{
		if (facing == Rot4.North)
			return "north";
		if (facing == Rot4.East)
			return "east";
		if (facing == Rot4.South)
			return "south";
		if (facing == Rot4.West)
			return "west";
		throw new ArgumentOutOfRangeException(nameof(facing));
	}

	static string SafeFilePart(string value)
	{
		return new string((value ?? string.Empty)
			.Where(character => char.IsLetterOrDigit(character) || character == '-' || character == '_')
			.ToArray());
	}
}
