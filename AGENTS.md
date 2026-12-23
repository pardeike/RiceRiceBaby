# Project workflow

- Run `env -u RIMWORLD_MOD_DIR ./scripts/build-quiet.sh` for the local Release build and all checks. It never deploys.
- Set `RIMWORLD_MOD_DIR` to the RimWorld 1.7 `Mods` directory to also deploy and create the ZIP. A running game stops the deployment.
- The command prints `ok`, or the failed step and the log path.
- `.steam-mods.json` repeats the mod version, the package versions and the image sizes for `modctl validate` in steam-mods. Update it when they change.
- Keep `scripts/rimworld_deploy_guard.py` as rendered from the steam-mods template. `scripts/stage-mod.py` owns the package and installation rules.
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
