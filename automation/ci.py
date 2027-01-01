"""Read-only GitHub Actions client. This job does not create releases or change tags."""

from __future__ import annotations

import json
import os
import re
import shutil
import subprocess
import sys
import tempfile
import zipfile
from pathlib import Path

from engine import V3
from refresh import ASSET, MAX_BYTES, PRODUCTS, UPSTREAM, pack, require, sha, write

MARKER = re.compile(r"checked-(v[1-9]\d{0,8})-([a-f0-9]{64})-([a-f0-9]{64})")
# Public releases built before the transition contain a legacy bootstrapper.
# Never put an installer inside an installer. A new approved app build replaces these.
LEGACY = {
    "3431874d166849e56514ee0095897f2197c367357b20f56f1a421286a3fd50fb",
    "f4cb67bc9a13a1dc6aa6765f24c0e708ffac57032d0c33d4d94d32926da3d9d1",
    "06f89ed97cbc8079c36be92fc525cb493b7c28eb8b04bcd9d393de6d3ec74f0f",
}
TRUSTED_EVENTS = {"schedule", "release", "push", "workflow_dispatch"}


def api(route):
    response = subprocess.run(["gh", "api", route], capture_output=True, timeout=90, check=False)
    if response.returncode:
        # Only the empty release list is a valid first-release state.
        raise RuntimeError(f"GitHub API request failed for {route}")
    return json.loads(response.stdout)


def get_release(repo):
    base = f"repos/{repo}/releases"
    if repo != UPSTREAM and not any(not (r["draft"] or r["prerelease"]) for r in api(base + "?per_page=100")):
        return None
    data = api(base + "/latest")
    require(not data["draft"] and not data["prerelease"], "Stable release required")
    return data


def asset_for(release, app=None):
    tag = release["tag_name"]
    if app is None:
        require(re.fullmatch(r"v[1-9]\d{0,8}", tag), "Unexpected SharedSetup tag")
        names = {ASSET.lower()}
    else:
        require(re.fullmatch(r"v?\d+\.\d+\.\d+(?:-build\.[1-9]\d{0,6})?", tag), "Expected an application version tag")
        version = tag.removeprefix("v").split("-build.")[0]
        stems = {app.lower()}
        if app == "Mining-Fleet-Suite":
            stems.add("miningfleet")
        names = {f"{stem}-{version}-x64.exe" for stem in stems}
        if app == "AI-Suite":
            names.update(
                a["name"].lower()
                for a in release["assets"]
                if re.fullmatch(
                    rf"AI-Suite-v{re.escape(version)}-SharedSetup-v[1-9]\d*-win-x64\.exe",
                    a["name"],
                    re.IGNORECASE,
                )
            )
    matches = [a for a in release["assets"] if a["name"].lower() in names]
    require(len(matches) == 1, "Exactly one matching Windows x64 release asset required")
    asset = matches[0]
    require(
        asset["state"] == "uploaded" and 0 < asset["size"] <= (MAX_BYTES if app else 512 * 1024**2),
        "Asset is incomplete or over the size limit",
    )
    require(re.fullmatch(r"sha256:[a-f0-9]{64}", asset["digest"] or ""), "GitHub digest required")
    if app is None:
        require(asset["name"] == ASSET, "Unexpected archive name")
        require(tag != "v3" or asset["digest"][7:] == V3, "Changed v3 release")
    return asset["name"], asset["digest"][7:]


def download(repo, tag, asset, folder):
    name, expected = asset
    subprocess.run(
        ["gh", "release", "download", tag, "--repo", repo, "--pattern", name, "--dir", str(folder)],
        check=True,
        timeout=1200,
    )
    target = folder / name
    require(sha(target) == expected, "GitHub asset digest mismatch")
    return target


def latest_success(repo):
    base = f"repos/{repo}/actions"
    for artifact in api(base + "/artifacts?per_page=100")["artifacts"]:
        match = MARKER.fullmatch(artifact["name"])
        if not match or artifact["expired"]:
            continue
        origin = artifact.get("workflow_run") or {}
        if origin.get("head_branch") != "main" or origin.get("head_repository_id") != origin.get(
            "repository_id"
        ):
            continue
        run = api(base + f"/runs/{int(origin['id'])}")
        if (
            run["path"] == ".github/workflows/sharedsetup.yml"
            and run["event"] in TRUSTED_EVENTS
            and run["head_branch"] == "main"
            and run["conclusion"] == "success"
            and run["head_repository"]["full_name"] == repo
        ):
            return match.groups()
    return None


def should_build(prior, target, manual=False):
    tag, release_hash, seed_hash = target
    if not prior:
        return True
    require(int(tag[1:]) >= int(prior[0][1:]), "Stable release regressed")
    require(tag != prior[0] or release_hash == prior[1], "Release changed under existing tag")
    return manual or seed_hash != prior[2] or tag != prior[0]


def output(key, value):
    with open(os.environ["GITHUB_OUTPUT"], "a", encoding="utf-8") as file:
        print(f"{key}={value}", file=file)


def main():
    owner, app = os.environ["GITHUB_REPOSITORY"].split("/")
    require(owner == "oktay-du" and app in PRODUCTS, "Unknown consumer repository")
    repo = f"{owner}/{app}"
    setup = get_release(UPSTREAM)
    engine = asset_for(setup)
    current = get_release(repo)
    if current is None:
        print("::warning::Waiting for the first approved app release. No installer was built.")
        return
    seed = asset_for(current, app)
    if seed[1] in LEGACY:
        print("::warning::Legacy installer. Waiting for the first approved SharedSetup package.")
        return
    target = (setup["tag_name"], engine[1], seed[1])
    forced = os.environ.get("FORCE_REBUILD") == "true"
    if not should_build(latest_success(repo), target, forced):
        print("This engine and application already passed. Nothing to rebuild.")
        return
    work = Path(os.environ["RUNNER_TEMP"]) / "verified-setup"
    work.mkdir()
    with tempfile.TemporaryDirectory(dir=work) as tmp:
        folder = Path(tmp)
        previous = download(repo, current["tag_name"], seed, folder)
        archive = download(UPSTREAM, setup["tag_name"], engine, folder)
        # No credentials are needed in the packaging process.
        os.environ.pop("GH_TOKEN", None)
        lock = pack(
            previous,
            seed[1],
            app,
            target[:2],
            archive,
            work / "candidate",
            expected_version=current["tag_name"].removeprefix("v"),
        )
    if lock is None:
        print("The approved application already uses this engine.")
    else:
        print(f"Verified installer for {app} {lock['appVersion']} with {lock['setupVersion']}.")
        output("built", "yes")
    write(
        work / "receipt.json",
        {
            "repository": repo,
            "app": current["tag_name"],
            "setup": target[0],
            "releaseSha256": engine[1],
            "inputSha256": seed[1],
            "outputSha256": lock["installerDigest"] if lock else seed[1],
            "repacked": bool(lock),
        },
    )
    output("receipt", "checked-" + "-".join(target))


def store_candidate():
    work = Path(os.environ["RUNNER_TEMP"]) / "verified-setup"
    key = os.environ.pop("ARCHIVE_PASSPHRASE", "")
    if not key:
        if os.environ.get("REPO_PRIVATE", "").lower() == "true":
            output("kind", "private")
        else:
            print("::warning::Public repository. Only the checksum receipt will be retained.")
        return
    require(len(key) >= 24 and not any(x in key for x in "\r\n\0"), "Invalid archive passphrase")
    gpg = shutil.which("gpg") or str(Path(os.environ["ProgramFiles"]) / "Git/usr/bin/gpg.exe")
    with tempfile.TemporaryDirectory(dir=work) as directory:
        zipped = Path(directory) / "candidate.zip"
        with zipfile.ZipFile(zipped, "x") as archive:
            for path in (work / "candidate").iterdir():
                archive.write(path, path.name)
        subprocess.run(
            [
                gpg,
                "--homedir",
                ".",
                "--no-symkey-cache",
                "--batch",
                "--no-options",
                "--pinentry-mode",
                "loopback",
                "--passphrase-fd",
                "0",
                "--symmetric",
                "--cipher-algo",
                "AES256",
                "--compress-algo",
                "none",
                "--output",
                "../candidate.zip.gpg",
                zipped.name,
            ],
            cwd=directory,
            input=(key + "\n").encode(),
            timeout=600,
            check=True,
        )
    output("kind", "encrypted")


if __name__ == "__main__":
    store_candidate() if sys.argv[1:] == ["store"] else main()
