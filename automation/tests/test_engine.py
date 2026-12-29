import hashlib
import io
import json
import sys
import tempfile
import unittest
import zipfile
from pathlib import Path
from unittest.mock import patch

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import engine


class BuildSelection(unittest.TestCase):
    def metadata(self, tag, digest, **overrides):
        data = {
            "tag_name": tag,
            "prerelease": False,
            "draft": False,
            "assets": [{"name": engine.ASSET, "digest": "sha256:" + digest, "state": "uploaded"}],
        }
        data.update(overrides)
        return io.BytesIO(json.dumps(data).encode())

    def test_select_future_engine_and_reject_wrong_input(self):
        with tempfile.TemporaryDirectory() as td:
            path = Path(td) / "test.zip"
            with zipfile.ZipFile(path, "w") as z:
                z.writestr("SharedSetup.exe", b"non-executable test bytes")
            digest = hashlib.sha256(path.read_bytes()).hexdigest()
            with patch("urllib.request.urlopen", return_value=self.metadata("v4", digest)):
                result = engine.resolve(td, path)
                self.assertEqual(result[0], "v4")
                self.assertEqual(result[1], digest)
            with (
                patch("urllib.request.urlopen", return_value=self.metadata("v4", "0" * 64)),
                self.assertRaises(ValueError),
            ):
                engine.resolve(td, path)
            with (
                patch("urllib.request.urlopen", return_value=self.metadata("v4", digest)),
                self.assertRaises(ValueError),
            ):
                engine.resolve(td, path, {"setupVersion": "v5"})

    def test_invalid_metadata(self):
        for response in (
            self.metadata("v3", "0" * 64),
            self.metadata("v2", "1" * 64),
            self.metadata("v4", "a" * 64, draft=True),
            self.metadata("v5", "a" * 64, prerelease=True),
            self.metadata("v4", "c" * 64, assets=[]),
            self.metadata("v6", "BAD"),
        ):
            with patch("urllib.request.urlopen", return_value=response), self.assertRaises(ValueError):
                engine.latest()


if __name__ == "__main__":
    unittest.main()
