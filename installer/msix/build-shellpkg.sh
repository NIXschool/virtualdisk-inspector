#!/usr/bin/env bash
# Windows 11 context menu: builds dist/win-shell/VdiContextMenu.dll (MinGW) and, when a signing certificate
# (.signing/vdinspect.pfx, untracked) and the Windows SDK (makeappx/signtool, called through WSL interop) are available,
# the signed sparse package dist/win-shell/VirtualDiskInspector-shell.msix plus the public certificate.
set -euo pipefail
cd "$(dirname "$0")/../.."
VERSION=$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' Directory.Build.props)
OUT=dist/win-shell
rm -rf "$OUT"; mkdir -p "$OUT"

x86_64-w64-mingw32-g++ -shared -O2 -s -std=c++17 -municode -static -static-libgcc -static-libstdc++ \
  -o "$OUT/VdiContextMenu.dll" native/contextmenu/VdiContextMenu.cpp native/contextmenu/VdiContextMenu.def \
  -lole32 -luuid -lshlwapi -lshell32 -ladvapi32

if [ ! -f .signing/vdinspect.pfx ]; then
  echo "win-shell: no signing certificate (.signing/vdinspect.pfx) – Windows 11 context menu package skipped"; exit 0
fi
sdk_tool() {
  powershell.exe -NoProfile -Command "(Get-ChildItem 'C:\Program Files (x86)\Windows Kits\10\bin\*\x64\\$1' -ErrorAction SilentlyContinue | Sort-Object FullName | Select-Object -Last 1).FullName" 2>/dev/null | tr -d '\r'
}
MAKEAPPX=$(sdk_tool makeappx.exe); SIGNTOOL=$(sdk_tool signtool.exe)
if [ -z "$MAKEAPPX" ] || [ -z "$SIGNTOOL" ]; then
  echo "win-shell: Windows SDK (makeappx/signtool) not found – Windows 11 context menu package skipped"; exit 0
fi

L="$OUT/layout"; mkdir -p "$L/Assets"
sed "s/@VERSION@/$VERSION/" installer/msix/AppxManifest.xml > "$L/AppxManifest.xml"
cp installer/msix/Assets/*.png "$L/Assets/"
PKG="$OUT/VirtualDiskInspector-shell.msix"
"$(wslpath -u "$MAKEAPPX")" pack /o /nv /d "$(wslpath -w "$L")" /p "$(wslpath -w "$PKG")" >/dev/null
"$(wslpath -u "$SIGNTOOL")" sign /q /fd SHA256 /f "$(wslpath -w .signing/vdinspect.pfx)" /p "$(cat .signing/pfx-password.txt)" "$(wslpath -w "$PKG")"
cp .signing/vdinspect.cer "$OUT/vdinspect.cer"
rm -rf "$L"
echo "win-shell: $PKG (signed)"
