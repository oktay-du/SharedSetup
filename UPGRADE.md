# Windows upgrade contract for v3

## Existing SharedSetup installs

Keep the same product ID, display name and three-part application version scheme. Windows setup recognizes the v1 receipt at its established per-user location. Run the new installer outside the program directory. Update uses the registered location. A same-version engine refresh requires an identical payload and revision. For new program bytes, increase the application version or increment the optional integer BuildRevision. A missing revision means zero. A lower revision of the same version cannot replace a registered app. Rollback restores the prior program and maintenance registration.

## Older program folders

From a clean verified release archive, prepare the actual installed layout, including bundled runtimes and the matching launcher. Check the original publisher signature and the expected release checksum before preparing the inventory. Keep private user folders outside the reference. Only include vendor files. Use the same ID as the new application and set the prior Version, Entry and Preserve fields in its historical profile.

~~~powershell
$task=Start-Process ./SharedSetup.exe -ArgumentList '--inventory prior.json verified-payload inventory.json' -Wait -PassThru
if ($task.ExitCode) { throw 'Inventory generation failed' }
(Get-FileHash ./inventory.json).Hash
~~~

Review the inventory and record its SHA-256 in trusted build configuration. Run the builder with the reviewed digest. Supply one inventory or a JSON array with up to 128 approved inventories, including explicit variants for supported layouts. Keep delivery files, profiles, inventories and outputs outside each payload directory.

~~~powershell
$argsForBuild=@{
    AppProfile='./current.json'
    Payload='./new-content'
    Output='./ExampleSetup.exe'
    SourceSha256=$sourceHash
    Baseline='./inventory.json'
    BaselineSha256=$approvedDigest
}
./Pack.ps1 @argsForBuild
~~~

For an offline build use the extracted engine and pass these arguments directly through ProcessStartInfo.ArgumentList. Check the exit code. The baseline pin must be the previously approved value.

~~~text
--pack current.json new-content ExampleSetup.exe inventory.json APPROVED_SHA256
~~~

Pass the same inventory and pin to CheckBuild.ps1. The composite action accepts inventory and inventory-sha256. Resolve.ps1 also accepts -SetupTag, -ReleaseSha256 and -EngineSha256 together for an approved stable build. The default continues to track the newest stable release. Recheck the product lock after every build. The publisher must authenticate the complete finished installer with a detached signature verified before handoff. Keep the executable footer intact.

## Apply an upgrade

Choose the old program folder and select the upgrade button. The command-line equivalent is shown below. An unregistered installation needs exactly one matching trusted inventory. Matching checks the old launcher and managed files against the reference before any program change. Inventories which differ only by protected defaults and share the same data policy and version count as one. Modified binaries, conflicting new files and ambiguous layouts stop the plan. A modified program file must first be reviewed or restored from verified media. Keep a copy of any local code edits.

~~~text
--plan update "D:\Apps\Example" --no-path --no-links
--apply update "D:\Apps\Example" --confirm --accept --no-path --no-links
--apply rollback "D:\Apps\Example" --confirm
~~~

The update replaces known program files, leaves unmanaged files in place and retains an undo journal for one transaction. Reverting an imported layout restores its files and clears the new registration. Keep the previous vendor installer and separate backups for external profiles. Run a dry plan first. Close the app and its workers before applying the plan.

## Profiles and shortcuts

List all data files and directories in Preserve relative to the application root using forward slashes. Data paths from both inventories survive an update. Existing files are retained byte for byte. The engine also recognizes common local settings and database names. Package manifests such as Cargo.toml and pyproject.toml remain managed. External profiles stay at their existing paths. Format conversions, path rewriting for absolute references, version-specific database upgrades and user-specific Python environments require application checks. Review the protected list on every build. Move is restricted to verified portable layouts.

Existing shortcuts are read with the native Windows Shell Link interface. SharedSetup checks ownership, launcher target and arguments. Other shortcut owners and extra arguments stop replacement. To change shortcuts on an installation that opted out earlier, select the desired boxes and apply the integration settings. The command line supports --links, --desktop, --menu, --no-links, --no-desktop, --no-menu, --path and --no-path. Omitted choices retain their recorded values. Conflicting switches stop execution.

~~~text
--apply integrate "D:\Apps\Example" --confirm --links --no-path
--apply integrate "D:\Apps\Example" --confirm --no-desktop --menu --no-path
~~~

Run TestMigration.ps1 after Test.ps1 on Windows. The migration test constructs two synthetic versions and checks a wrong pin, locally edited program files, protected profiles, a read-only plan, an update, rollback and removal. Run real shortcuts tests on a disposable user desktop when qualifying a build.
