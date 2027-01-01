# SharedSetup

[![Latest release](https://img.shields.io/github/v/release/oktay-du/SharedSetup)](https://github.com/oktay-du/SharedSetup/releases/latest) [![Downloads](https://img.shields.io/github/downloads/oktay-du/SharedSetup/total)](https://github.com/oktay-du/SharedSetup/releases) [![Windows](https://github.com/oktay-du/SharedSetup/actions/workflows/windows.yml/badge.svg?branch=main)](https://github.com/oktay-du/SharedSetup/actions/workflows/windows.yml) [![CodeQL](https://github.com/oktay-du/SharedSetup/actions/workflows/codeql.yml/badge.svg?branch=main)](https://github.com/oktay-du/SharedSetup/actions/workflows/codeql.yml)

**Build one Windows installer for the entire app lifecycle**

Install SharedSetup to package Windows desktop applications. If you only need one app, its Windows installer already includes SharedSetup.

[Windows x64 · EXE](https://github.com/oktay-du/SharedSetup/releases/download/v5/SharedSetup-4.6.0-x64.exe)

[Website](https://oktay-du.github.io/SharedSetup/) · [Release v5](https://github.com/oktay-du/SharedSetup/releases/tag/v5) · [SHA-256](https://github.com/oktay-du/SharedSetup/releases/download/v5/SHA256SUMS.txt) · [Deutsch](https://oktay-du.github.io/SharedSetup/)

## Features · What SharedSetup handles

<details>
<summary>Package a Windows app in one EXE</summary>
<p>Point SharedSetup at a clean application folder and a JSON profile. The profile identifies the launcher, version, licenses and user files to keep. For suite apps the builder also checks that the desktop, CLI and MCP entry points are present before creating the installer.</p>
</details>

<details>
<summary>Bring settings across from an older installation</summary>
<p>Select an old folder to preview which settings can be copied. Custom settings already at the destination take precedence. For example, AI Suite can import compatible profiles from C:\AI while its models, scripts and Python environments stay in place. Review absolute paths after the move.</p>
</details>

<details>
<summary>Check which runtime Windows will use</summary>
<p>See which executable Windows finds first when several versions of a tool are installed. Compare versions with the app’s requirements, then review any proposed WinGet changes. Optional tools stay unselected until you choose them.</p>
</details>

<details>
<summary>Review Python packages for one application</summary>
<p>Select the application’s own Python interpreter to compare its packages with the shared catalog. Existing host packages take precedence. Review and confirm optional additions or updates for that environment.</p>
</details>

<details>
<summary>Repair files or undo the last change</summary>
<p>Use the matching installer to repair missing program files. A newer installer updates the registered location. Rollback covers one recorded change, which might be a shortcut or PATH adjustment. Keep a separate backup of your personal files.</p>
</details>

<details>
<summary>Use the CLI and MCP from an AI client</summary>
<p>In PowerShell, open the installation folder. <code>.\SharedSetup.exe --package-dependencies</code> prints the embedded catalog. Configure <code>SharedSetup.exe</code> with the argument <code>--mcp</code> to connect an AI client over standard input and output. Ask for <code>apps_catalog</code> to see supported operations and <code>apps_state</code> to check versions and startup settings on the selected PC.</p>
<p>For installation and updates, the downloaded installer exposes a separate <code>--setup-mcp</code> interface. Applying its plan needs confirmation on the target PC.</p>
</details>

<details>
<summary>Manage six apps together on paired Windows PCs</summary>
<p>SharedApps gives one AI client access to AI Suite, Mining Fleet Suite, MultiTunnelDL, DNA Workbench Suite, LLM Autotune Bot and Phi Silica RTX. NVUNLOCKwVENTOY and the installer have separate MCP interfaces.</p>
<p>Select <strong>SharedSetup Network</strong> in a supported app’s installer on each Windows PC. With local permission, set up <a href="Connect-PC.ps1">pairing</a> over an authorized SSH connection. The current Windows bridge uses the roles <code>MSI</code> and <code>ASUS</code>. Open SharedSetup Network from Start, choose the PC and app, then check files, open the app or manage its sign-in shortcut.</p>
<p>For the combined MCP interface, use <code>.\Apps.cmd --mcp</code> from <code>%LOCALAPPDATA%\SharedSetup\Network</code> with Python 3.11 or later. Run <code>.\Apps.cmd tools</code> to list tools. Choose a PC explicitly for remote actions. <code>apps_find</code>, <code>apps_schema</code> and <code>apps_call</code> work with local app tools only. Each app keeps its own permissions.</p>
</details>

[![SharedSetup · Windows](docs/images/setup-view-1.png)](https://oktay-du.github.io/SharedSetup/#tour)

## Windows

Run the EXE and review the destination and licenses in SharedSetup. The installer includes the desktop, CLI and MCP server. To update, back up your settings, close the app and run the new EXE.

Start with `profile.example.json` and the [build guide](docs/BUILD-PATH.md). Pairing with other computers is a separate step.

Run these separately in PowerShell from the installation folder. The second command starts the app’s stdio MCP server.

```powershell
& ".\SharedSetup.exe" --package-dependencies
& ".\SharedSetup.exe" --mcp
```

<details>
<summary>Install or update from the CLI or an MCP client</summary>

From the download folder, review the plan for an empty destination.

```powershell
$setup = ".\SharedSetup-4.6.0-x64.exe"
$ziel = "$env:LOCALAPPDATA\Programs\SharedSetup"
$env:SHAREDSETUP_REPORT = "$env:TEMP\setup-plan.txt"
Start-Process $setup -Wait -ArgumentList "--plan install `"$ziel`" --no-network"
Get-Content $env:SHAREDSETUP_REPORT
```

Run the next command only after reviewing the plan and accepting the licenses shown in the wizard.

```powershell
Start-Process $setup -Wait -PassThru -ArgumentList "--apply install `"$ziel`" --confirm --accept --no-network"
```

To update, use the registered directory and replace `install` with `update` in both commands. For MCP, launch the downloaded installer with `--setup-mcp`. `setup_plan` identifies the operation. `setup_install` / `setup_update` apply it after local review and confirmation.

</details>

[Packaging and upgrades](docs/UPGRADE.md) · [Dependencies](docs/DEPENDENCIES.md) · [Python](docs/PYTHON.md) · [SDK reference](docs/SDK.md)

The SDK archive is an input for automated build tools. Install SharedSetup with the EXE.

<details>
<summary>Source and packaging</summary>

Every Windows release must be an installable SharedSetup EXE. Validate the desktop, CLI, MCP and runtime files against the pinned [SharedSetup catalog](https://github.com/oktay-du/SharedSetup/tree/fa5fb37b516e22ccc8295265cbfc7be0e0c46109/catalog).

</details>

[License](LICENSE) · [Issues](https://github.com/oktay-du/SharedSetup/issues) · [Security](https://github.com/oktay-du/SharedSetup/security/policy)
