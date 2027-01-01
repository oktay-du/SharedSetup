# SharedSetup

[![Latest release](https://img.shields.io/github/v/release/oktay-du/SharedSetup)](https://github.com/oktay-du/SharedSetup/releases/latest) [![Downloads](https://img.shields.io/github/downloads/oktay-du/SharedSetup/total)](https://github.com/oktay-du/SharedSetup/releases) [![Windows](https://github.com/oktay-du/SharedSetup/actions/workflows/windows.yml/badge.svg?branch=main)](https://github.com/oktay-du/SharedSetup/actions/workflows/windows.yml) [![CodeQL](https://github.com/oktay-du/SharedSetup/actions/workflows/codeql.yml/badge.svg?branch=main)](https://github.com/oktay-du/SharedSetup/actions/workflows/codeql.yml)

**Build one Windows installer for the entire app lifecycle**

Install SharedSetup to package Windows desktop applications. If you only need one app, its Windows installer already includes SharedSetup.

[Windows x64 · EXE](https://github.com/oktay-du/SharedSetup/releases/download/v5/SharedSetup-4.6.0-x64.exe)

[Website](https://oktay-du.github.io/SharedSetup/) · [Release v5](https://github.com/oktay-du/SharedSetup/releases/tag/v5) · [SHA-256](https://github.com/oktay-du/SharedSetup/releases/download/v5/SHA256SUMS.txt) · [Deutsch](https://oktay-du.github.io/SharedSetup/)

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
