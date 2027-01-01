# SharedSetup

[![Latest release](https://img.shields.io/github/v/release/oktay-du/SharedSetup)](https://github.com/oktay-du/SharedSetup/releases/latest) [![Downloads](https://img.shields.io/github/downloads/oktay-du/SharedSetup/total)](https://github.com/oktay-du/SharedSetup/releases) [![Windows](https://github.com/oktay-du/SharedSetup/actions/workflows/windows.yml/badge.svg?branch=main)](https://github.com/oktay-du/SharedSetup/actions/workflows/windows.yml) [![CodeQL](https://github.com/oktay-du/SharedSetup/actions/workflows/codeql.yml/badge.svg?branch=main)](https://github.com/oktay-du/SharedSetup/actions/workflows/codeql.yml)

[Check Python environments, package pins and offline recovery](docs/PYTHON.md) · Source build

[![SharedSetup · Build one EXE for setup and repair](docs/images/setup-cover.png)](https://oktay-du.github.io/SharedSetup/)

**Build one EXE for setup and repair.** Turn an app folder and a JSON profile into a Windows installer. Run the same EXE to update, repair, move or remove the app.

[Project website](https://oktay-du.github.io/SharedSetup/) · [Latest stable release](https://github.com/oktay-du/SharedSetup/releases/latest) · [Upgrade guide](docs/UPGRADE.md) · [Windows build paths](docs/BUILD-PATH.md) · [Dependency checks and updates](docs/DEPENDENCIES.md)

See the [v4 guide](docs/V4.md) for profile migration, empty-folder handling, device checks and optional publisher signing.

Windows packaging teams can now review [machine-wide Python approval and offline builds](docs/V3.md). The resolver uses the latest stable engine by default. To reproduce a build, pin the engine tag and both SHA-256 values.

Build a single Windows x64 installer from a clean application folder and a JSON profile. The same executable opens setup and maintenance in German, English or Turkish. Each application has its own version and installation record. The engine uses independent tags such as `v1` and `v3`.

## Package an app

Download the Windows x64 archive from [Releases](https://github.com/oktay-du/SharedSetup/releases/latest) and verify its SHA-256. Extract it and open PowerShell 7.2 or later. Prepare a clean folder containing the desktop executable, program files and license texts. Put the profile outside that folder. Adapt [the sample](profile.example.json) to the exact file names.

```powershell
$job = Start-Process .\SharedSetup.exe -Wait -PassThru -ArgumentList '--pack profile.json payload Editor-Setup.exe'
if ($job.ExitCode) { throw 'Packaging failed' }
```

Open `Editor-Setup.exe` from outside the installation directory. The output includes the x64 .NET desktop runtime. The installer runs as the current user. New installations propose a per-user Programs folder. An explicit drive-root AI directory is available for existing layouts. SharedSetup checks links, package hashes and file ownership before replacement. Preserve the source digest, build lock and final executable together.

## Use in a build

Use [Pack.ps1](Pack.ps1) and [Resolve.ps1](Resolve.ps1) from a reviewed revision in the same folder. On Windows, run the following after the application build. The SHA-256 identifies the exact source archive.

```powershell
./Pack.ps1 -AppProfile ./profile.json -Payload ./payload -Output ./Editor-Setup.exe -SourceSha256 (Get-FileHash ./source.zip).Hash
```

The resolver selects the latest stable engine once per build. It verifies the archive against the release asset digest, extracts the engine and checks its hash. GitHub is the trust source. Keep the prior lock beside the installer so a downgrade or a changed asset under the same tag stops packaging. The lock records engine, source, profile, managed files and installer hashes. The engine used during packaging is frozen into that installer. A newer engine requires a new package, including when the application version stays the same. Ship the new setup alongside the same app build. Use Repair with the same payload for maintenance.

For Windows GitHub Actions, call the composite action from a trusted workflow. Supply the approved payload and an output path outside it. Use a source archive created from the exact build revision. Keep locks in a private build cache.

```yaml
- uses: oktay-du/SharedSetup/.github/actions/package@v3
  with:
    profile: packaging/profile.json
    payload: dist/app
    output: dist/Editor-Setup.exe
    source: ${{ steps.source.outputs.sha256 }}
```

Set a scheduled build check and include the resolved engine digest in the app build key. Run `./Resolve.ps1 -PreviousLock ./Editor-Setup.exe.lock.json` to check for changes. Each consumer owns its build trigger and approves its releases. Private builds can perform this check locally.

## Profile

| Field | Meaning |
|---|---|
| Id | Permanent lowercase identifier starting with a letter. Use digits and hyphens as needed. |
| Name | Stable display name for the Start menu and Desktop. |
| Version | Three numeric parts. Advance this for a new app version. |
| BuildRevision | Optional integer, default zero. Increase it to change the payload at the same app version. |
| Folder | Suggested folder name under the current user's Programs directory. |
| Entry | Relative GUI executable. Use forward slashes. Its folder is used for PATH. |
| Licenses | Required offline texts in the payload. Include third-party notices. |
| Preserve | Relative files and subtrees seeded on first install and protected afterwards. |
| AllowMove | Enable only for verified portable apps. External profiles stay at their existing locations. |
| Components | Optional list of shared file dependencies. |

Use only redistributable files from a trusted build. All files in the supplied directory are included. Keep profiles, test results, signing material and development data outside it. Review license terms for each program prior to distribution.

## Installer tour

The preview uses a sample editor. Machine-wide Python approval is optional and requires a separate administrator decision. The installer does not grant it automatically.

![SharedSetup · destination and shortcuts, package contents, installation plan](docs/images/setup-walkthrough.gif)

[Destination and shortcuts](docs/images/setup-view-1.png) · [Package contents](docs/images/setup-view-2.png) · [Installation plan](docs/images/setup-view-3.png)

## Maintenance

Setup records file hashes under `%LOCALAPPDATA%\SharedSetup\v1\<Id>`. It also registers the maintenance executable in Windows Installed Apps. Update and repair bind to the recorded destination. Use adopt for a byte-matching layout. The update action also recognizes approved legacy inventories. See [the upgrade contract](docs/UPGRADE.md).

The installer stages content and checks hashes and locks. Close running instances before applying a plan. A pending operation must be recovered first. A successful change retains one transaction for rollback. Uninstall keeps user files, preserved paths and modified program files. The protected maintenance cache can occupy additional disk space after removal. Move requires portable data and a clean file inventory. Absolute application settings require app-side migration. Links and PATH target the current user. Existing terminals need a fresh session to see changes.

## Components

Use `Components` to register a shared file by exact digest across consumer profiles. Each record has Id, Purpose, Provider, Version, Channel, File, Digest (SHA-256), License (one of the offline texts), Required, and optionally Url and Bytes. For online assets choose a pinned HTTPS URL with a direct response and a preview channel. Users can select a verified copy or download a matching file after reviewing its license. Downloads use the per-user App-Verbund directory. Existing environments stay under their original owners. Applications run their own backend tests before using a runtime. Drivers, Python package solving, model downloads and device tests belong to the corresponding runtime providers.

## Automation

Use PowerShell Start-Process with -Wait -PassThru. Check the exit code of every step. A successful command returns 0. Set SHAREDSETUP_REPORT to a private writable file to capture diagnostics.

| Arguments on the packaged executable | Effect |
|---|---|
| `--info file.json` | Read package inventory |
| `--state file.json` | Read installed state and recovery flags |
| `--plan install D:\Apps\Editor` | Inspect an installation |
| `--apply install D:\Apps\Editor --confirm --accept` | Install after reviewing all license texts |
| `--apply update D:\Apps\Editor --confirm --accept` | Update that installation |
| `--apply uninstall D:\Apps\Editor --confirm --remove-program` | Remove managed program files |
| `--apply rollback D:\Apps\Editor --confirm` | Recover the recorded transaction |

Other actions are adopt, repair, integrate and move. Adopt and repair require --accept. Supply --no-links and --no-path to disable those integrations. Use the GUI for interactive review. Run setup only from a trusted source. Hashes detect changes. Publisher authentication requires a separate trusted distribution channel. The v3 footer assumes a finished executable. Distribute detached signatures separately.

## Build and test

Use .NET 10 SDK on Windows x64. Run `dotnet publish -c Release -o dist` and run `./Test.ps1` followed by `./TestMigration.ps1`. Tests use disposable folders and a unique application ID. They exercise the actual Windows engine and UI with a synthetic payload.

Original code is distributed under [PolyForm Noncommercial 1.0.0](LICENSE). Bundled runtime terms are supplied separately in the release archive.


## Rebuild on an engine change

Keep Pack.ps1, Resolve.ps1 and CheckBuild.ps1 together. In each Windows build pipeline run the check after a source or profile change and on a periodic schedule. Persist the installer and lock between runs. Pass the SHA-256 of the exact application source archive. Include the lock hash of external dependencies in that archive. If the result requires a rebuild, run the regular app build followed by Pack.ps1. A build can also call Pack.ps1 unconditionally. Private consumers keep this job on their own machine.

~~~powershell
$sourceHash=(Get-FileHash ./source.zip).Hash
$assessment=./CheckBuild.ps1 -AppProfile ./profile.json -Installer ./Editor-Setup.exe -SourceSha256 $sourceHash
if ($assessment.rebuild) {
    ./Pack.ps1 -AppProfile ./profile.json -Payload ./payload -Output ./Editor-Setup.exe -SourceSha256 $sourceHash
}
~~~

The Windows engine manages one location per app ID and user. It can adopt a matching payload, detect file changes, preserve listed data and restore one previous transaction. Configuration migration across different layouts, app health probes and approval for additional third-party installers require product-specific validation. The shared inventory checks SHA-256 file identity. A single digest does not certify a whole runtime or GPU backend. User PATH and user shortcuts are selectable. Protected system locations require Windows write permission. Keep an external installer for recovery. The uninstaller opens from Windows Settings or the app setup. The recovery cache remains available after removing the program.
