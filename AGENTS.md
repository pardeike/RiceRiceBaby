# Project workflow

- Run `env -u RIMWORLD_MOD_DIR ./scripts/build-quiet.sh -c Release` for local verification and packaging.
- For authorized delivery, set `RIMWORLD_MOD_DIR` to the active RimWorld 1.7 Mods path and run the same command.
- Read `scripts/README.md` for prerequisites, outputs, frozen content, and delivery rules.
- Build current gameplay and companion code for .NET 10 and AnyCPU.
- Restore the published `RimBridgeServer.Sdk` 2.0.0 companion dependency from NuGet.org.
- For each port, bump `ModVersion` in `Directory.Build.props`.
- The normal build must synchronize both `About/About.xml` and `About/Manifest.xml` from `ModVersion`.
- Never rebuild or modify the existing `1.6/` DLLs or resources.
- Preserve all older version folders and shared `Assemblies/`, `Textures/`, and `Sounds/` files.
- During delivery, leave matching older installed files in place, including their inodes and modification times.
- If installed 1.6, other older, or shared payload files differ from the frozen published baseline, fail before changing installed files.
- Put current resource changes under `1.7/`.
- Keep startup patch notes and live validation with their assigned owner during concurrent work.
