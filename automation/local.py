"""Use a private approved installer as input before there is a public release."""

import argparse
import tempfile
from pathlib import Path

from ci import asset_for, download, get_release, should_build
from refresh import ASSET, PRODUCTS, UPSTREAM, pack, read, require, sha


def run(repo, source, digest, output, local_archive=None):
    release = get_release(UPSTREAM)
    name, expected = asset_for(release)
    tag = release["tag_name"]
    require(name == ASSET and sha(source) == digest, "Verify both input digests before use")
    parent = output / repo
    target = (tag, expected, digest)
    previous = []
    for path in parent.glob("v*-*/*.exe.lock.json"):
        lock = read(path)
        require(lock["appId"] == PRODUCTS[repo], "Inconsistent local history")
        previous.append((int(lock["setupVersion"][1:]), path, lock))
    if previous:
        _, path, lock = max(previous, key=lambda row: (row[0], row[2]["appSourceDigest"] == digest))
        last = (lock["setupVersion"], lock["releaseDigest"], lock["appSourceDigest"])
        if not should_build(last, target):
            installer = Path(str(path).removesuffix(".lock.json"))
            require(sha(installer) == lock["installerDigest"].lower(), "Modified candidate")
            print("Already verified:", installer)
            return
    dest = parent / f"{tag}-{digest[:16]}"
    with tempfile.TemporaryDirectory() as tmp:
        archive = local_archive or download(UPSTREAM, tag, (name, expected), Path(tmp))
        result = pack(source, digest, repo, target[:2], archive, dest)
    print("Verified: " + str(dest) if result else "Input is already current.")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("repo", choices=PRODUCTS)
    parser.add_argument("source", type=Path)
    parser.add_argument("sha256", type=str.lower, help="Digest from the trusted input lock")
    parser.add_argument("output", type=Path)
    parser.add_argument("--archive", type=Path, help="Reuse a ZIP after checking the latest GitHub digest")
    args = parser.parse_args()
    run(args.repo, args.source.resolve(), args.sha256, args.output.resolve(), args.archive)
