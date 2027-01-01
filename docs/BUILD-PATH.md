# Windows build paths

Use **Short path** when a new installation or a deliberate move would put deeply nested files under a long parent directory. The button keeps the profile default when it is already shorter. An update or repair uses the existing location. The field for a move has no effect on those operations.

## Automatic checks

Setup now checks both PATH scopes during planning and verifies registration before committing. A new install can suggest a shorter unused destination automatically. Read the [repair rules and recovery instructions](DEPENDENCIES.md) before applying system-wide changes.

## What Setup checks

- The preview counts the combined machine and user PATH after variable expansion. The installation plan shows the resulting length for the chosen operation. The installer skips an entry already present in either scope, ignoring case, surrounding quotes and a trailing directory separator.
- Setup warns above 5,591 characters. That leaves an estimated 2,600 characters for a developer shell. Toolchains vary. Even a shorter PATH can be a problem for a long command line.
- For a new PATH entry the installer reserves space for the command that sets the variable. If adding it would exceed the 8,191-character cmd.exe line limit, choose a shorter path or clear **PATH**. A move that reduces an existing overrun can proceed.
- A separate warning at 260 characters concerns the longest application file name including its path. Some older tools still need short paths. Enabling long file names does not increase the command interpreter limit.
- Keep shared CLI launchers in one directory. Keep version-specific compiler, SDK and Python environment directories local to the build. Do not copy the full process PATH to the user or system setting.

## Building from the source checkout

Use PowerShell 7.2 or newer and Visual Studio C++ x64 tools. For CUDA, install the matching system compiler. From the project root run the following commands as needed.

```powershell
# Check the x64 developer environment and CUDA compiler
.\Start-ShortBuild.ps1 -Check -Cuda

# Start an interactive developer shell
.\Start-ShortBuild.ps1

# Run a trusted batch build using a temporary PATH
.\Start-ShortBuild.ps1 -Cuda -BuildFile (Resolve-Path .\build.cmd).Path
```

The script selects system and build tool directories and runs vcvars64 in a child shell. Use -ExtraDirectory for additional trusted absolute directories. The script restores the caller's PATH on success and on failure and leaves the registry untouched. It does not repair third-party installers. Start from a trusted directory and open a fresh terminal after changing Windows environment variables.

[Microsoft documentation on cmd.exe limits](https://learn.microsoft.com/en-us/troubleshoot/windows-client/shell-experience/command-line-string-limitation)

## Check a third-party program before installation

Pass the proposed directory containing the executable. The optional relative file length is measured from that directory, without a leading separator. The script only reads PATH and does not create folders.

```powershell
.\Test-InstallPath.ps1 'C:\Apps\Example\bin' -LongestRelativeFile 120
.\Test-InstallPath.ps1 'C:\Apps\Example\bin' -Json -Strict
```

Use -Strict in unattended builds to stop on warnings. The estimate covers the specified directory. Check again after a third-party installer runs, since it may register additional tools.
