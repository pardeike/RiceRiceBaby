using HarmonyLib;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;

namespace RiceRiceBaby
{
	static class RomanceTranspiler
	{
		public static bool TryInsert(IEnumerable<CodeInstruction> instructions, MethodInfo randomSelection, FieldInfo pawnField, MethodInfo selectRomanceAttempt, MethodInfo tryInteractWith, out List<CodeInstruction> result, out string diagnostic)
		{
			result = instructions.ToList();
			var randomSelectionIndex = result.FindIndex(code => code.Calls(randomSelection));
			var interactIndex = result.FindIndex(randomSelectionIndex + 1, code => code.Calls(tryInteractWith));
			if (randomSelectionIndex < 5 || interactIndex < randomSelectionIndex || interactIndex + 1 >= result.Count)
			{
				diagnostic = "could not find the RimWorld 1.7 random-interaction selection path";
				return false;
			}

			var resultLocal = result[randomSelectionIndex - 1];
			var allDefs = result[randomSelectionIndex - 5];
			var recipientLoad = result[randomSelectionIndex + 3];
			var recipientField = result[randomSelectionIndex + 4];
			var successBranch = result[interactIndex + 1];
			var isSuccessBranch = successBranch.opcode == OpCodes.Brtrue || successBranch.opcode == OpCodes.Brtrue_S;
			if (allDefs.opcode != OpCodes.Ldloc_1 || resultLocal.opcode != OpCodes.Ldloca_S || recipientField.opcode != OpCodes.Ldfld || isSuccessBranch == false)
			{
				diagnostic = "found an unexpected RimWorld 1.7 random-interaction IL layout";
				return false;
			}

			var insertionIndex = randomSelectionIndex - 5;
			var insertion = new[]
			{
				new CodeInstruction(allDefs.opcode, allDefs.operand),
				new CodeInstruction(OpCodes.Ldarg_0),
				new CodeInstruction(OpCodes.Ldfld, pawnField),
				new CodeInstruction(recipientLoad.opcode, recipientLoad.operand),
				new CodeInstruction(recipientField.opcode, recipientField.operand),
				new CodeInstruction(resultLocal.opcode, resultLocal.operand),
				new CodeInstruction(OpCodes.Call, selectRomanceAttempt),
				new CodeInstruction(successBranch.opcode, successBranch.operand),
			};
			insertion[0].labels.AddRange(allDefs.labels);
			allDefs.labels.Clear();
			insertion[0].blocks.AddRange(allDefs.blocks);
			allDefs.blocks.Clear();
			result.InsertRange(insertionIndex, insertion);
			diagnostic = null;
			return true;
		}
	}
}
