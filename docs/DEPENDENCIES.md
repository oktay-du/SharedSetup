# Shared Windows dependencies

The Windows profiles in [apps.json](../catalog/apps.json) use the same embedded [package targets](../src/DependencyBaseline.cs), [command catalog](../src/BuildInventory.cs) and [version checks](../src/VersionProbe.cs). A profile can still require an exact component digest. Locally discovered files only satisfy that requirement when the file name and SHA-256 match. A build tool or optional integration missing from the catalog scan does not block every app.

## Using the installer

Open **Programs and runtimes → Dependencies & updates** or start the engine with `--dependency-ui`.

1. **This app** shows the relevant files. **All tools** includes the other profiles. Search order, the first file, multiple providers and file versions are separate signals. The file scan runs locally. A detected wrapper can still point to a missing interpreter.
2. **Check updates** asks WinGet for installed versions and available updates. A temporary inventory is removed after reading. Only exact IDs in the embedded list are eligible. The Available column is advisory. Missing optional apps start unchecked. A separate local installation, a newer package, ambiguous version, protected stack or shadowed command requires review.
3. **Apply selection** shows the target IDs and versions for approval, including the package agreements. WinGet installs the exact targets from its winget source and checks installer hashes. It may prompt for elevation. Recheck the resulting package list and executable versions. Package transactions have their own recovery procedures.
4. **Test commands** is an explicit, non-elevated check for trusted machines. It runs a limited set of version commands. Obsidian and Readest use file metadata. A Match verifies the queried version. It does not test a GPU workload or an entire application. A Package result only covers registration. Use **Python details** for runtime approval. Preserve existing Python, CUDA, Visual Studio and Rust toolchain pins. Use the vendor or toolchain manager for protected upgrades.
5. Checking updates also checks the [Windows targets](../catalog/windows.json) on the main branch of oktay-du/SharedSetup. SharedSetup applies the newest accepted revision to the registered app profiles. WinGet candidate versions remain advisory. Each installation still requires a selection and confirmation.

## Sharing a tested version

Edit catalog/windows.json after testing the new version on the supported machines. Increase Revision and change only the required values in Versions. Keep all existing IDs. Test with the --validate-targets command below. Once the catalog reaches main, clients using this feature retrieve it automatically during the next update check. This works independently of the app release cycle.

The installer fetches only a bounded JSON document from a fixed HTTPS endpoint. It refuses redirects, unknown keys, downgrades, edits to protected packages, SDK channel switches and conflicting values at the same revision. A cached revision supports offline operation. New package providers, commands, native binaries and Python or CUDA pins require a reviewed engine change. An elevated session uses the embedded baseline. The catalog is shared per Windows account and contains no machine inventory.

## Offline batch installation

Open **Local packages**, choose a folder and select the missing tools. Review the sources, versions and licensing before installing. The built-in file checks apply to these exact builds. An archive from another build requires a new reviewed hash in ToolDigests.cs. The packages are private local inputs and are not distributed with the installer.

| Inputs | Installation |
| --- | --- |
| comfy.exe and studio.exe | Current-user Comfy Desktop and OMP Studio vendor installers |
| llama.zip | llama.cpp CUDA and Vulkan server. Requires matching local CUDA 13.5 cuBLAS libraries |
| docker.zip and omp.zip | Docker client and OMP CLI. A Docker engine is separate |
| tensorfold.zip | Native TensorFold executable |
| splice.zip | NeuralSplice and LayerSplice wheels for the current Python 3.14.11 user plus two native helpers |
| unsloth.zip and lu.zip | Portable Unsloth Studio Desktop and Locally Uncensored program files |
| kiwix.zip and kiwixserve.zip | Kiwix Desktop and Kiwix Serve |

The installer verifies SHA-256 before running a setup or extracting an archive. Non-installer payloads go under the user's SharedSetup tools directory. CLI launchers share a single user PATH directory. Existing providers are reported separately. An error in one package is reported in its row and the batch continues. A green result covers deployment and registration. It does not certify training, inference, a Docker daemon or model availability. No weights or user profiles are part of the transfer.

## PATH behavior

Install, update, repair, adoption, move and integration preview the ordered machine and user paths. With PATH enabled, setup removes redundant fixed local entries, empty separators and confirmed missing local directories. The first valid match wins. Known replacements require the expected executable. Existing launchers for Obsidian and Readest take precedence over adding a second folder. Other missing locations may require manual registration. Review the plan before applying, especially for temporary directories. Unknown variables, inaccessible paths, network paths and reparse points are preserved for review. Uninstall only removes an owned app entry. The app rollback journal covers user PATH changes made with the app.

The system repair is separately approved and runs elevated. It recomputes its plan locally and does not import folders from another user's profile. Recognized program folders include the pinned Microsoft PowerShell MSIX, native 7-Zip and Blender. Application-specific Python DLL folders are never promoted to the system PATH. Long PATH values are deduplicated and checked against the cmd.exe budget. The installer proposes a shorter unused default for new installs and never truncates the PATH. Use [the isolated build environment](BUILD-PATH.md) if legitimate tool directories still exceed the build budget.

## Diagnostics

Run these commands from PowerShell. Use standard output redirection with WinExe binaries. The PATH previews contain local paths and should stay private.

~~~powershell
.\SharedSetup.exe --dependency-ui
.\SharedSetup.exe --dependency-ui C:\OfflineTools
.\SharedSetup.exe --validate-targets .\catalog\windows.json
.\SharedSetup.exe --dependencies suite > files.json
.\SharedSetup.exe --dependency-status > packages.json
.\SharedSetup.exe --dependency-updates > available.json
.\SharedSetup.exe --test-commands --confirm > commands.json
.\SharedSetup.exe --user-path-plan > user.json
.\SharedSetup.exe --system-path-plan > system.json
~~~

Standalone repairs accept `--repair-user-path --confirm` or `--repair-system-path --confirm`. Use `--undo-user-path --confirm` or `--undo-system-path --confirm` for the latest standalone repair in that scope. Recovery stops if PATH changed since that repair. Reopen terminals to inherit the new environment.
