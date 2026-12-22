import json
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest

TOOL = Path(__file__).resolve().parents[2] / ".atlas/tools/atlas.py"


class Repository(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name)
        self.agents = self.root / "AGENTS.md"
        self.agents.write_bytes(b"Keep these instructions.\r\n")
        self.invoke("init")
        self.tool = self.root / ".atlas/tools/atlas.py"

    def invoke(self, *args, data=None, fails=False):
        result = subprocess.run([sys.executable, "-I", getattr(self, "tool", TOOL), *args],
                                cwd=self.root, input=json.dumps(data), capture_output=True, text=True)
        if fails:
            self.assertNotEqual(result.returncode, 0)
            return
        self.assertEqual(result.returncode, 0, result.stderr)
        return json.loads(result.stdout)

    def test_init(self):
        self.invoke("init")
        self.assertTrue(self.agents.read_bytes().startswith(b"Keep these instructions.\r\n"))
        self.assertEqual(self.agents.read_text().count("<!-- atlas:"), 1)
        self.assertEqual(self.invoke("validate")["head"], "empty")
        marker = self.root / ".atlas/atlas.json"
        marker.write_text("{}")
        self.invoke("init", fails=True)
        self.assertEqual(marker.read_text(), "{}")

    def test_parallel(self):
        change = dict(specialist="Build", kind="decision", text="Use incremental builds")
        batch = self.invoke("contribute", "--stdin", data=change)["batch"]
        folder = self.root / ".atlas/knowledge"
        original = folder / (batch + ".json")
        correction = dict(change, kind="correction", text="Run a clean build", supersedes=batch+"-0")
        saved = self.invoke("contribute", "--stdin", data=correction)["batch"]
        self.assertEqual(self.invoke("context", "incremental")["records"][0]["id"], saved+"-0")
        other = json.loads((folder / (saved+".json")).read_text())
        other["id"] = "a"*32
        second = folder / (other["id"]+".json")
        second.write_text(json.dumps(other))
        self.invoke("validate", fails=True)
        other["changes"] = [dict(change, text="Parallel workers")]
        second.write_text(json.dumps(other))
        self.assertEqual(self.invoke("validate")["lessons"], 3)
        original.unlink()
        self.invoke("validate", fails=True)

    def test_invariants(self):
        change = dict(specialist="Build", kind="decision", text="Stable")
        for invalid in [dict(parent="Build"), dict(sources=["../outside"]), dict(text="token=private"),
                        dict(sources=["/home/user/file"]), dict(kind="link", linkId="missing"),
                        dict(kind="correction"), dict(other=1), dict(text="")]:
            self.invoke("contribute", "--stdin", data=[change, dict(change, **invalid)], fails=True)
        self.assertEqual(self.invoke("validate")["lessons"], 0)

    @unittest.skipIf(sys.platform == "win32", "needs symlink privileges")
    def test_symlinks(self):
        (self.root / ".atlas/knowledge").symlink_to(self.root)
        self.invoke("validate", fails=True)

    def test_budget(self):
        self.invoke("contribute", "--stdin", data=[dict(specialist="Build", kind="decision",
                    text="Parallel " + "x"*500) for _ in range(12)])
        result = self.invoke("context", "parallel", "--budget", "256")
        self.assertLessEqual(len(json.dumps(result)), 768)
        self.assertGreater(result["omitted"], 0)
