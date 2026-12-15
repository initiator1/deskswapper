#!/bin/sh
set -eu
cd "$(dirname "$0")"
bin="$HOME/.local/bin"
conf="$HOME/.config/deskswapper"
mkdir -p "$bin" "$conf"
case "$(uname -s)" in
  Darwin)
    test -x /opt/homebrew/bin/python3 || { echo "Install Homebrew Python 3 first."; exit 1; }
    mkdir -p build "$HOME/.hammerspoon"
    xcrun swiftc -O Device.swift -o build/deskswapper-hid
    install -m 755 build/deskswapper-hid "$bin/deskswapper-hid"
    install -m 644 deskswapper.lua "$HOME/.hammerspoon/deskswapper.lua"
    ;;
  Linux)
    command -v python3 >/dev/null
    apps="${XDG_DATA_HOME:-$HOME/.local/share}/applications"
    mkdir -p "$apps"
    install -m 644 linux/deskswapper.desktop "$apps/deskswapper.desktop"
    ;;
  *) echo "Install on macOS or Linux."; exit 1 ;;
esac
install -m 755 deskswapper "$bin/deskswapper"
if [ ! -e "$conf/config.json" ]; then
    install -m 600 config.example.json "$conf/config.json"
fi
echo "Review $conf/config.json and follow the README before switching."
