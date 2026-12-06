#!/usr/bin/env bash
# Builds the Linux release artefacts into ../../dist:
#   VirtualDiskInspector-<ver>-linux-x64.tar.gz   portable archive (GUI + CLI + install.sh)
#   virtualdisk-inspector_<ver>_amd64.deb          Debian/Ubuntu package
#   VirtualDiskInspector-<ver>-x86_64.AppImage     single-file app (only if appimagetool is installed)
#   vdinspect-<ver>-linux-x64                      portable CLI
set -euo pipefail
HERE="$(cd "$(dirname "$0")" && pwd)"
ROOT="$(cd "$HERE/../.." && pwd)"
cd "$ROOT"
export PATH="$HOME/.dotnet:$PATH" DOTNET_NOLOGO=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
VERSION=$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' Directory.Build.props)
RID=linux-x64
OUT="$ROOT/dist/linux-x64"
# Stage on a native Linux file system: Windows drives (WSL drvfs) report mode 777, which dpkg-deb rejects.
STAGE="$(mktemp -d)"
trap 'rm -rf "$STAGE"' EXIT
rm -rf "$OUT"; mkdir -p "$OUT"
PUB=(-c Release -r $RID --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:DebugType=none)
dotnet publish src/Desktop "${PUB[@]}" -p:IncludeNativeLibrariesForSelfExtract=true -o "$OUT"
dotnet publish src/Cli "${PUB[@]}" -o "$OUT"
chmod 755 "$OUT/virtualdisk-inspector" "$OUT/vdinspect"
cp -f "$OUT/vdinspect" "dist/vdinspect-$VERSION-linux-x64"

# ── portable tar.gz ──────────────────────────────────────────────
NAME="VirtualDiskInspector-$VERSION-linux-x64"
T="$STAGE/$NAME"; mkdir -p "$T/icons"; chmod 755 "$STAGE" "$T" "$T/icons"
install -m 755 "$OUT/virtualdisk-inspector" "$OUT/vdinspect" "$HERE/install.sh" "$T/"
install -m 644 README.md README.de.md LICENSE DISCLAIMER.md THIRD-PARTY-NOTICES.md "$HERE/virtualdisk-inspector.desktop" "$T/"
install -m 644 "$HERE"/icon-*.png "$T/icons/"
tar -C "$STAGE" --owner=0 --group=0 -czf "dist/$NAME.tar.gz" "$NAME"

# ── .deb ─────────────────────────────────────────────────────────
P="$STAGE/deb"; mkdir -p "$P"; chmod 755 "$P"
install -D -m 755 "$OUT/virtualdisk-inspector" "$P/opt/virtualdisk-inspector/virtualdisk-inspector"
install -D -m 755 "$OUT/vdinspect" "$P/opt/virtualdisk-inspector/vdinspect"
mkdir -p "$P/usr/bin"
ln -s /opt/virtualdisk-inspector/virtualdisk-inspector "$P/usr/bin/virtualdisk-inspector"
ln -s /opt/virtualdisk-inspector/vdinspect "$P/usr/bin/vdinspect"
install -D -m 644 "$HERE/virtualdisk-inspector.desktop" "$P/usr/share/applications/virtualdisk-inspector.desktop"
for s in 48 64 128 256 512; do install -D -m 644 "$HERE/icon-$s.png" "$P/usr/share/icons/hicolor/${s}x${s}/apps/virtualdisk-inspector.png"; done
# Right-click menus for Dolphin (KDE) and Nemo (Cinnamon), system-wide; Nautilus/Thunar via the in-app menu.
"$OUT/virtualdisk-inspector" --export-fm-files "$P" virtualdisk-inspector
find "$P/usr/share/kio" "$P/usr/share/nemo" -type f -exec chmod 644 {} +
DOC="$P/usr/share/doc/virtualdisk-inspector"; mkdir -p "$DOC"
install -m 644 README.md README.de.md LICENSE DISCLAIMER.md THIRD-PARTY-NOTICES.md "$DOC/"
cat > "$DOC/copyright" <<COPY
Format: https://www.debian.org/doc/packaging-manuals/copyright-format/1.0/
Upstream-Name: VirtualDisk Inspector
Upstream-Contact: NIXschool.com <info@nixschool.com>

Files: *
Copyright: $(date +%Y) David Moes, Gerard Grommek / NIXschool.com
License: MIT (see LICENSE); bundled third-party components see THIRD-PARTY-NOTICES.md
COPY
mkdir -p "$P/DEBIAN"
find "$P" -type d -exec chmod 755 {} +
SIZE=$(du -sk "$P" | cut -f1)
cat > "$P/DEBIAN/control" <<CTRL
Package: virtualdisk-inspector
Version: $VERSION
Section: utils
Priority: optional
Architecture: amd64
Maintainer: NIXschool.com <info@nixschool.com>
Installed-Size: $SIZE
Depends: libc6 (>= 2.27), libfontconfig1, libx11-6, libice6, libsm6, libicu76 | libicu74 | libicu72 | libicu71 | libicu70 | libicu67 | libicu66 | libicu63
Homepage: https://nixschool.com
Description: Browse and extract virtual disk images (VMDK, OVA, VHDX, VDI, ...)
 VirtualDisk Inspector opens virtual disks read-only, shows partitions and
 LVM volumes, lets you browse ext2/3/4, XFS, Btrfs, NTFS, FAT and more,
 previews images and text files and extracts files or whole directory trees.
 Includes the command line tool vdinspect. An idea by David Moes and
 Gerard Grommek / NIXschool.com.
CTRL
cat > "$P/DEBIAN/postinst" <<'POST'
#!/bin/sh
set -e
command -v update-desktop-database >/dev/null && update-desktop-database -q /usr/share/applications || true
command -v gtk-update-icon-cache >/dev/null && gtk-update-icon-cache -q /usr/share/icons/hicolor || true
exit 0
POST
cp "$P/DEBIAN/postinst" "$P/DEBIAN/postrm"
chmod 644 "$P/DEBIAN/control" "$DOC/copyright"
chmod 755 "$P/DEBIAN/postinst" "$P/DEBIAN/postrm"
dpkg-deb --root-owner-group -Zxz --build "$P" "dist/virtualdisk-inspector_${VERSION}_amd64.deb" >/dev/null

# ── AppImage (optional) ──────────────────────────────────────────
TOOL=$(command -v appimagetool || command -v appimagetool-x86_64.AppImage || true)
if [ -n "$TOOL" ]; then
  A="$STAGE/AppDir"; mkdir -p "$A/usr/bin"
  cp "$OUT/virtualdisk-inspector" "$OUT/vdinspect" "$A/usr/bin/"
  cp "$HERE/virtualdisk-inspector.desktop" "$A/"
  cp "$HERE/icon-256.png" "$A/virtualdisk-inspector.png"
  printf '#!/bin/sh\nHERE="$(dirname "$(readlink -f "$0")")"\nexec "$HERE/usr/bin/virtualdisk-inspector" "$@"\n' > "$A/AppRun"; chmod 755 "$A/AppRun"
  ARCH=x86_64 APPIMAGE_EXTRACT_AND_RUN=1 "$TOOL" -n "$A" "dist/VirtualDiskInspector-$VERSION-x86_64.AppImage" >/dev/null
else
  echo "appimagetool not found – AppImage skipped" >&2
fi
echo "Linux artefacts for $VERSION:"; ls -la dist/*"$VERSION"*linux* dist/*"$VERSION"*.deb dist/*"$VERSION"*.AppImage 2>/dev/null || true
