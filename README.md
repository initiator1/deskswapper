# DeskSwapper

Switch a shared monitor, keyboard and mouse from a Mac to a PC with one menu bar click. If the PC dual-boots, DeskSwapper checks which OS is online and chooses its Bluetooth slot. Windows and Linux can share one HDMI cable.

Free, MIT-licensed source. Set it up with an assistant or follow the manual steps below. The Mac menu bar button and Linux desktop launcher share a Python switcher. The Mac uses a small Swift helper for Bluetooth. The optional [Windows tray app](windows/README.md) uses .NET 10. The new Windows and [Linux launchers](#install-on-linux) are source previews pending physical round-trip tests.

## Set up with an AI assistant

Copy this prompt into your preferred assistant. For hands-on setup, use one with permission to run commands on your Mac. A chat-only assistant can walk you through the steps. You may still need to approve permissions, sign in or pair devices.

```text
Help me install DeskSwapper from https://github.com/initiator1/deskswapper on my Mac. Read the README and inspect the installer before running it. If you can’t run commands on my computer, guide me one step at a time.

Check my Mac, monitor inputs and Logitech Bluetooth devices for compatibility first. Check for Hammerspoon, BetterDisplay and betterdisplaycli, Homebrew Python 3, Apple Command Line Tools and Tailscale. Install only missing supported tools from official sources. Ask before making a purchase, changing an account or joining a private network. Let me handle sign-ins, permission prompts and physical pairing. Never ask for passwords or publish device IDs.

Preserve my existing Hammerspoon setup and DeskSwapper settings. Confirm the actual monitor input codes, operating systems, Tailscale peers and keyboard and mouse slots with me where needed. Don’t assume the example values match. Run the read-only checks from the README, explain how to switch back, and wait for my approval before moving the display or controls.
```

Prefer to do it yourself? [Check compatibility](#check-your-desk-first), then [follow the installation guide](#install-on-the-mac).

## Check your desk first

- Connect each computer to a different monitor input. Enable DDC/CI in the monitor menu. Confirm you can still change inputs with the monitor buttons.
- Pair both Logitech devices in advance. Use the same slot layout on both. The example uses Windows 1, Linux 2 and Mac 3. Avoid overwriting a pairing you need.
- The reference setup uses an Apple silicon Mac, ASUS XG43V, Bluetooth K780 keyboard and MX Master 3S mouse. Other hardware is unverified. Devices need direct Bluetooth and HID++ Change Host support. USB receivers are outside this release.
- Install [Tailscale](https://tailscale.com/download) on the Mac and every target OS. Connect them to the same private network. Each OS needs a distinct node. No Windows-side DeskSwapper install is required.
- On the Mac, install [Hammerspoon](https://www.hammerspoon.org/), [BetterDisplay](https://github.com/waydabber/BetterDisplay) with [betterdisplaycli](https://github.com/waydabber/BetterDisplaycli), Homebrew Python 3 and Apple Command Line Tools. This setup expects python3, tailscale and betterdisplaycli under /opt/homebrew/bin. Check third-party licensing and DDC support separately.

## Install on the Mac

From this folder run `./install.sh`. It compiles the helper locally, installs the scripts in ~/.local/bin, and copies the Lua module to ~/.hammerspoon. Rerunning replaces those DeskSwapper files but keeps your configuration.

1. Run this locally to see the peer names, systems and IDs. Keep the results private.

   ```sh
   tailscale status --json | python3 -c 'import json,sys; [print(p["HostName"], p["OS"], p["ID"]) for p in json.load(sys.stdin)["Peer"].values() if p["OS"] in ("linux","windows")]'
   ```

2. Edit `~/.config/deskswapper/config.json`. Replace the example node IDs. Remove any unused OS from nodes. Set the monitor name and the decimal input codes for your display. On the reference desk 15 is DisplayPort 1 and 18 is HDMI 2. Set slots to the actual pairings. Each devices entry maps a unique Mac name fragment to the full Linux HID name.
3. Add `deskSwapper = require("deskswapper")` once to ~/.hammerspoon/init.lua. Allow Hammerspoon Input Monitoring in System Settings so the helper can open your devices. Restart Hammerspoon.
4. Run `~/.local/bin/deskswapper pc --display-only --check` to verify detection without moving anything. For a full read-only check from Hammerspoon, paste this in its console.

   ```lua
   deskCheck = hs.task.new("/opt/homebrew/bin/python3", function(code, out, err) print(code, out, err) end, {os.getenv("HOME").."/.local/bin/deskswapper", "pc", "--check"}):start()
   ```

5. Keep the Mac trackpad and physical input buttons within reach for your first switch. Click ⇄ in the Mac menu bar. A successful check verifies routing and device access. Only an actual switch can confirm that the monitor and destination accept it.

## Getting back

Use the [Windows tray app](#install-on-windows) or [Linux desktop launcher](#install-on-linux). To switch manually, select the Mac input on the monitor and use the Mac Easy-Switch slot on both devices. Use short presses. A long press can start pairing. These manual controls also recover a partial switch.

## Install on Windows

The optional tray app returns the desk to the Mac. It requires an ASUS XG43V on HDMI 2, a K780 and an MX Master 3S. Both devices must use Windows slot 1 and Mac slot 3. The Mac connects by DisplayPort or HDMI 1. Other layouts need manual return.

Follow the [Windows build, setup and recovery guide](windows/README.md). Run the read-only check before using the tray. Windows verifies stored Bluetooth host names locally. You do not need to share passwords or copy Mac network settings.

## Install on Linux

1. Install Python 3, ddcutil, Solaar and notify-send. Verify your account has access to the monitor and both Bluetooth devices.
2. Run `./install.sh` as your desktop user. In `~/.config/deskswapper/config.json`, match the monitor, inputs, slots and devices to the Mac setup. Linux ignores the nodes field. No private Tailscale IDs need to be copied.
3. While both devices are connected to Linux, run `~/.local/bin/deskswapper mac --check`. It reads the monitor input and checks the device paths without switching. Check the exact HID names in /sys/class/hidraw/*/device/uevent if a device is missing.
4. Open DeskSwapper in the application menu to move everything to your Mac. Desktops that support launcher actions also offer **Restore this PC’s display only** and a read-only check. Pin the launcher to your panel if supported.

For an existing Omarchy bar button, use these commands for its two actions. Replace the old executable and target together.

| Action | Command |
| --- | --- |
| Return to Mac | `~/.local/bin/deskswapper mac` |
| Restore PC display only | `~/.local/bin/deskswapper pc --display-only` |

Use an absolute path if the panel does not expand the home directory. The installer leaves existing panel layouts alone.

Optional for Linux: set linux_ssh to a verified SSH config alias on your Mac to use the Linux monitor controller. Test noninteractive SSH first. Set wake_hyprland to true on Linux for Hyprland with Lua dispatch and instance 0. With an empty alias the Mac uses BetterDisplay directly. Wake the PC yourself first in that case.

## Limits and privacy

DeskSwapper queries Tailscale for one configured, reachable OS. A missing or ambiguous result stops the switch. It changes the monitor first and checks the reported input before sending device commands. If readback fails, the screen may move while the controls stay behind. Bluetooth can disconnect before acknowledging a command. Check each device if only one moves.

The helper filters HID++ replies in memory. DeskSwapper has no analytics, account service or keystroke log. Tailscale, SSH and the other tools have their own settings. Keep config files and network output out of public issues.

## Development and removal

Run `python3 -m unittest -v test_routes` for simulated routing tests. Run `./install.sh` to build with the local Swift compiler. The reference Linux round trip was tested on the original setup. Windows routing was checked without a physical round trip.

To remove, delete the require line, reload Hammerspoon and remove ~/.hammerspoon/deskswapper.lua, ~/.local/bin/deskswapper and ~/.local/bin/deskswapper-hid. On Linux also remove deskswapper.desktop from the applications folder under XDG_DATA_HOME (normally ~/.local/share). Delete ~/.config/deskswapper only if you no longer need your settings.

[MIT](LICENSE) · INITIATOR LLC. Independent project. Third-party software is not bundled.
