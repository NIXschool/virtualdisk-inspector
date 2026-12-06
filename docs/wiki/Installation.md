# Installation

**English** · [Deutsch](Installation-de)

Download the files from the [latest release](https://github.com/NIXschool/virtualdisk-inspector/releases/latest).
All builds are self-contained – no .NET installation is required. Verify downloads with `SHA256SUMS-<version>.txt`.

## Windows 10/11 (x64)

| File | Use |
|---|---|
| `VirtualDiskInspector-<ver>-setup.exe` | Installer: Program Files, start menu, optional desktop shortcut, “Open with” for disk images. Uninstall via *Settings → Apps*. |
| `VirtualDiskInspector-<ver>-portable.exe` | Single EXE, runs without installation (e.g. from a USB stick). Optional: menu `…` → *Add to Windows “Open with” menu*. |
| `vdinspect-<ver>-win-x64.exe` | Command line tool |

The installer asks for administrator rights (installation into Program Files). Settings are stored in
`%APPDATA%\VirtualDiskInspector`.

## Linux (x64)

| File | Use |
|---|---|
| `virtualdisk-inspector_<ver>_amd64.deb` | Debian/Ubuntu/Mint: `sudo apt install ./virtualdisk-inspector_<ver>_amd64.deb` – installs to `/opt`, adds `virtualdisk-inspector` and `vdinspect` to the PATH, application menu entry and file associations. |
| `VirtualDiskInspector-<ver>-x86_64.AppImage` | Any distribution: `chmod +x VirtualDiskInspector-*.AppImage && ./VirtualDiskInspector-*.AppImage`. Optional: menu `…` → *Add to application menu*. |
| `VirtualDiskInspector-<ver>-linux-x64.tar.gz` | Portable archive: extract and run `./virtualdisk-inspector`, or `./install.sh` (current user, `~/.local`) / `sudo ./install.sh --system` (all users). Remove with `./install.sh --uninstall`. |
| `vdinspect-<ver>-linux-x64` | Command line tool |

Requirements: X11 or XWayland, fontconfig and ICU – present on every desktop distribution. Settings are stored in
`~/.config/VirtualDiskInspector`.

Reading images often needs no special rights; images owned by other users (e.g. in `/var/lib/libvirt/images`) need
read permission.
