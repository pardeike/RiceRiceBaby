# Build and delivery

Install .NET SDK `10.0.400` and Python 3. The companion restores the published
`RimBridgeServer.Sdk` 2.0.0 package from NuGet.org.
The package supplies a native .NET 10 SDK reference. The build excludes the SDK
from runtime output.

For local verification and packaging, run:

```sh
env -u RIMWORLD_MOD_DIR ./scripts/build-quiet.sh -c Release
```

The command runs the romance and delivery contracts, builds gameplay and its
companion, then stages and verifies the public ZIP. It prints exactly `ok` on
success. If a step fails, it stops and reports diagnostics with the full log
path. Logs are under ignored `artifacts/logs/`. Cancellation stops the active
subprocess group.

Outputs:

- Gameplay DLL: `1.7/Assemblies/RiceRiceBaby.dll`.
- Companion DLL: `artifacts/BridgeTools/RiceRiceBaby/RiceRiceBaby.BridgeTools.dll`.
- Complete mod directory: `artifacts/package/RiceRiceBaby/`.
- Public ZIP: `artifacts/RiceRiceBaby.zip`.

Both assemblies target .NET 10 and AnyCPU. The public ZIP excludes the
companion, bridge SDK, private Harmony, and debug files. Run the staged mod
directory when testing. The source checkout does not contain the complete
published resources under each load folder.

Gameplay retains `CrossPromotion.Install` and ships CrossPromotion `1.1.2`.
That package contains a .NET Framework 4.7.2 assembly. The main project explicitly
allows that asset fallback and suppresses `NU1701` for this package alone.
Compilation does not establish its live 1.7 behavior.

## Frozen published content

The repository's 1.6 DLL differs from the published DLL. Its 1.6 directory also
lacks published copies of shared textures and sounds. Rebuilding or assembling
1.6 content from this checkout would change the published payload.

Staging therefore starts from the published `v2.4.0.0` ZIP:

<https://github.com/pardeike/RiceRiceBaby/releases/download/v2.4.0.0/RiceRiceBaby.zip>

The expected SHA-256 is:

```text
b9078f51711175561a51698465641ec7ae4b8d1487e110639bdbb99c7ccd7606
```

The first build downloads this archive to ignored
`artifacts/frozen/RiceRiceBaby.zip`. Later builds verify and reuse it. A checksum
mismatch stops staging. Do not replace this baseline with a rebuilt DLL.

All published older DLLs and resources remain byte-identical in the staged
package. Staging updates only the About metadata, manifest, load folders, README,
and new 1.7 content. `Directory.Build.props` owns the version. Before staging,
the build synchronizes source `About/About.xml` and `About/Manifest.xml` with
`ModVersion`. Staging also uses that version.

The isolated 1.7 load folder keeps tracked copies of the shared textures and
sounds in source `1.7/Textures` and `1.7/Sounds`. Staging copies source `1.7/`
as is and never changes the frozen root copies. Put future resource changes
under `1.7/`. The whip animation reads `1.7/Textures/Whip/`.

## Authorized local installation

Use the active Mods path, including its logical app path when Mods is a symlink:

```sh
RIMWORLD_MOD_DIR="/path/to/RimWorld.app/Mods" ./scripts/build-quiet.sh -c Release
```

The command refuses installation while RimWorld runs. It never stops or starts
the game. Paired delivery requires the sibling `BridgeTools/` directory.

The deployment lock uses the physical Mods path. It encloses the stopped-game
check, companion build, input verification, copy, and output verification.
The main mod goes into `Mods/RiceRiceBaby/`. Its companion goes into sibling
`Mods/../BridgeTools/RiceRiceBaby/`. The verified public ZIP goes beside the mod
directory as `Mods/RiceRiceBaby.zip`.

If older installed files differ from the frozen published payload, delivery
stops before replacing anything. Preserve those files and resolve the
difference explicitly. Delivery also refuses a mod-directory symlink.

If older installed files match, delivery leaves those files in place. It does
not remove their directories, copy over the files, or update their timestamps.
Their inodes and modification times remain unchanged. Delivery replaces only
the active `1.7/` directory, current metadata, companion bundle, and ZIP.

After copying, delivery compares the complete installed file set with staging.
It checks the ZIP and companion against the local outputs. Companion files stay
outside the public mod and ZIP.

For a public candidate without development tools, pass
`-p:BuildBridgeTools=false`. This changes packaging scope and does not authorize
publication. Runtime validation requires a separate clean startup and new game.
