"""Rebuild only the installer around an already approved Windows program tree."""

from __future__ import annotations

import hashlib
import json
import os
import re
import shutil
import stat
import subprocess
import tempfile
import time
import zipfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
UPSTREAM = "oktay-du/SharedSetup"
ASSET = "SharedSetup-win-x64.zip"
PRODUCTS = {
    "NVUNLOCKwVENTOY": "nvunlockwventoy",
    "AI-Suite": "suite",
    "MultiTunnelDL": "multitunneldl",
    "Mining-Fleet-Suite": "mining-fleet",
    "DNA-Workbench-Suite": "dna",
    "llm-autotune-bot": "llm",
    "phi-silica-rtx-app": "phi",
}
BUF = 1024 * 1024
MAX_BYTES = 8 * 1024**3


def require(condition, reason):
    if not condition:
        raise ValueError(reason)


def sha(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def read(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def write(path, data):
    path.write_text(json.dumps(data, ensure_ascii=False, indent=2) + "\n", encoding="utf-8", newline="\n")


def digest_range(stream, length):
    result = hashlib.sha256()
    while length:
        chunk = stream.read(min(length, BUF))
        require(chunk, "Truncated package")
        result.update(chunk)
        length -= len(chunk)
    return result.hexdigest()


def footer(path):
    # Never run the input program. Only read an authenticated package.
    with path.open("rb") as stream:
        size = os.fstat(stream.fileno()).st_size
        require(55 < size <= MAX_BYTES, "Invalid installer size")
        stream.seek(max(0, size - 80))
        match = re.search(rb"SharedSetup-v([1-9][0-9]{0,8})!\Z", stream.read())
        require(match, "A SharedSetup installer is required")
        end = size - len(match[0]) - 40
        stream.seek(end)
        target = stream.read(32).hex()
        offset = int.from_bytes(stream.read(8), "little")
        require(0 < offset < end, "Invalid engine boundary")
        stream.seek(0)
        engine = digest_range(stream, offset)
        # Since v4 the trailer includes the engine's original PE checksum before the SHA-256.
        payload_end = end - (4 if int(match[1]) >= 4 else 0)
        require(offset < payload_end, "Invalid trailer")
        require(digest_range(stream, payload_end - offset) == target, "Invalid payload checksum")
        if payload_end != end:
            original = stream.read(4)
            stream.seek(60)
            pe = int.from_bytes(stream.read(4), "little")
            require(pe >= 64 and pe + 92 <= offset, "Invalid PE header")
            stream.seek(pe)
            require(stream.read(4) == b"PE\0\0", "Invalid PE signature")
            stream.seek(pe + 88)
            require(stream.read(4) == original, "PE checksum mismatch")
        return int(match[1]), engine


def safe_member(info):
    parts = info.filename.split("/")
    require(not info.is_dir() and info.filename == info.orig_filename, "Invalid file entry")
    require(stat.S_IFMT(info.external_attr >> 16) in (0, stat.S_IFREG), "Link or special file")
    for item in parts:
        require(item and item == item.strip() and not item.endswith("."), "Invalid path")
        require(not re.search(r'[\\:\x00-\x1f*?"<>|]', item), "Invalid path character")
        require(
            not re.match(
                r"^(con|prn|aux|nul|conin\$|conout\$|com[0-9¹²³]|lpt[0-9¹²³])(\s*\.|$)", item, re.IGNORECASE
            ),
            "Reserved device",
        )
    return parts


def unpack(seed, expected, product, dest):
    require(seed.stat().st_size <= MAX_BYTES, "Input too large")
    require(sha(seed) == expected, "Input installer digest mismatch")
    version, engine = footer(seed)
    with zipfile.ZipFile(seed) as archive:
        entries = archive.infolist()
        require(1 < len(entries) <= 100000, "Invalid file count")
        total = sum(i.file_size for i in entries)
        require(total <= MAX_BYTES and total + 512 * BUF < shutil.disk_usage(dest).free, "Size limit")
        names = {i.filename.casefold() for i in entries}
        require(len(names) == len(entries), "Duplicate paths")
        require(archive.getinfo(".sharedsetup").file_size <= 64 * BUF, "Oversize manifest")
        meta = json.loads(archive.read(".sharedsetup"))
        require(meta["Engine"].lower() == engine, "Engine digest mismatch")
        app, files = meta["App"], meta["Files"]
        require(app["Id"] == product and re.fullmatch(r"\d+\.\d+\.\d+", app["Version"]), "Wrong product")
        require(
            set(archive.namelist()) == set(files) | {".sharedsetup"} and ".sharedsetup" not in files,
            "File list mismatch",
        )
        require(app["Entry"] in files and set(app["Licenses"]) <= set(files), "Incomplete payload")
        root = dest.resolve()
        for info in entries:
            if info.filename == ".sharedsetup":
                continue
            target = dest.joinpath(*safe_member(info))
            require(target.resolve().is_relative_to(root), "File escaped staging")
            target.parent.mkdir(parents=True, exist_ok=True)
            with archive.open(info) as src, target.open("xb") as out:
                digest = hashlib.sha256()
                while chunk := src.read(BUF):
                    digest.update(chunk)
                    out.write(chunk)
            require(digest.hexdigest() == files[info.filename].lower(), "Program file mismatch")
    return version, meta


def publish_candidate(result, out):
    """Wait briefly for Windows file handles after the verification run."""
    delays = iter((0.2, 0.4, 0.8, 1.6, 3.2))
    while True:
        require(not os.path.lexists(out), "Use a fresh output directory")
        try:
            result.rename(out)
            return
        except PermissionError as error:
            delay = next(delays, None)
            if getattr(error, "winerror", None) not in (5, 32, 33) or delay is None:
                raise
            time.sleep(delay)


def validate_product(repo, app, files):
    # This file is part of the pinned oktay-du/SharedSetup action checkout.
    spec = read(ROOT / "catalog/apps.json")[app["Id"]]
    targets = read(ROOT / "catalog/windows.json")["Versions"]
    require(spec["Repository"] == repo and spec["Entry"] == app["Entry"], "Wrong SharedSetup product")
    if "InstallFolder" in spec:
        require(app.get("Folder") == spec["InstallFolder"], "Unexpected program folder")
    require(set(spec["OptionalTargets"]) <= targets.keys(), "Unknown dependency ID")
    require({spec["Cli"], spec["Entry"], *spec["RequiredFiles"]} <= files.keys(), "Missing desktop, CLI, MCP or runtime")
    return {key: targets[key] for key in spec["OptionalTargets"]}


def pack(seed, seed_hash, repo, release, archive, out, *, expected_version=None):
    """Use a fresh output directory. Never replace the input or an approved download."""
    tag, release_hash = release
    require(re.fullmatch(r"v[1-9]\d{0,8}", tag) and int(tag[1:]) >= 3, "Unsupported target")
    require(sha(archive) == release_hash, "Release digest mismatch")
    with zipfile.ZipFile(archive) as z:
        matches = [i for i in z.infolist() if i.filename.lower() == "sharedsetup.exe"]
        require(len(matches) == 1 and matches[0].file_size <= 300 * BUF, "Invalid engine")
        with z.open("SharedSetup.exe") as stream:
            engine = hashlib.file_digest(stream, "sha256").hexdigest()
        notices = []
        for pattern in (
            "LICENSE",
            "DESKTOP-RUNTIME-LICENSE.txt",
            "DOTNET-LICENSE.txt",
            "DOTNET-THIRD-PARTY-NOTICES.txt",
        ):
            require(
                z.namelist().count(pattern) == 1 and z.getinfo(pattern).file_size < 8 * BUF,
                "Runtime notice missing",
            )
            notices.append(pattern.encode("ascii") + b"\n" + z.read(pattern))
    product = PRODUCTS[repo]
    require(not out.exists(), "Use a fresh output directory")
    out.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(prefix="ss-", dir=out.parent) as tmp:
        work = Path(tmp)
        payload = work / "files"
        payload.mkdir()
        previous, meta = unpack(seed, seed_hash, product, payload)
        app = meta["App"]
        if expected_version:
            base, _, revision = expected_version.partition("-build.")
            require(app["Version"] == base, "App tag mismatch")
            require(not revision or str(app.get("BuildRevision")) == revision, "Build revision mismatch")
        validate_product(repo, app, meta["Files"])
        require(int(tag[1:]) >= previous, "Setup downgrade")
        if int(tag[1:]) == previous:
            require(engine == meta["Engine"].lower(), "Changed engine under existing tag")
            return None
        write(work / "profile.json", app)
        result = work / "candidate"
        result.mkdir()
        exe = result / f"{repo.lower()}-{app['Version']}-x64.exe"
        args = [
            "pwsh",
            "-NoProfile",
            "-NonInteractive",
            "-File",
            str(ROOT / "Pack.ps1"),
            "-AppProfile",
            str(work / "profile.json"),
            "-Payload",
            str(payload),
            "-Output",
            str(exe),
            "-SourceSha256",
            seed_hash,
            "-SetupTag",
            tag,
            "-ReleaseSha256",
            release_hash,
            "-EngineSha256",
            engine,
            "-Cache",
            str(work / "cache"),
        ]
        if meta.get("Baselines"):
            baseline = work / "baselines.json"
            write(baseline, meta["Baselines"])
            args += ["-Baseline", str(baseline), "-BaselineSha256", sha(baseline)]
        # Resolve.ps1 accepts a local archive for the current pinned v5 engine only.
        if tag == "v5":
            args += ["-LocalArchive", str(archive)]
        else:
            # The pinned resolver also revalidates the release tag remotely for future versions.
            cached = work / "cache" / f"{tag}-{release_hash}" / ASSET
            cached.parent.mkdir(parents=True)
            shutil.copyfile(archive, cached)
        subprocess.run(args, check=True, timeout=1800)
        lock_file = Path(str(exe) + ".lock.json")
        lock = read(lock_file)
        require(
            lock["appId"] == product
            and lock["appVersion"] == app["Version"]
            and lock["setupVersion"] == tag
            and lock["setupDigest"].lower() == engine
            and lock["releaseDigest"].lower() == release_hash
            and lock["installerDigest"].lower() == sha(exe)
            and lock["appSourceDigest"].lower() == seed_hash,
            "Build lock mismatch",
        )
        # Only the new verified engine is launched. The application is never installed or started.
        for args in (
            ["--info", str(work / "inspect.json")],
            ["--plan", "install", str(work / "empty")],
            ["--ui-check"],
        ):
            subprocess.run(
                [str(exe), *args],
                cwd=work,
                timeout=300,
                check=True,
                env={**os.environ, "SHAREDSETUP_REPORT": str(work / "plan.txt")},
            )
        current = read(work / "inspect.json")
        require(current["Files"] == meta["Files"], "Payload changed")
        require(all(current["App"].get(k) == v for k, v in app.items()), "Profile changed")
        require(current["App"].get("BuildRevision", 0) == app.get("BuildRevision", 0), "Revision changed")
        for records in (current.get("Baselines") or [], meta.get("Baselines") or []):
            for row in records:
                row.setdefault("BuildRevision", 0)
        require((current.get("Baselines") or []) == (meta.get("Baselines") or []), "Migration data changed")
        lock["appSourceDigestKind"] = "approved-installer-sha256"
        write(lock_file, lock)
        license_file = result / "SharedSetup-LICENSES.txt"
        license_file.write_bytes(b"\n\n".join(notices))
        (result / "SHA256SUMS.txt").write_text(
            "".join(f"{sha(p)}  {p.name}\n" for p in (exe, lock_file, license_file)),
            encoding="ascii",
            newline="\n",
        )
        publish_candidate(result, out)
        return lock
