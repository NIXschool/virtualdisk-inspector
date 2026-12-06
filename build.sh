#!/usr/bin/env bash
# Builds the release artefacts into ./dist (run from WSL or Linux with .NET 10 SDK and NSIS/makensis):
#   VirtualDiskInspector.exe / vdinspect.exe                 – self-contained single-file executables
#   VirtualDiskInspector-<ver>-portable.exe                   – portable GUI (copy of the above)
#   vdinspect-<ver>-win-x64.exe                               – portable CLI
#   VirtualDiskInspector-<ver>-setup.exe                      – installer (Program Files, start menu, "Open with")
#   Linux (installer/linux/build-linux.sh): .tar.gz, .deb, AppImage (if appimagetool is installed), CLI
set -euo pipefail
cd "$(dirname "$0")"
export PATH="$HOME/.dotnet:$PATH" DOTNET_NOLOGO=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
VERSION=$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' Directory.Build.props)

# Duplicate translation keys would silently overwrite each other (dictionary initializer) – refuse to build.
DUP=$(grep -o '^        \["[^"]*"\]' src/Core/Localization/Strings.cs | sort | uniq -d)
[ -z "$DUP" ] || { echo "Duplicate keys in Strings.cs: $DUP" >&2; exit 1; }
PUB=(-c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:DebugType=none -o dist)
dotnet publish src/App "${PUB[@]}" -p:IncludeNativeLibrariesForSelfExtract=true
dotnet publish src/Cli "${PUB[@]}"
cp -f dist/VirtualDiskInspector.exe "dist/VirtualDiskInspector-$VERSION-portable.exe"
cp -f dist/vdinspect.exe "dist/vdinspect-$VERSION-win-x64.exe"
# Windows 11 context menu (DLL + signed sparse package; skipped without MinGW, certificate or Windows SDK)
SHELLPKG=()
if command -v x86_64-w64-mingw32-g++ >/dev/null; then
  installer/msix/build-shellpkg.sh
  [ -f dist/win-shell/VirtualDiskInspector-shell.msix ] && SHELLPKG=(-DSHELLPKG)
fi
if command -v makensis >/dev/null; then
  (cd installer && makensis -V2 -DVERSION="$VERSION" -DDIST=../dist "${SHELLPKG[@]}" VirtualDiskInspector.nsi)
else
  echo "makensis not found – installer skipped" >&2
fi
installer/linux/build-linux.sh
(cd dist && sha256sum $(ls VirtualDiskInspector-"$VERSION"-* vdinspect-"$VERSION"-* virtualdisk-inspector_"$VERSION"_* 2>/dev/null) > "SHA256SUMS-$VERSION.txt")
echo "Version $VERSION built:"; ls -la dist
