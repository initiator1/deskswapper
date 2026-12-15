"""Exercise routing without contacting peers or sending hardware commands."""
import json
from pathlib import Path
import runpy
import subprocess
import unittest
from unittest.mock import patch

ROOT = Path(__file__).parent
app = runpy.run_path(str(ROOT / "deskswapper"))
switch = app["switch"]


class Routing(unittest.TestCase):
    def setUp(self):
        self.config = json.loads((ROOT / "config.example.json").read_text())
        self.config.update(nodes={"windows": "w", "linux": "l"}, linux_ssh="pc")
        app["configure"](self.config)
        self.calls = []
        self.failure = ""
        self.online = set()

    def command(self, args, **kwargs):
        self.calls.append(args)
        if args[1] == "status":
            peers = {node: dict(ID=node, OS=os, Online=os in self.online, TailscaleIPs=[os])
                     for os, node in self.config["nodes"].items()}
            peers["extra"] = dict(ID="other", OS="windows", Online=True)
            if self.failure == "identity":
                peers["w"]["OS"] = "linux"
            return json.dumps(dict(BackendState="Running", Peer=peers))
        if self.failure in args or (self.failure == "ssh" and args[0] == "/usr/bin/ssh"):
            raise subprocess.CalledProcessError(1, args, output="")
        if args[1] == "get":
            return "15" if self.failure == "display" else "18"
        if args[1] == "--hosts":
            return "device: slot 3 of 3"
        return ""

    def route(self, *systems, check=False):
        self.online = set(systems)
        with patch.dict(switch.__globals__, run=self.command), patch("time.sleep"):
            switch("mac", "pc", False, check)

    def writes(self):
        return [(a[2], a[3]) for a in self.calls if a[1] == "--switch"]

    def test_windows(self):
        self.route("windows")
        self.assertEqual(self.writes(), [("K780", "1"), ("MX Master 3S", "1")])
        self.assertTrue(any("-ddc=18" in a for a in self.calls))
        self.assertFalse(any(a[0] == "/usr/bin/ssh" for a in self.calls))

    def test_linux(self):
        self.route("linux")
        self.assertEqual(self.writes(), [("K780", "2"), ("MX Master 3S", "2")])
        self.assertTrue(any(a[0] == "/usr/bin/ssh" for a in self.calls))

    def test_refuse_before_display(self):
        for systems, problem in [((), ""), (("linux", "windows"), ""),
                                 (("windows",), "identity"), (("linux",), "ping"),
                                 (("windows",), "--hosts")]:
            with self.subTest(problem=problem, systems=systems):
                self.failure = problem
                with self.assertRaises((RuntimeError, subprocess.CalledProcessError)):
                    self.route(*systems)
                self.assertFalse(self.writes())
                self.assertFalse(any(a[1] == "set" or a[0] == "/usr/bin/ssh" for a in self.calls))

    def test_failed_display(self):
        for system, self.failure in [("windows", "display"), ("linux", "ssh")]:
            with self.assertRaises((RuntimeError, subprocess.CalledProcessError)):
                self.route(system)
            self.assertFalse(self.writes())

    def test_check(self):
        self.route("windows", check=True)
        self.assertTrue(all(a[1] in ("status", "ping", "--hosts") for a in self.calls))

    def test_duplicate_slots(self):
        self.config["slots"]["windows"] = 3
        with self.assertRaises(ValueError):
            app["configure"](self.config)
