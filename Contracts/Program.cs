using HarmonyLib;
using RiceRiceBaby;
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;

namespace RiceRiceBaby.Contracts
{
	static class Program
	{
		static int Main()
		{
			try
			{
				var shortContract = BuildExecutableContract(OpCodes.Brtrue_S);
				VerifyForcedPath(shortContract);
				VerifyOriginalPath(shortContract);
				var longContract = BuildExecutableContract(OpCodes.Brtrue);
				VerifyForcedPath(longContract);
				VerifyOriginalPath(longContract);
				VerifyNegativeControls();
				Console.WriteLine("{\"contract\":\"romance_transpiler\",\"shortBranch\":true,\"longBranch\":true,\"forced\":true,\"original\":true,\"negative\":true,\"result\":\"pass\"}");
				return 0;
			}
			catch (Exception exception)
			{
				Console.Error.WriteLine("{\"contract\":\"romance_transpiler\",\"result\":\"fail\",\"error\":\"" + Escape(exception.Message) + "\"}");
				return 1;
			}
		}

		static Func<FakeTracker, bool> BuildExecutableContract(OpCode successBranchOpcode)
		{
			var randomSelection = RequiredMethod(typeof(FakeGenCollection), nameof(FakeGenCollection.TryRandomElementByWeight)).MakeGenericMethod(typeof(FakeInteraction));
			var pawnField = RequiredField(typeof(FakeTracker), nameof(FakeTracker.pawn));
			var selectRomanceAttempt = RequiredMethod(typeof(FakeMod), nameof(FakeMod.SelectRomanceAttempt));
			var tryInteractWith = RequiredMethod(typeof(FakeTracker), nameof(FakeTracker.TryInteractWith));
			var weight = RequiredMethod(typeof(FakeClosure), nameof(FakeClosure.Weight));
			var dynamicMethod = new DynamicMethod("romance_transpiler_contract", typeof(bool), new[] { typeof(FakeTracker) }, typeof(Program).Module, true);
			var generator = dynamicMethod.GetILGenerator();
			_ = generator.DeclareLocal(typeof(object));
			var allDefsLocal = generator.DeclareLocal(typeof(List<FakeInteraction>));
			_ = generator.DeclareLocal(typeof(object));
			var closureLocal = generator.DeclareLocal(typeof(FakeClosure));
			var resultLocal = generator.DeclareLocal(typeof(FakeInteraction));
			var selectionStart = generator.DefineLabel();
			var selectionFailed = generator.DefineLabel();
			var interactionSucceeded = generator.DefineLabel();

			var allDefs = new CodeInstruction(OpCodes.Ldloc_1);
			allDefs.labels.Add(selectionStart);
			var failed = new CodeInstruction(OpCodes.Ldc_I4_0);
			failed.labels.Add(selectionFailed);
			var succeeded = new CodeInstruction(OpCodes.Ldc_I4_1);
			succeeded.labels.Add(interactionSucceeded);
			var instructions = new List<CodeInstruction>
			{
				new CodeInstruction(OpCodes.Newobj, RequiredConstructor(typeof(List<FakeInteraction>))),
				new CodeInstruction(OpCodes.Stloc_S, allDefsLocal),
				new CodeInstruction(OpCodes.Newobj, RequiredConstructor(typeof(FakeClosure))),
				new CodeInstruction(OpCodes.Stloc_S, closureLocal),
				new CodeInstruction(OpCodes.Br, selectionStart),
				allDefs,
				new CodeInstruction(OpCodes.Ldloc_3),
				new CodeInstruction(OpCodes.Ldftn, weight),
				new CodeInstruction(OpCodes.Newobj, RequiredConstructor(typeof(Func<FakeInteraction, float>), typeof(object), typeof(IntPtr))),
				new CodeInstruction(OpCodes.Ldloca_S, resultLocal),
				new CodeInstruction(OpCodes.Call, randomSelection),
				new CodeInstruction(OpCodes.Brfalse, selectionFailed),
				new CodeInstruction(OpCodes.Ldarg_0),
				new CodeInstruction(OpCodes.Ldloc_3),
				new CodeInstruction(OpCodes.Ldfld, RequiredField(typeof(FakeClosure), nameof(FakeClosure.recipient))),
				new CodeInstruction(OpCodes.Ldloc_S, resultLocal),
				new CodeInstruction(OpCodes.Call, tryInteractWith),
				new CodeInstruction(successBranchOpcode, interactionSucceeded),
				failed,
				new CodeInstruction(OpCodes.Ret),
				succeeded,
				new CodeInstruction(OpCodes.Ret),
			};

			Require(RomanceTranspiler.TryInsert(instructions, randomSelection, pawnField, selectRomanceAttempt, tryInteractWith, out var transformed, out var diagnostic), diagnostic);
			Require(transformed.Count == instructions.Count + 8, "transpiler inserted an unexpected instruction count");
			Require(transformed[12].opcode == successBranchOpcode, "transpiler did not preserve the installed success-branch encoding");
			Require(transformed[5].labels.Contains(selectionStart), "transpiler did not move selection-entry labels to the forced probe");
			Require(allDefs.labels.Count == 0, "transpiler left selection-entry labels on the original argument load");
			Emit(generator, transformed);
			return (Func<FakeTracker, bool>)dynamicMethod.CreateDelegate(typeof(Func<FakeTracker, bool>));
		}

		static void VerifyForcedPath(Func<FakeTracker, bool> contract)
		{
			ResetCounters(forcedOutcome: true);
			Require(contract(new FakeTracker()), "forced path did not reach the success continuation");
			Require(FakeMod.selectCalls == 1, "forced path did not invoke the forced-romance probe exactly once");
			Require(FakeGenCollection.selectionCalls == 0, "forced path invoked the weighted selector");
			Require(FakeTracker.interactionCalls == 0, "forced path invoked the normal TryInteractWith path");
		}

		static void VerifyOriginalPath(Func<FakeTracker, bool> contract)
		{
			ResetCounters(forcedOutcome: false);
			Require(contract(new FakeTracker()), "original path did not reach the success continuation");
			Require(FakeMod.selectCalls == 1, "original path did not invoke the forced-romance probe exactly once");
			Require(FakeGenCollection.selectionCalls == 1, "original path did not invoke the weighted selector exactly once");
			Require(FakeTracker.interactionCalls == 1, "original path did not invoke normal TryInteractWith exactly once");
		}

		static void VerifyNegativeControls()
		{
			var randomSelection = RequiredMethod(typeof(FakeGenCollection), nameof(FakeGenCollection.TryRandomElementByWeight)).MakeGenericMethod(typeof(FakeInteraction));
			var pawnField = RequiredField(typeof(FakeTracker), nameof(FakeTracker.pawn));
			var selectRomanceAttempt = RequiredMethod(typeof(FakeMod), nameof(FakeMod.SelectRomanceAttempt));
			var tryInteractWith = RequiredMethod(typeof(FakeTracker), nameof(FakeTracker.TryInteractWith));

			Require(RomanceTranspiler.TryInsert(Array.Empty<CodeInstruction>(), randomSelection, pawnField, selectRomanceAttempt, tryInteractWith, out var emptyResult, out _) == false, "empty IL unexpectedly matched the anchor");
			Require(emptyResult.Count == 0, "empty IL changed after a failed anchor match");
			var malformed = new[]
			{
				new CodeInstruction(OpCodes.Nop),
				new CodeInstruction(OpCodes.Nop),
				new CodeInstruction(OpCodes.Nop),
				new CodeInstruction(OpCodes.Nop),
				new CodeInstruction(OpCodes.Ldloca_S, 4),
				new CodeInstruction(OpCodes.Call, randomSelection),
			};
			Require(RomanceTranspiler.TryInsert(malformed, randomSelection, pawnField, selectRomanceAttempt, tryInteractWith, out var malformedResult, out _) == false, "malformed IL unexpectedly matched the anchor");
			Require(malformedResult.Count == malformed.Length, "malformed IL changed after a failed anchor match");
		}

		static void Emit(ILGenerator generator, IEnumerable<CodeInstruction> instructions)
		{
			foreach (var instruction in instructions)
			{
				foreach (var label in instruction.labels)
					generator.MarkLabel(label);
				if (instruction.operand == null)
					generator.Emit(instruction.opcode);
				else if (instruction.operand is MethodInfo method)
					generator.Emit(instruction.opcode, method);
				else if (instruction.operand is ConstructorInfo constructor)
					generator.Emit(instruction.opcode, constructor);
				else if (instruction.operand is FieldInfo field)
					generator.Emit(instruction.opcode, field);
				else if (instruction.operand is LocalBuilder local)
					generator.Emit(instruction.opcode, local);
				else if (instruction.operand is Label label)
					generator.Emit(instruction.opcode, label);
				else
					throw new InvalidOperationException("unsupported contract IL operand " + instruction.operand.GetType().FullName);
			}
		}

		static void ResetCounters(bool forcedOutcome)
		{
			FakeMod.forcedOutcome = forcedOutcome;
			FakeMod.selectCalls = 0;
			FakeGenCollection.selectionCalls = 0;
			FakeTracker.interactionCalls = 0;
		}

		static MethodInfo RequiredMethod(Type type, string name)
		{
			return type.GetMethod(name, BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic) ?? throw new MissingMethodException(type.FullName, name);
		}

		static FieldInfo RequiredField(Type type, string name)
		{
			return type.GetField(name, BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic) ?? throw new MissingFieldException(type.FullName, name);
		}

		static ConstructorInfo RequiredConstructor(Type type, params Type[] argumentTypes)
		{
			return type.GetConstructor(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, argumentTypes, null) ?? throw new MissingMethodException(type.FullName, ".ctor");
		}

		static void Require(bool condition, string message)
		{
			if (condition == false)
				throw new InvalidOperationException(message);
		}

		static string Escape(string value)
		{
			return value.Replace("\\", "\\\\").Replace("\"", "\\\"");
		}

		sealed class FakeInteraction
		{
		}

		sealed class FakePawn
		{
		}

		sealed class FakeTracker
		{
			public static int interactionCalls;
			public FakePawn pawn = new FakePawn();

			public bool TryInteractWith(FakePawn recipient, FakeInteraction interaction)
			{
				interactionCalls++;
				return true;
			}
		}

		sealed class FakeClosure
		{
			public FakePawn recipient = new FakePawn();

			public float Weight(FakeInteraction interaction)
			{
				return 1f;
			}
		}

		static class FakeGenCollection
		{
			public static int selectionCalls;

			public static bool TryRandomElementByWeight<T>(List<T> values, Func<T, float> weight, out T result)
			{
				selectionCalls++;
				result = (T)Activator.CreateInstance(typeof(T), true);
				return true;
			}
		}

		static class FakeMod
		{
			public static bool forcedOutcome;
			public static int selectCalls;

			public static bool SelectRomanceAttempt(List<FakeInteraction> interactions, FakePawn initiator, FakePawn recipient, out FakeInteraction result)
			{
				selectCalls++;
				result = forcedOutcome ? new FakeInteraction() : null;
				return forcedOutcome;
			}
		}
	}
}
