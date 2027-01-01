# Python environments and recovery on Windows

Catalog revision 1 · lab snapshot 2026-12-30 · Windows x64

This page describes the source build. Existing releases do not acquire a new dialog until rebuilt. **Check Pythons** is independent of machine approval. It never grants trust to an interpreter, changes system PATH or starts a model.

## Start with the application

1. Open the dependency page or the SharedSetup overview and choose **Check Pythons**. The standalone command is `SharedSetup.exe --python-packages`. Run as a standard user.
2. Select the host. For a missing standard Python, ComfyUI Desktop or Unsloth Studio, **Install host** offers the matching WinGet package. Confirm that the app is absent before installing. The host decides where its runtime lives. Other profiles require their existing vendor installation.
3. Open the host once to let it finish setup. Close it before applying changes. Choose **Detect again**. For a custom location or multiple matches select the application's own trusted `python.exe`. Do not point two app profiles at one environment. The helper validates the interpreter type and representative package markers. These checks do not authenticate an executable.
4. Choose **Compare with GitHub**. SharedSetup requests only the public [catalog](../automation/python-catalog.json) from this repository. Local package names, paths and logs are not sent to GitHub. The check runs the selected interpreter, including its normal startup hooks. An unavailable network falls back to the bundled catalog for display only.
5. Review the installed versions and target pins. **HOST** means an existing package takes precedence. Even a different version stays in place. **ADD** and **UPDATE** apply to optional SharedSetup extras only. A change to the selected profile, path or inspected versions requires a fresh check.
6. Confirm **Apply pins** to download hash-checked binary wheels from PyPI. The helper uses pip with dependency resolution disabled. When a host omits pip, an existing standard Python 3.14 pip can target that interpreter. It never installs pip into the host. A failed download, hash check or smoke test leaves the previous selection in place.
7. Restart the host. Test the actual feature that uses the package. A successful package probe alone cannot establish that the application uses the extension. Hosts that disable site processing may ignore the selection.

## Reviewed extras

| Profile | Eligible Python | Optional packages |
|---|---|---|
| Windows Python | 3.14 | orjson, msgspec, rapidfuzz, zstandard, isal |
| ComfyUI Desktop | 3.13, 3.14 | orjson, msgspec, zstandard, isal |
| Cross-device training | Both backends completed eight runs of 32 steps each per GPU on two GPU generations. All runs used the same initial weights and 13 matching package versions, including Torch 2.17.0.dev20261228+cu135, Transformers 5.27.1, PyArrow 24.0.0 and regex 2026.12.23. | Keep these pins scoped to the tested profile. Check the installed version and the runtime backend separately. |
| ComfyUI | SD 1.5 ran in FP16 and BF16 with Torch 2.10.0+cu130, 2.14.1+cu132, 2.16.0+cu132 and 2.17.0.dev20261228+cu135. The first used Python 3.13.12 and the others used 3.14.11. | Check the UNet precision, run an image twice with a fixed seed and compare the results. Test Torchvision on the GPU before reusing a different package directory. |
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

### How to validate a mixed Windows installation

Record the executable, Python version, JIT status, distribution versions, imported module paths and the device selected by each workload. Run `python -m pip check` through the same launcher. Test again after the application has imported its own libraries. A launcher can change search paths, and an application can substitute a compatibility module during import.

The following results come from Windows x64 test runs. These are compatibility observations. **Check Pythons** installs only the extras in the reviewed catalog. It does not install these model packages, edit application code or select a GPU backend.

| Workload | What passed | What to keep separate or retry |
| --- | --- | --- |
| Unsloth training | CPython 3.14.11 with JIT, Unsloth 2026.12.17, Zoo 2026.12.15, TRL 1.20.0 and datasets 5.2.0 on the cu135 nightly. Adapter save, reload and generation passed on two GPU generations. | The nightly is outside the declared Torch ranges. Retain the cu132 control profile. Test one configuration on a small model before allocating a large one. |
| Windows quantization | The installed bitsandbytes 0.51.0 distribution can appear as 0.49.2 after Unsloth activates its compatibility implementation. Check the imported module and run a quantized update. | Record the active backend separately. A version recorded before importing Unsloth does not prove which native library ran. |
| Cross-device training | Both backends completed eight runs of 32 steps each per GPU on two GPU generations. All runs used the same initial weights and 13 matching package versions, including Torch 2.17.0.dev20261228+cu135, Transformers 5.27.1, PyArrow 24.0.0 and regex 2026.12.23. | Keep these pins scoped to the tested profile. Check the installed version and the runtime backend separately. |
| ComfyUI | SD 1.5 ran in FP16 and BF16 with Torch 2.10.0+cu130, 2.14.1+cu132, 2.16.0+cu132 and 2.17.0.dev20261228+cu135. The first used Python 3.13.12 and the others used 3.14.11. | Check the UNet precision, run an image twice with a fixed seed and compare the results. Test Torchvision on the GPU before reusing a different package directory. |
| Unsloth Studio | With Python 3.13.18 and Transformers 5.5.4, kernels 0.12.3 and 0.14.1 each passed eight training and reload cases. With kernels 0.19.3, Transformers 5.18.0 and 5.27.1 each passed eight cases. | The original 5.5.4 and 0.19.3 pairing failed because a revision was missing. Keep the vendor environment intact. Check tomlkit, click and protobuf in the alternate profile. |
| Retrieval | Of 23 kernels builds tested with ColPali on CUDA, six passed on Transformers 5.5.4, up to 0.14.1. All 17 that failed passed on 5.18.0. All 23 passed on 5.27.1 and 5.28.0.dev0. | Each case compared model scores with a reference. Test training and any downloaded GPU kernels separately. |
| Runtime compilation | When the CUDA compiler library was outside the Torch library folder, resolving it inside the matching NVIDIA runtime package restored fused NF4 tests. | Verify the actual results against unfused operations. Keep the ordinary path for shapes the GPU cannot run. Never add arbitrary DLL folders to system PATH. |
| Speech | The original Windows voice suite passed 309 of 310 checks. A separate Pipecat 1.14 adapter with a private stdin control channel passed all 310 on two systems. | Request a graceful stop through the control channel. Verify exit code, released port and repeat requests. A forced Windows termination still bypasses cleanup. |
| Speech synthesis | VoxCPM2 produced 48 kHz audio on two GPUs. Local transcription recovered the test sentence. With CPython 3.14.11, dill 0.3.8 failed to serialize a training dataset. The same data loaded with datasets 5.2.0, dill 0.4.1 and multiprocess 0.70.19. | VoxCPM 2.0.3 declares datasets below 4. Keep this experiment scoped to the process. Use actual token IDs when checking the dataset. This check covers ingestion only. |
| Video and images | WAN 2.1 rendered 17 frames at 320 by 192 on two GPUs with the same precomputed text conditioning. Both videos decoded with measurable motion. Musubi passed 60 module checks and an adapter exercise in each of two profiles. InvokeAI reassembled nine overlapping tiles. | Test the text encoder separately when using cached conditioning. A WAN render does not validate Musubi export. For meshes, compare coordinates, winding and closed edges against a reference. |
| Model handoff | Two GPU processes used separate weight states of a small model through LayerSplice. All 16 output steps matched a single-process reference. | Repeat the reference comparison after changing model shapes or runtime versions. |

For a reproducible training check, record the base weight digest, seed, rank, input length, precision, optimizer and number of steps. Verify finite loss, changed trainable tensors and a readable adapter. Reload it in a fresh model and compare logits on fixed inputs. The small-model checks used relative L2 error below 2% and top-1 agreement of at least 90%. These thresholds describe the test fixture only. Measure task quality separately.

## Maintaining the list

Update the catalog and this page in one reviewed change. Increment the revision, update the date and collect the SHA-256 for each supported Windows x64 CPython wheel from its publisher. Exercise clean installs, host-owned conflicts and offline undo in disposable test directories. Record failed versions and working alternatives without local paths or logs. Run `python -B -m unittest discover -s automation/tests` and the Windows build checks. The repository checks the displayed profile assignments, pins and revision against the catalog. No private inventory is published automatically.
