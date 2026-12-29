"""SharedSetup build-time resolver. Importing this file performs no I/O."""

import hashlib
import json
import re
import urllib.request
import zipfile
from pathlib import Path

REPOSITORY = "oktay-du/SharedSetup"
ASSET = "SharedSetup-win-x64.zip"
V3 = "ba60acbece527ebb533ee98abb09b4ce99ee8a84a0bec7427cb6bb23675fc259"


def require(condition, reason):
    if not condition:
        raise ValueError(reason)


def latest():
    url = f"https://api.github.com/repos/{REPOSITORY}/releases/latest"
    with urllib.request.urlopen(url, timeout=30) as response:
        raw = response.read(2_000_001)
    require(len(raw) <= 2_000_000, "Release metadata too large")
    release = json.loads(raw)
    tag = release["tag_name"]
    require(not release["draft"] and not release["prerelease"], "Stable release required")
    require(re.fullmatch(r"v[1-9][0-9]{0,8}", tag) and int(tag[1:]) >= 3, "Unsupported engine")
    assets = [entry for entry in release["assets"] if entry["name"] == ASSET]
    require(len(assets) == 1 and assets[0]["state"] == "uploaded", "Missing or ambiguous archive")
    digest = assets[0]["digest"] or ""
    require(re.fullmatch(r"sha256:[a-f0-9]{64}", digest), "Missing release digest")
    require(tag != "v3" or digest[7:] == V3, "Unexpected v3 digest")
    return tag, digest[7:]


def resolve(folder, archive=None, previous=None):
    """Reuse a local ZIP only if its digest matches the current stable release."""
    tag, trusted = latest()
    if previous:
        prior = previous["setupVersion"]
        require(
            re.fullmatch(r"v[1-9][0-9]{0,8}", prior) and int(prior[1:]) <= int(tag[1:]), "Setup downgrade"
        )
        require(tag != prior or trusted == previous["releaseDigest"].lower(), "Release drift")
    if archive:
        path = Path(archive).resolve(strict=True)
    else:
        path = Path(folder) / ASSET
        url = f"https://github.com/{REPOSITORY}/releases/download/{tag}/{ASSET}"
        with urllib.request.urlopen(url, timeout=120) as src, path.open("xb") as dst:
            while data := src.read(1024 * 1024):
                require(dst.tell() + len(data) <= 512 * 1024**2, "Archive size limit")
                dst.write(data)
    with path.open("rb") as stream:
        require(hashlib.file_digest(stream, "sha256").hexdigest() == trusted, "Wrong release bytes")
    with zipfile.ZipFile(path) as z:
        entries = [item for item in z.infolist() if item.filename.lower() == "sharedsetup.exe"]
        require(len(entries) == 1 and entries[0].file_size <= 300 * 1024**2, "Invalid engine")
        with z.open("SharedSetup.exe") as binary:
            digest = hashlib.file_digest(binary, "sha256").hexdigest()
    if previous and tag == previous["setupVersion"]:
        require(digest == previous["setupDigest"].lower(), "Engine drift")
    return tag, trusted, digest, path
