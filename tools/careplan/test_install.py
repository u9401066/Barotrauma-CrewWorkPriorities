"""Offline checks using tiny, synthetic package files."""
import hashlib
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch

import sys

sys.path.insert(0, str(Path(__file__).resolve().parent))
try:
    from neurotrauma import package as audit
finally:
    sys.path.pop(0)


class InstallChecks(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.root = Path(tmp.name)
        self.manifest = self.root / "filelist.xml"
        lines = ['<contentpackage steamworkshopid="3744761298" modversion="2.1.2">']
        pins = {}
        for i, name in enumerate(audit.REVIEWED):
            tag = "Afflictions" if name == audit.INCISIONS else "Item"
            if name != audit.SERVER:
                lines.append('<{} file="%ModDir%/{}"/>'.format(tag, name))
            path = self.root / name
            path.parent.mkdir(parents=True, exist_ok=True)
            data = ("test fixture %d" % i).encode("utf-8")
            path.write_bytes(data)
            pins[name] = hashlib.sha256(data).hexdigest()
        self.xml = "\n".join(lines + ["</contentpackage>"])
        self.manifest.write_text(self.xml, encoding="utf-8")
        updater = patch.dict(audit.REVIEWED, pins, clear=True)
        updater.start()
        self.addCleanup(updater.stop)

    def check(self):
        return audit.verify_install(self.root)

    def test_approved(self):
        self.assertEqual(self.check(), [])

    def test_content_changes_without_version_change(self):
        (self.root / audit.SERVER).write_bytes(b"other")
        (self.root / audit.TOOLS).unlink()
        result = self.check()
        self.assertTrue(any(audit.SERVER in e for e in result))
        self.assertTrue(any(audit.TOOLS in e for e in result))
        self.assertFalse((self.root / audit.TOOLS).exists())

    def test_manifest_mismatch(self):
        for xml in (self.xml.replace("3744761298", "1"), self.xml.replace("2.1.2", "2.2.0"),
                    self.xml.replace("<Afflictions ", "<Other "), self.xml.replace(audit.TOOLS, "wrong.xml"),
                    "<!DOCTYPE x>" + self.xml, "<bad>"):
            with self.subTest(xml=xml):
                self.manifest.write_text(xml, encoding="utf-8")
                self.assertTrue(self.check())
        self.manifest.unlink()
        self.assertTrue(self.check())


if __name__ == "__main__":
    unittest.main()
