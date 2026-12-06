#!/usr/bin/env bash
# VirtualDisk Inspector – installer for the portable Linux archive.
#   ./install.sh            install for the current user (~/.local)
#   sudo ./install.sh --system   install for all users (/opt + /usr/local/bin)
#   ./install.sh --uninstall [--system]
set -euo pipefail
cd "$(dirname "$0")"
SYSTEM=0; UNINSTALL=0
for a in "$@"; do case "$a" in --system) SYSTEM=1 ;; --uninstall) UNINSTALL=1 ;; esac; done
if [ $SYSTEM = 1 ]; then
  APP=/opt/virtualdisk-inspector; BIN=/usr/local/bin; SHARE=/usr/local/share
else
  APP="$HOME/.local/opt/virtualdisk-inspector"; BIN="$HOME/.local/bin"; SHARE="$HOME/.local/share"
fi
if [ $UNINSTALL = 1 ]; then
  # file manager right-click menus
  if [ $SYSTEM = 1 ]; then
    rm -f /usr/share/kio/servicemenus/virtualdisk-inspector.desktop /usr/share/nemo/actions/virtualdisk-inspector-*.nemo_action
  elif [ -x "$APP/virtualdisk-inspector" ]; then
    "$APP/virtualdisk-inspector" --unregister-desktop >/dev/null 2>&1 || true
  fi
  rm -rf "$APP" "$BIN/virtualdisk-inspector" "$BIN/vdinspect" "$SHARE/applications/virtualdisk-inspector.desktop"
  for s in 48 64 128 256 512; do rm -f "$SHARE/icons/hicolor/${s}x${s}/apps/virtualdisk-inspector.png"; done
  command -v update-desktop-database >/dev/null && update-desktop-database "$SHARE/applications" 2>/dev/null || true
  echo "VirtualDisk Inspector removed."; exit 0
fi
mkdir -p "$APP" "$BIN" "$SHARE/applications"
install -m 755 virtualdisk-inspector vdinspect "$APP/"
install -m 644 README.md README.de.md LICENSE DISCLAIMER.md THIRD-PARTY-NOTICES.md "$APP/" 2>/dev/null || true
ln -sf "$APP/virtualdisk-inspector" "$BIN/virtualdisk-inspector"
ln -sf "$APP/vdinspect" "$BIN/vdinspect"
for s in 48 64 128 256 512; do
  install -D -m 644 "icons/icon-$s.png" "$SHARE/icons/hicolor/${s}x${s}/apps/virtualdisk-inspector.png"
done
sed "s|^Exec=.*|Exec=\"$BIN/virtualdisk-inspector\" %F|" virtualdisk-inspector.desktop > "$SHARE/applications/virtualdisk-inspector.desktop"
command -v update-desktop-database >/dev/null && update-desktop-database "$SHARE/applications" 2>/dev/null || true
command -v gtk-update-icon-cache >/dev/null && gtk-update-icon-cache -q "$SHARE/icons/hicolor" 2>/dev/null || true
# Right-click menu "VirtualDisk Inspector" in the file managers (Dolphin, Nemo system-wide; per user also Nautilus, Thunar)
if [ $SYSTEM = 1 ]; then
  "$APP/virtualdisk-inspector" --export-fm-files / "$BIN/virtualdisk-inspector" || true
else
  "$APP/virtualdisk-inspector" --register-desktop || true
fi
echo "VirtualDisk Inspector installed to $APP (start: virtualdisk-inspector, CLI: vdinspect)."
case ":$PATH:" in *":$BIN:"*) ;; *) echo "Note: $BIN is not in your PATH." ;; esac
