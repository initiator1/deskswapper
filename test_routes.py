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


class LinuxReturn(unittest.TestCase):
    def setUp(self):
        config = json.loads((ROOT / "config.example.json").read_text())
        config.pop("nodes")
        app["configure"](config, local_pc=True)
        self.calls = []
        self.reports = iter([18, 15])

    def command(self, args, **kwargs):
        self.calls.append(args)
        if "getvcp" in args:
            return f"Input Source (sl=0x{next(self.reports):02x})"
        if "change-host" in args:
            self.assertNotIn("WAYLAND_DISPLAY", kwargs["env"])
            self.assertNotIn("DISPLAY", kwargs["env"])
        return ""

    def run_route(self, check=False, devices=("Keyboard K780", "Logitech MX Master 3S")):
        from tempfile import TemporaryDirectory
        with TemporaryDirectory() as directory:
            paths = []
            for i, name in enumerate(devices):
                file = Path(directory) / f"hidraw{i}" / "device" / "uevent"
                file.parent.mkdir(parents=True)
                file.write_text(f"HID_NAME={name}\n")
                paths.append(file)
            with patch.object(Path, "glob", return_value=paths), patch("os.access", return_value=True), \
                    patch.dict(switch.__globals__, run=self.command), patch("time.sleep"):
                return switch("pc", "mac", False, check)

    def test_linux_returns_to_mac_only_after_confirmation(self):
        self.run_route()
        self.assertEqual(self.calls[1][-3:], ["setvcp", "60", "15"])
        self.assertIn("getvcp", self.calls[2])
        self.assertEqual([a[-3:] for a in self.calls[3:]],
                         [["K780", "change-host", "3"], ["MX Master 3S", "change-host", "3"]])

    def test_linux_wrong_input_keeps_devices(self):
        self.reports = iter([18] * 9)
        with self.assertRaisesRegex(RuntimeError, "did not confirm"):
            self.run_route()
        self.assertFalse(any("change-host" in a for a in self.calls))

    def test_linux_missing_or_duplicate_device(self):
        for devices in [("Keyboard K780",), ("Keyboard K780", "Keyboard K780", "Logitech MX Master 3S")]:
            with self.assertRaises(RuntimeError):
                self.run_route(devices=devices)
            self.assertEqual(self.calls, [])

    def test_linux_check_is_read_only(self):
        self.assertIn("current input 18", self.run_route(check=True))
        self.assertEqual(len(self.calls), 1)
        self.assertIn("getvcp", self.calls[0])
