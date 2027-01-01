import hashlib
import io
import json
import os
import sys
import tempfile
import unittest
import zipfile
from pathlib import Path
from unittest.mock import patch

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import ci
import refresh as core

H = "a" * 64
A = "b" * 64
B = "c" * 64


def release(name, tag="v3", digest=ci.V3):
    return {
        "tag_name": tag,
        "prerelease": False,
        "draft": False,
        "assets": [{"name": name, "digest": "sha256:" + digest, "size": 1, "state": "uploaded"}],
    }


def seed(path, product="llm", tag=2, extra=None, bad_file=False):
    data = b"fixture"
    engine = b"inert fixture"
    files = {"app.exe": data, "LICENSE": b"test license"}
    files.update(extra or {})
    info = {
        "Engine": hashlib.sha256(engine).hexdigest(),
        "App": {"Id": product, "Entry": "app.exe", "Version": "1.2.3", "Licenses": ["LICENSE"]},
        "Files": {name: hashlib.sha256(raw).hexdigest() for name, raw in files.items()},
    }
    if bad_file:
        info["Files"]["app.exe"] = H
    buffer = io.BytesIO()
    with zipfile.ZipFile(buffer, "w") as archive:
        for name, value in files.items():
            archive.writestr(name, value)
        archive.writestr(".sharedsetup", json.dumps(info))
    payload = buffer.getvalue()
    path.write_bytes(
        engine
        + payload
        + hashlib.sha256(payload).digest()
        + len(engine).to_bytes(8, "little")
        + f"SharedSetup-v{tag}!".encode()
    )
    return core.sha(path)


class RefreshTests(unittest.TestCase):
    def test_candidate_lock_and_retry_limit(self):
        locked = PermissionError("locked")
        locked.winerror = 5
        with tempfile.TemporaryDirectory() as folder, patch.object(core.time, "sleep") as sleep:
            source = Path(folder) / "candidate"
            out = Path(folder) / "output"
            with patch.object(Path, "rename", side_effect=[locked, None]) as rename:
                core.publish_candidate(source, out)
                self.assertEqual(rename.call_count, 2)
            sleep.assert_called_once_with(0.2)
            with patch.object(Path, "rename", side_effect=locked) as rename:
                with self.assertRaises(PermissionError):
                    core.publish_candidate(source, out)
                self.assertEqual(rename.call_count, 6)
            with patch.object(Path, "rename", side_effect=locked) as rename:
                sleep.side_effect = lambda delay: out.mkdir()
                with self.assertRaisesRegex(ValueError, "fresh output"):
                    core.publish_candidate(source, out)
                rename.assert_called_once()

    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.work = Path(temp.name)
        self.source = self.work / "input.exe"

    def test_app_consumers(self):
        self.assertEqual(len(core.PRODUCTS), 7)
        for repo, product in core.PRODUCTS.items():
            dest = self.work / product
            dest.mkdir()
            digest = seed(self.source, product)
            version, meta = core.unpack(self.source, digest, product, dest)
            self.assertEqual((version, meta["App"]["Id"]), (2, product))
            name = repo.lower() + "-1.2.3-x64.exe"
            self.assertEqual(ci.asset_for(release(name, "v1.2.3", H), repo), (name, H))

    def test_engine_only_and_idempotence(self):
        for repo in core.PRODUCTS:
            with self.subTest(repo=repo):
                old = ("v3", H, A)
                new = ("v4", B, A)
                self.assertTrue(ci.should_build(None, old))
                self.assertTrue(ci.should_build(old, new))
                self.assertFalse(ci.should_build(new, new))
                self.assertTrue(ci.should_build(new, new, manual=True))
                self.assertTrue(ci.should_build(new, ("v4", B, H)))
                with self.assertRaises(ValueError):
                    ci.should_build(new, old, manual=True)
                with self.assertRaises(ValueError):
                    ci.should_build(new, ("v4", H, A))

    def test_dependency_contract(self):
        products = core.read(core.ROOT / "catalog/apps.json")
        for key, spec in products.items():
            meta = {"Id": key, "Entry": spec["Entry"]}
            payload = dict.fromkeys([spec["Entry"], spec["Cli"], *spec["RequiredFiles"]])
            self.assertTrue(core.validate_product(spec["Repository"], meta, payload))
            del payload[spec["RequiredFiles"][0]]
            with self.assertRaises(ValueError):
                core.validate_product(spec["Repository"], meta, payload)
        name = "AI-Suite-1.5.5-x64.exe"
        self.assertEqual(ci.asset_for(release(name, "v1.5.5-build.4", H), "AI-Suite"), (name, H))

    def test_release_validation(self):
        good = release(core.ASSET)
        self.assertEqual(ci.asset_for(good), (core.ASSET, ci.V3))
        for bad in (
            release(core.ASSET, "v4-rc1"),
            release(core.ASSET, "v0"),
            release("other.zip"),
            release(core.ASSET, digest="missing"),
            dict(good, assets=good["assets"] * 2),
        ):
            with self.assertRaises(ValueError):
                ci.asset_for(bad)
        for field in ("draft", "prerelease"):
            with (
                patch.object(ci, "api", return_value=dict(good, **{field: True})),
                self.assertRaises(ValueError),
            ):
                ci.get_release(core.UPSTREAM)

    def test_only_successful_main_builds_count(self):
        repo = "oktay-du/MultiTunnelDL"
        origin = {"head_branch": "main", "id": 9, "repository_id": 1, "head_repository_id": 1}
        record = {"name": f"checked-v3-{H}-{A}", "expired": False, "workflow_run": origin}
        run = {
            "path": ".github/workflows/sharedsetup.yml",
            "head_repository": {"full_name": repo},
            "event": "schedule",
            "head_branch": "main",
            "conclusion": "success",
        }
        for change in (
            {},
            {"conclusion": "failure"},
            {"event": "pull_request"},
            {"head_branch": "topic"},
            {"path": ".github/workflows/other.yml"},
            {"head_repository": {"full_name": "fork"}},
        ):
            with patch.object(ci, "api", side_effect=[{"artifacts": [record]}, dict(run, **change)]):
                self.assertEqual(ci.latest_success(repo), None if change else ("v3", H, A))

    def test_bad_payload(self):
        for extra in (
            {"../outside.txt": b"X"},
            {"C:/test": b"X"},
            {"a\\b": b"X"},
            {"CON": b"X"},
            {"app.exe:alt": b"X"},
            {"APP.exe": b"X"},
            {".. /escape": b"X"},
        ):
            with self.subTest(extra=extra), tempfile.TemporaryDirectory(dir=self.work) as dest:
                digest = seed(self.source, extra=extra)
                with self.assertRaises(ValueError):
                    core.unpack(self.source, digest, "llm", Path(dest))
        self.assertFalse((self.work / "outside.txt").exists())

    def test_wrong_input(self):
        digest = seed(self.source)
        with self.assertRaises(ValueError):
            core.unpack(self.source, digest, "phi", self.work)
        with self.assertRaises(ValueError):
            core.unpack(self.source, H, "llm", self.work)
        digest = seed(self.source, bad_file=True)
        with self.assertRaises(ValueError):
            core.unpack(self.source, digest, "llm", self.work)
        raw = bytearray(self.source.read_bytes())
        raw[-55] ^= 1
        self.source.write_bytes(raw)
        with self.assertRaisesRegex(ValueError, "checksum"):
            core.footer(self.source)

    def test_public_never_keeps_plaintext(self):
        path = self.work / "outputs"
        with patch.dict(
            os.environ,
            {
                "RUNNER_TEMP": str(self.work),
                "GITHUB_OUTPUT": str(path),
                "ARCHIVE_PASSPHRASE": "",
                "REPO_PRIVATE": "false",
            },
        ):
            ci.store_candidate()
            self.assertFalse(path.exists())

    def test_no_seed_does_not_issue_receipt(self):
        with (
            patch.dict(os.environ, {"GITHUB_REPOSITORY": "oktay-du/AI-Suite"}),
            patch.object(ci, "get_release", side_effect=[release(core.ASSET), None]),
            patch.object(ci, "download") as download,
            patch.object(ci, "output") as output,
        ):
            ci.main()
            download.assert_not_called()
            output.assert_not_called()


if __name__ == "__main__":
    unittest.main()
