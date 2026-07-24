using HarmonyLib;
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using Verse;

namespace RiceRiceBaby;

static class RiceRiceBabyHeadAlphaDiagnostic
{
	const string HarmonyId = "com.brrainz.ricericebaby.bridgetools.head-alpha";
	static readonly AccessTools.FieldRef<PawnRenderTree, List<PawnGraphicDrawRequest>> DrawRequests =
		AccessTools.FieldRefAccess<PawnRenderTree, List<PawnGraphicDrawRequest>>("drawRequests");
	static readonly FieldInfo AnimationTicks = AccessTools.Field(
		typeof(Lovin).Assembly.GetType("RiceRiceBaby.LoveAnimation"),
		"frameTicks");
	static readonly Dictionary<PawnRenderNode, Material> OriginalMaterials = new Dictionary<PawnRenderNode, Material>();
	static readonly Dictionary<Material, Material> TransparentMaterials = new Dictionary<Material, Material>();
	static Harmony harmony;
	static Pawn activePawn;
	static float activeAlpha;

	public static void Install()
	{
		if (harmony != null)
			return;

		harmony = new Harmony(HarmonyId);
		var original = AccessTools.Method(typeof(PawnRenderTree), nameof(PawnRenderTree.Draw));
		var prefix = AccessTools.Method(typeof(DrawPatch), nameof(DrawPatch.Prefix));
		if (original == null || prefix == null)
			throw new InvalidOperationException("Could not resolve the RimWorld pawn render-tree draw method for the head-alpha diagnostic.");
		harmony.Patch(original, prefix: new HarmonyMethod(prefix));
	}

	public static void Enable(Pawn pawn, float alpha)
	{
		if (harmony == null)
			throw new InvalidOperationException("The head-alpha diagnostic patch is not installed.");
		Disable();
		activePawn = pawn ?? throw new ArgumentNullException(nameof(pawn));
		activeAlpha = Mathf.Clamp01(alpha);
	}

	public static void Disable()
	{
		RestoreOriginalMaterials(activePawn);
		activePawn = null;
		activeAlpha = 0f;
	}

	public static void Uninstall()
	{
		Disable();
		if (harmony != null)
		{
			var original = AccessTools.Method(typeof(PawnRenderTree), nameof(PawnRenderTree.Draw));
			if (original != null)
				harmony.Unpatch(original, HarmonyPatchType.Prefix, HarmonyId);
			harmony = null;
		}

		foreach (var material in TransparentMaterials.Values)
			if (material != null)
				UnityEngine.Object.Destroy(material);
		TransparentMaterials.Clear();
		OriginalMaterials.Clear();
	}

	public static bool TryGetHeadMatrix(Pawn pawn, out Matrix4x4 matrix, out string nodeType)
	{
		matrix = default;
		nodeType = null;
		var tree = pawn?.Drawer?.renderer?.renderTree;
		if (tree == null)
			return false;

		var requests = DrawRequests(tree);
		if (requests == null)
			return false;
		foreach (var request in requests)
		{
			if (request.node?.Worker is PawnRenderNodeWorker_Head)
			{
				matrix = request.preDrawnComputedMatrix;
				nodeType = request.node.GetType().FullName;
				return true;
			}
		}
		return false;
	}

	public static bool TryGetCurrentTransform(Pawn pawn, out LovinTransform transform)
	{
		transform = default;
		if (AnimationTicks == null)
			return false;
		var ticks = (float)AnimationTicks.GetValue(null);
		return Lovin.TryGetTransform(pawn, ticks, out transform);
	}

	static void Apply(PawnRenderTree tree)
	{
		if (tree?.pawn == null)
			return;

		var requests = DrawRequests(tree);
		if (requests == null)
			return;
		var diagnosticActive = tree.pawn == activePawn && activeAlpha > 0f && activeAlpha < 1f;
		for (var index = 0; index < requests.Count; index++)
		{
			var request = requests[index];
			if (IsHeadAssemblyNode(request.node) == false || request.material == null)
				continue;

			if (diagnosticActive)
			{
				var source = request.material;
				if (OriginalMaterials.TryGetValue(request.node, out var original))
				{
					if (TransparentMaterials.TryGetValue(original, out var existingTransparent) && source == existingTransparent)
						source = original;
					else if (source != original)
						OriginalMaterials[request.node] = source;
				}
				else
					OriginalMaterials[request.node] = source;

				request.material = TransparentFor(source, activeAlpha);
				requests[index] = request;
			}
			else if (OriginalMaterials.TryGetValue(request.node, out var original))
			{
				request.material = original;
				requests[index] = request;
			}
		}
	}

	static void RestoreOriginalMaterials(Pawn pawn)
	{
		var tree = pawn?.Drawer?.renderer?.renderTree;
		if (tree == null)
			return;
		var requests = DrawRequests(tree);
		if (requests == null)
			return;

		for (var index = 0; index < requests.Count; index++)
		{
			var request = requests[index];
			if (request.node != null && OriginalMaterials.TryGetValue(request.node, out var original))
			{
				request.material = original;
				requests[index] = request;
			}
		}
		OriginalMaterials.Clear();
	}

	static bool IsHeadAssemblyNode(PawnRenderNode node)
	{
		for (var current = node; current != null; current = current.parent)
			if (current.Worker is PawnRenderNodeWorker_Head)
				return true;
		return false;
	}

	static Material TransparentFor(Material source, float alpha)
	{
		if (TransparentMaterials.TryGetValue(source, out var material))
			return material;

		material = new Material(source)
		{
			name = $"{source.name}_RiceRiceBabyHeadAlpha{Mathf.RoundToInt(alpha * 100f)}",
			shader = ShaderDatabase.Transparent
		};
		var color = source.color;
		color.a = alpha;
		material.color = color;
		TransparentMaterials[source] = material;
		return material;
	}

	static class DrawPatch
	{
		public static void Prefix(PawnRenderTree __instance)
		{
			Apply(__instance);
		}
	}
}
