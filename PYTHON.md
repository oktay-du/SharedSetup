# Python environments and recovery on Windows

Catalog revision 1 · lab snapshot 2026-12-30 · Windows x64

This page describes the source build. Existing releases do not acquire a new dialog until rebuilt. **Check Pythons** is independent of machine approval. It never grants trust to an interpreter, changes system PATH or starts a model.

## Start with the application

1. Open the dependency page or the SharedSetup overview and choose **Check Pythons**. The standalone command is `SharedSetup.exe --python-packages`. Run as a standard user.
2. Select the host. For a missing standard Python, ComfyUI Desktop or Unsloth Studio, **Install host** offers the matching WinGet package. Confirm that the app is absent before installing. The host decides where its runtime lives. Other profiles require their existing vendor installation.
3. Open the host once to let it finish setup. Close it before applying changes. Choose **Detect again**. For a custom location or multiple matches select the application's own trusted `python.exe`. Do not point two app profiles at one environment. The helper validates the interpreter type and representative package markers. These checks do not authenticate an executable.
4. Choose **Compare with GitHub**. SharedSetup requests only the public [catalog](automation/python-catalog.json) from this repository. Local package names, paths and logs are not sent to GitHub. The check runs the selected interpreter, including its normal startup hooks. An unavailable network falls back to the bundled catalog for display only.
5. Review the installed versions and target pins. **HOST** means an existing package takes precedence. Even a different version stays in place. **ADD** and **UPDATE** apply to optional SharedSetup extras only. A change to the selected profile, path or inspected versions requires a fresh check.
6. Confirm **Apply pins** to download hash-checked binary wheels from PyPI. The helper uses pip with dependency resolution disabled. When a host omits pip, an existing standard Python 3.14 pip can target that interpreter. It never installs pip into the host. A failed download, hash check or smoke test leaves the previous selection in place.
7. Restart the host. Test the actual feature that uses the package. A successful package probe alone cannot establish that the application uses the extension. Hosts that disable site processing may ignore the selection.

## Reviewed extras

| Profile | Eligible Python | Optional packages |
|---|---|---|
| Windows Python | 3.14 | orjson, msgspec, rapidfuzz, zstandard, isal |
| ComfyUI Desktop | 3.13, 3.14 | orjson, msgspec, zstandard, isal |
| Unsloth Studio | 3.13, 3.14 | orjson, msgspec, isal |
| Unsloth Training | 3.14 | orjson, msgspec, isal |
| Locally Uncensored Voice | 3.12 | orjson, msgspec, isal |
| Locally Uncensored Musubi | 3.12 | orjson, msgspec, isal |
| InvokeAI | 3.12 | orjson, msgspec, isal |

| Exact pin | Probe |
|---|---|
| `orjson==3.13.0` | JSON export |
| `msgspec==0.23.0` | Structured settings and typed messages |
| `rapidfuzz==4.0.1` | Fuzzy text matching |
| `zstandard==0.26.0` | Compressed archives |
| `isal==1.9.1` | Fast gzip transfers |

The Windows baseline is CPython 3.14.11. The other versions above apply only to an existing app environment. A profile enables one shared layer per target. This is a conservative allowlist of CPU helpers. It excludes Torch, CUDA, model weights, training stacks and vendor updates.

## Recovery

- **Offline undo** switches back to the preceding verified package directory, including the empty state after the first install. This also works without GitHub. Restart the app after switching. The procedure does not uninstall or reinstall the app.
- A path-only `SharedSetup-Packages.pth` in the user's site directory or the vendor venv selects a content-addressed folder in `SharedSetupPackages`. No Python startup code is added. A previous pointer and digest are checked before switching. Unknown pointers, modified contents or another profile block writes. Keep the active and preceding folders together. Unselected versions remain on disk until reviewed.
- If the vendor replaces the venv, initialize the app first and compare again. The old selection does not follow a deleted venv. If a pinned package belongs to the host, use that app's repair or support channel. Never delete its environment to apply an extra.
- The check runs on demand. A new catalog does not trigger a scheduled install. A machine administrator must separately approve any change to a previously approved runtime when the machine policy requires it.

## Compatibility notes

These are observations from selected local workloads. They are not vendor support guarantees or automatic installation rules.

| Application or workload | Observed combination | Evidence and decision |
|---|---|---|
| Shared training | CPython 3.14.11 with JIT, Torch 2.17 nightly cu135, Torchvision 0.30 nightly, Triton Windows 3.9, Unsloth 2026.12.17 | Small CUDA adapters updated in BF16 and 4-bit tests. The training workload exceeds the declared Torch ranges. Keep the alternate profile. |
| Trainer | Zoo 2026.12.15, TRL 1.20.0, datasets 5.2.0 | SFTTrainer completed three steps and saved an adapter. An earlier set with datasets 3.6.0 failed during serialization. Keep dataset pins scoped to the process. |
| Training fallback | CPython 3.14.11, Torch 2.14.1 cu132, Unsloth 2026.12.17, Zoo 2026.12.14 | Separate control run passed. No global Torch replacement. |
| Studio | CPython 3.13.18, Torch 2.13.0 cu130, Transformers 5.5.4, kernels 0.12.3 | Keep the app's interpreter. Small adapter training passed. |
| ComfyUI | CPython 3.13.12, Torch 2.10.0 cu130 | Desktop bootstrap and bridge remain separate. An alternate 3.14.11 cu135 SD 1.5 test produced a valid image. |
| Local voice and video | Voice 3.12.15 CPU, Musubi 3.12.13 cu121 | Voice transcription passed. Musubi interpreter and package checks do not establish end-to-end video training. |
| InvokeAI | CPython 3.12.13 cu128 | Verified optional wheels via external pip without modifying the original environment. |
| Aion | Vendor 3.11.9, alternate 3.14.11 WebGPU process | Alternate local generation passed. Keep the app-managed runtime until the launcher migrates. |
| Semgrep and Checkov | CPython 3.14.11 with private per-process dependency paths | Rule tests passed. Keep incompatible click, schema, packaging and networking libraries out of the global import path. |

An interpreter may serve multiple package sets. Count distinct base installations, active venvs and embedded runtimes separately. A uniform version number does not make private runtimes interchangeable.

## Maintaining the list

Update the catalog and this page in one reviewed change. Increment the revision, update the date and collect the SHA-256 for each supported Windows x64 CPython wheel from its publisher. Exercise clean installs, host-owned conflicts and offline undo in disposable test directories. Record failed versions and working alternatives without local paths or logs. Run `python -B -m unittest discover -s automation/tests` and the Windows build checks. The repository checks the displayed profile assignments, pins and revision against the catalog. No private inventory is published automatically.
