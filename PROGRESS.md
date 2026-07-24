# RimWorld 1.6 migration

## Current work unit

- Added the 1.6 content layer without changing historical version folders.
- Moved the build output and package references to RimWorld 1.6.
- Replaced the obsolete `PawnRenderer` lovin render transpilers with a 1.6 retained-parameter patch.
- Moved random couple-pose initialization and animation-clock updates to main-thread hooks; parallel render workers now perform read-only, per-call transform calculations.
- Replaced the 1.4 positional romance transpiler with a guarded 1.6 selection-path insertion that branches to RimWorld's successful-interaction continuation only after the mod's interaction has succeeded.
- Preserved vanilla's null chew-toil `tickAction` and attached the profanity effect through `AddPreTickAction`, removing the Snowhare11415 ingest null dereference.
- Restored lovin facing, inward offset, and upper-layer selection to physical bed slots instead of nondeterministic job-driver callback order. Corrected the exclusive random range so either slot can receive the North-facing on-top variant.
- Added BridgeTools-only live animation capture, current-state probing, head-matrix logging, and temporary upper-head transparency diagnostics. No capture or test machinery was added to the normal mod assembly.

## Evidence

- Installed RimWorld 1.6 `Assembly-CSharp.dll` exposes the existing health, interaction, lovin, ingest, memory, UI, and fleck targets.
- `PawnRenderer.ParallelGetPreRenderResults` stores `GetDrawParms(...)` in `PreRenderResults.parms` before both `ParallelPreDraw` and the later draw phase consume it; the patch replaces that one call so both phases receive identical animated parameters.
- `DynamicDrawManager.DrawDynamicThings` starts on the main thread before its parallel pre-draw job, and `JobDriver_Lovin.MakeNewToils` initializes the persistent random pose before parallel rendering. Compiled-assembly inspection confirms those hooks and the guarded one-call transpiler replacement.
- Installed 1.6 `Pawn_InteractionsTracker.TryInteractRandomly` still has one `TryRandomElementByWeight<InteractionDef>` call followed by its normal interaction and a `brtrue` success continuation. The repository-owned contract emits and executes the transformed method: the forced control skips weighted selection and the normal interaction, the original control executes each once, and malformed inputs remain unchanged.
- The 1.6 package mirrors the established 1.4 defs because the required parent defs, texture paths, and sound clip paths remain valid pending live load verification.
- All 36 thought defs used for swearing bubbles are present in the active 1.6 Core/DLC data, but nine are no longer generated as `ThoughtDefOf` fields; the mod now resolves the verified names without failing startup.
- `dotnet build -c Release Source/RiceRiceBaby.csproj -v:q -clp:ErrorsOnly /p:RIMWORLD_MOD_DIR=` passed with zero warnings and errors. XML validation also passed for the 1.6 payload and metadata.
- The installed `rice-test` ingest contract targeted the exact `Snowhare11415` pawn. Vanilla `tickAction` was null, the appended action resolved to `RiceRiceBaby.Toils_Ingest_ChewIngestible_Patch`, invoking it succeeded, and `tickAction` remained null.
- The final live animation matrix contains 48 physical poses across all four bed rotations, repeated in both preparation-call orders: 96 series, 1,152 ordinary frames, 672 same-tick 50%-alpha diagnostic frames, and 96 head-motion CSV files. Every series contains 12 frames captured over live normal-speed game ticks after a fresh save reload.
- All 1,152 matrix rows preserve Hayhouse in physical slot zero and Bubbles in slot one; facing pairs are invariant to preparation order. Every on-top row places slot zero exactly 0.01 render units above slot one, every side-by-side row is same-layer, and all measured head centers remain within x 144.456–145.544 and z 121.456–122.543.
- The review gallery, GIFs, contact sheets, rotation overviews, per-series data, and combined CSV are under `artifacts/lovin-animation-review/lovin-final-20260723`.

## Remaining

- Release and publication remain separate from this migration work unit.
