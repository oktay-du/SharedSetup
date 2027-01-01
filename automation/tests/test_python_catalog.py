import json
import sys
import tempfile
import unittest
from pathlib import Path
from unittest.mock import patch

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "automation"))
import python_extras as x


class CatalogTests(unittest.TestCase):
    def setUp(self):
        self.cat = json.loads((ROOT / "automation/python-catalog.json").read_text())
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.target = Path(self.temp.name).resolve()
        self.path = self.target / x.DIR
        self.path.mkdir()

    def layer(self):
        stub = self.path / "temporary"
        stub.mkdir()
        (stub / "demo.py").write_text("v=1")
        key = x.digest(stub)
        stub.rename(self.path / key)
        return key

    def test_documented_pins(self):
        x.validate(self.cat)
        docs = (ROOT / "docs/PYTHON.md").read_text(encoding="utf-8")
        self.assertIn(f"Catalog revision {self.cat['revision']}", docs)
        for name, pkg in self.cat["packages"].items():
            self.assertIn(f"{name}=={pkg['pin']}", docs)
        for profile in self.cat["profiles"].values():
            self.assertIn(profile["title"], docs)
            self.assertIn("| " + profile["title"] + " | " + ", ".join(profile["python"]) +
                          " | " + ", ".join(profile["extras"]) + " |", docs)

    def test_reject_downgrade(self):
        with self.assertRaises(ValueError):
            x.validate(self.cat, self.cat["revision"] + 1)

    def test_reject_injected_requirement(self):
        self.cat["packages"]["isal"]["pin"] = "1.2.3\n--extra-index-url https://invalid.example"
        with self.assertRaises(ValueError):
            x.validate(self.cat)

    def test_no_unreviewed_packages(self):
        self.cat["profiles"]["base"]["extras"].append("torch")
        with self.assertRaises(ValueError):
            x.validate(self.cat)

    def test_missing_hash(self):
        self.cat["packages"]["isal"]["sha256"]["3.14"] = "123"
        with self.assertRaises(ValueError):
            x.validate(self.cat)

    def test_preserve_host(self):
        meta = self.target / "orjson-1.0.dist-info"
        meta.mkdir()
        (meta / "METADATA").write_text("Name: orjson\nVersion: 1.0\n")
        _, _, wanted, rows = x.plan(self.target, "base", self.cat, "3.14", [self.target])
        self.assertNotIn("orjson", wanted)
        self.assertIn("different pin", "\n".join(rows))
        self.assertFalse((self.target / x.POINTER).exists())

    def test_undo_and_drift(self):
        key = self.layer()
        x.switch(self.target, "base", b"", key, 1)
        old, active, prior, _ = x.snapshot(self.target, "base")
        self.assertEqual((active, prior), (key, ""))
        x.switch(self.target, "base", old, "", 1)
        self.assertEqual(x.snapshot(self.target, "base")[1:3], ("", key))
        with self.assertRaises(ValueError):
            x.switch(self.target, "base", old, "", 1)
        with self.assertRaises(ValueError):
            x.snapshot(self.target, "comfy")
        (self.path / key / "demo.py").write_text("changed")
        with self.assertRaises(ValueError):
            x.switch(self.target, "base", x.snapshot(self.target, "base")[0], key, 1)

    def test_foreign_pointer(self):
        ptr = self.target / x.POINTER
        ptr.write_text("../another-folder")
        with self.assertRaises(ValueError):
            x.snapshot(self.target, "base")
        self.assertEqual(ptr.read_text(), "../another-folder")

    @unittest.skipUnless(sys.platform == "win32", "Windows writer lock")
    def test_failed_install_keeps_pointer_and_offline_rollback(self):
        key = self.layer()
        x.switch(self.target, "base", b"", key, 1)
        with patch.object(x, "provision", side_effect=ValueError("test")), self.assertRaises(ValueError):
            x.change(self.target, "base", self.cat, "3.14", [self.target])
        self.assertEqual(x.snapshot(self.target, "base")[1], key)
        with patch.object(x, "provision", side_effect=AssertionError):
            x.change(self.target, "base", None, "3.14", [self.target], True)
        self.assertEqual(x.snapshot(self.target, "base")[1], "")
